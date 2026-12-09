using System.Net;
using TfsSync.Core.Application.Api;

namespace TfsSync.Core.Application.Sync;

/// <summary>
/// Resolves link targets and applies the relation links that were deferred to a second pass.
/// </summary>
internal sealed class DeferredLinkApplier
{
    private readonly ITfsClient _client;
    private readonly Uri _baseUrl;
    private readonly IDiagnosticLogger _logger;

    /// <summary>
    /// Initializes a new applier.
    /// </summary>
    /// <param name="client">The TFS client used to verify and update work items.</param>
    /// <param name="baseUrl">The collection base URL used to build relation URLs.</param>
    /// <param name="logger">The diagnostic logger.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="client"/>, <paramref name="baseUrl"/>, or <paramref name="logger"/> is
    /// <see langword="null"/>.
    /// </exception>
    public DeferredLinkApplier(ITfsClient client, Uri baseUrl, IDiagnosticLogger logger)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(baseUrl);
        ArgumentNullException.ThrowIfNull(logger);

        _client = client;
        _baseUrl = baseUrl;
        _logger = logger;
    }

    /// <summary>
    /// Resolves the target id of <paramref name="link"/>, verifying external ids on first use.
    /// </summary>
    /// <param name="link">The planned link.</param>
    /// <param name="ids">The ids of items already completed in this run.</param>
    /// <param name="verifiedExternalTargets">The cache of verified external link targets.</param>
    /// <param name="cancellationToken">A token that cancels the resolution.</param>
    /// <returns>The target id, or <see langword="null"/> when the local target is not created yet.</returns>
    public async Task<int?> ResolveTargetAsync(
        WorkItemLink link,
        Dictionary<string, int> ids,
        Dictionary<int, bool> verifiedExternalTargets,
        CancellationToken cancellationToken)
    {
        if (link.TargetId is { } externalTargetId)
        {
            await EnsureLinkTargetExistsAsync(externalTargetId, ids, verifiedExternalTargets, cancellationToken)
                .ConfigureAwait(false);
            return externalTargetId;
        }

        return link.TargetLocalId is { } targetKey && ids.TryGetValue(targetKey, out int knownTargetId)
            ? knownTargetId
            : null;
    }

    /// <summary>
    /// Applies the deferred relation links to the work items that completed earlier in the run.
    /// </summary>
    /// <param name="deferred">The deferred link batches in plan order.</param>
    /// <param name="results">The per-item outcomes, updated in place.</param>
    /// <param name="ids">The ids of items completed in this run.</param>
    /// <param name="cancellationToken">A token that cancels the application.</param>
    /// <returns>A task that completes when every deferred batch has been processed.</returns>
    public async Task ApplyAsync(
        List<DeferredLinkBatch> deferred,
        List<SyncRunResult> results,
        Dictionary<string, int> ids,
        CancellationToken cancellationToken)
    {
        foreach (DeferredLinkBatch batch in deferred)
        {
            SyncRunResult current = results[batch.ResultIndex];
            if (current.Outcome is SyncItemOutcome.Failed or SyncItemOutcome.Skipped || current.Id is not { } id)
            {
                continue;
            }

            int position = batch.ResultIndex + 1;
            try
            {
                List<(string RelationType, List<(int TargetId, string? Comment)> Links, ReconcileMode Mode)> groups = [];
                string? missingTarget = null;
                foreach (DeferredLinkGroup group in batch.Groups)
                {
                    List<(int TargetId, string? Comment)> links = [];
                    foreach (WorkItemLink link in group.Links)
                    {
                        if (link.TargetId is { } externalTargetId)
                        {
                            links.Add((externalTargetId, link.Comment));
                            continue;
                        }

                        if (link.TargetLocalId is not { } candidateKey || !ids.TryGetValue(candidateKey, out int targetId))
                        {
                            missingTarget = link.TargetLocalId ?? "(unknown)";
                            break;
                        }

                        links.Add((targetId, link.Comment));
                    }

                    if (missingTarget is not null)
                    {
                        break;
                    }

                    groups.Add((group.RelationType, links, group.Mode));
                }

                if (missingTarget is not null)
                {
                    SyncRunResult missing = new(
                        batch.Item.Reference,
                        SyncItemOutcome.Failed,
                        id,
                        $"Link target '{missingTarget}' did not complete successfully.",
                        batch.Item.LocalId);
                    results[batch.ResultIndex] = missing;
                    LogOutcome(position, results.Count, missing);
                    continue;
                }

                TfsWorkItem existing = await _client
                    .GetWorkItemAsync(id, cancellationToken)
                    .ConfigureAwait(false);

                List<int> removeIndexes = [];
                List<(string RelationType, int TargetId, string? Comment)> additions = [];
                foreach ((string relationType, List<(int TargetId, string? Comment)> links, ReconcileMode mode) in groups)
                {
                    List<int> desiredTargets = [.. links.Select(static link => link.TargetId)];
                    Dictionary<int, string?> comments = [];
                    foreach ((int targetId, string? comment) in links)
                    {
                        comments[targetId] = comment;
                    }

                    WorkItemDiffer.RelationDiff diff = WorkItemDiffer.DiffLinkType(
                        relationType,
                        mode,
                        desiredTargets,
                        existing);
                    removeIndexes.AddRange(diff.RemoveIndexes);
                    foreach (int targetId in diff.AddTargets)
                    {
                        additions.Add((relationType, targetId, comments.GetValueOrDefault(targetId)));
                    }
                }

                IReadOnlyList<WorkItemPatchOperation> operations =
                    WorkItemDiffer.BuildRelationOperations(removeIndexes, additions, _baseUrl);
                if (operations.Count == 0)
                {
                    continue;
                }

                TfsWorkItem updated = await _client
                    .UpdateWorkItemAsync(id, operations, cancellationToken)
                    .ConfigureAwait(false);

                int relationRemoves = removeIndexes.Distinct().Count();
                string detail = SyncOutcomeFormatter.RelationLinkDetail(additions.Count, relationRemoves);
                string message;
                if (current.Outcome == SyncItemOutcome.Unchanged)
                {
                    message = existing.Rev > 0 && updated.Rev > 0
                        ? $"rev {existing.Rev} -> {updated.Rev}: {detail}"
                        : detail;
                }
                else
                {
                    message = string.IsNullOrEmpty(current.Message) ? detail : $"{current.Message}; {detail}";
                }

                // A created item stays created: the deferred relation is part of the same creation
                // and must not turn the outcome into an update.
                SyncItemOutcome outcome = current.Outcome == SyncItemOutcome.Unchanged
                    ? SyncItemOutcome.Updated
                    : current.Outcome;
                SyncRunResult linked = new(batch.Item.Reference, outcome, id, message, batch.Item.LocalId);
                results[batch.ResultIndex] = linked;
                LogOutcome(position, results.Count, linked);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception) when (IsRecoverable(exception))
            {
                SyncRunResult failed = new(batch.Item.Reference, SyncItemOutcome.Failed, id, exception.Message, batch.Item.LocalId);
                results[batch.ResultIndex] = failed;
                LogOutcome(position, results.Count, failed);
            }
        }
    }

    private static bool IsRecoverable(Exception exception) =>
        exception is TfsApiException or HttpRequestException or OperationCanceledException;

    private async Task EnsureLinkTargetExistsAsync(
        int targetId,
        Dictionary<string, int> ids,
        Dictionary<int, bool> verifiedExternalTargets,
        CancellationToken cancellationToken)
    {
        if (ids.ContainsValue(targetId))
        {
            return;
        }

        if (verifiedExternalTargets.TryGetValue(targetId, out bool exists))
        {
            if (!exists)
            {
                throw new TfsApiException($"Link target #{targetId} does not exist.");
            }

            return;
        }

        if (_logger.IsEnabled)
        {
            _logger.Log("sync", $"Verifying link target #{targetId}");
        }

        try
        {
            await _client.GetWorkItemAsync(targetId, cancellationToken).ConfigureAwait(false);
            verifiedExternalTargets[targetId] = true;
        }
        catch (TfsApiException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
        {
            verifiedExternalTargets[targetId] = false;
            throw new TfsApiException($"Link target #{targetId} does not exist.", exception);
        }
    }

    private void LogOutcome(int position, int total, SyncRunResult result)
    {
        if (!_logger.IsEnabled)
        {
            return;
        }

        _logger.Log("sync", SyncOutcomeFormatter.FormatOutcomeLog(position, total, result));
    }

    /// <summary>
    /// Represents a set of deferred relation links belonging to one executed item.
    /// </summary>
    /// <param name="Item">The planned item that owns the deferred links.</param>
    /// <param name="ResultIndex">The index of the item outcome in the result list.</param>
    /// <param name="Groups">The deferred link groups keyed by relation type.</param>
    public sealed record DeferredLinkBatch(SyncPlanItem Item, int ResultIndex, List<DeferredLinkGroup> Groups);

    /// <summary>
    /// Represents the links of one relation type that were deferred to the second pass.
    /// </summary>
    /// <param name="RelationType">The relation type reference name.</param>
    /// <param name="Mode">The reconcile mode that governs the relation type.</param>
    /// <param name="Links">The planned links of this relation type.</param>
    public sealed record DeferredLinkGroup(string RelationType, ReconcileMode Mode, List<WorkItemLink> Links);
}
