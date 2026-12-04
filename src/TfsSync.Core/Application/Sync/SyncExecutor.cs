using System.Globalization;
using TfsSync.Core.Application.Api;

namespace TfsSync.Core.Application.Sync;

/// <summary>
/// Executes a <see cref="SyncPlan"/> parent-first, isolating failures to the affected branch.
/// </summary>
public sealed class SyncExecutor
{
    private readonly ITfsClient _client;
    private readonly Uri _baseUrl;

    /// <summary>
    /// Initializes a new executor.
    /// </summary>
    /// <param name="client">The TFS client used to create, update, and link work items.</param>
    /// <param name="baseUrl">The collection base URL used to build parent relation URLs.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="client"/> or <paramref name="baseUrl"/> is <see langword="null"/>.
    /// </exception>
    public SyncExecutor(ITfsClient client, Uri baseUrl)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(baseUrl);

        _client = client;
        _baseUrl = baseUrl;
    }

    /// <summary>
    /// Executes <paramref name="plan"/>.
    /// </summary>
    /// <param name="plan">The plan to execute.</param>
    /// <param name="cancellationToken">A token that cancels the execution.</param>
    /// <returns>The per-item outcomes; failed branches do not stop unrelated branches.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="plan"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The caller cancelled the operation.</exception>
    public async Task<SyncExecutionResult> ExecuteAsync(
        SyncPlan plan,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);

        var ids = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var blocked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var results = new List<SyncRunResult>(plan.Items.Count);

        foreach (SyncPlanItem item in plan.Items)
        {
            if (item.ParentKey is { } parentKey && blocked.Contains(parentKey))
            {
                blocked.Add(item.Key);
                results.Add(new SyncRunResult
                {
                    Key = item.Key,
                    Outcome = SyncItemOutcome.Skipped,
                    Id = item.Id,
                    Message = $"Parent '{parentKey}' did not complete successfully.",
                });
                continue;
            }

            try
            {
                SyncRunResult result = item.Operation == SyncOperationKind.Create
                    ? await CreateAsync(item, ids, cancellationToken).ConfigureAwait(false)
                    : await UpdateAsync(item, ids, cancellationToken).ConfigureAwait(false);

                results.Add(result);
                if (result.Id is { } id)
                {
                    ids[item.Key] = id;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception) when (IsRecoverable(exception))
            {
                blocked.Add(item.Key);
                results.Add(new SyncRunResult
                {
                    Key = item.Key,
                    Outcome = SyncItemOutcome.Failed,
                    Id = item.Id,
                    Message = exception.Message,
                });
            }
        }

        return new SyncExecutionResult(results);
    }

    private static bool IsRecoverable(Exception exception) =>
        exception is TfsApiException or HttpRequestException or OperationCanceledException;

    private async Task<SyncRunResult> CreateAsync(
        SyncPlanItem item,
        Dictionary<string, int> ids,
        CancellationToken cancellationToken)
    {
        string project = item.Project
            ?? throw new InvalidOperationException($"Work item '{item.Key}' has no project.");
        string workItemType = item.WorkItemType
            ?? throw new InvalidOperationException($"Work item '{item.Key}' has no type.");

        var operations = new List<WorkItemPatchOperation>(item.Operations.Count + 1);
        operations.AddRange(item.Operations);

        string? message = null;
        if (item.ParentKey is { } parentKey)
        {
            int parentId = ids[parentKey];
            operations.Add(WorkItemPatchBuilder.BuildParentLink(parentId, _baseUrl));
            message = $"Linked to parent '{parentKey}'.";
        }
        else if (item.ParentId is { } externalParentId)
        {
            operations.Add(WorkItemPatchBuilder.BuildParentLink(externalParentId, _baseUrl));
            message = $"Linked to external parent #{externalParentId}.";
        }

        TfsWorkItem created = await _client
            .CreateWorkItemAsync(project, workItemType, operations, cancellationToken)
            .ConfigureAwait(false);

        return new SyncRunResult
        {
            Key = item.Key,
            Outcome = SyncItemOutcome.Created,
            Id = created.Id,
            Message = message,
        };
    }

    private async Task<SyncRunResult> UpdateAsync(
        SyncPlanItem item,
        Dictionary<string, int> ids,
        CancellationToken cancellationToken)
    {
        int id = item.Id!.Value;
        var operations = new List<WorkItemPatchOperation>(item.Operations.Count + 1);
        operations.AddRange(item.Operations);

        bool linked = false;
        int? parentId = null;
        if (item.ParentKey is { } parentKey)
        {
            parentId = ids[parentKey];
        }
        else if (item.ParentId is { } externalParentId)
        {
            parentId = externalParentId;
        }

        if (parentId is { } targetParentId)
        {
            TfsWorkItem existing = await _client
                .GetWorkItemAsync(id, cancellationToken)
                .ConfigureAwait(false);

            if (!HasParent(existing, targetParentId))
            {
                operations.Add(WorkItemPatchBuilder.BuildParentLink(targetParentId, _baseUrl));
                linked = true;
            }
        }

        if (operations.Count == 0)
        {
            return new SyncRunResult
            {
                Key = item.Key,
                Outcome = SyncItemOutcome.Unchanged,
                Id = id,
            };
        }

        await _client.UpdateWorkItemAsync(id, operations, cancellationToken).ConfigureAwait(false);

        return new SyncRunResult
        {
            Key = item.Key,
            Outcome = SyncItemOutcome.Updated,
            Id = id,
            Message = linked ? "Parent link added." : null,
        };
    }

    private static bool HasParent(TfsWorkItem workItem, int parentId)
    {
        foreach (TfsWorkItemRelation relation in workItem.Relations)
        {
            if (!string.Equals(relation.Rel, WorkItemFields.ParentRelation, StringComparison.OrdinalIgnoreCase)
                || relation.Url is null)
            {
                continue;
            }

            string path = relation.Url.AbsolutePath.TrimEnd('/');
            int separator = path.LastIndexOf('/');
            if (separator >= 0
                && int.TryParse(
                    path.AsSpan(separator + 1),
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out int relatedId)
                && relatedId == parentId)
            {
                return true;
            }
        }

        return false;
    }
}
