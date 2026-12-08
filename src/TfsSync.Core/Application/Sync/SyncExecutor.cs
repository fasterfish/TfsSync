using System.Globalization;
using System.Net;
using System.Text;
using TfsSync.Core.Application.Api;
using TfsSync.Core.Application.Html;

namespace TfsSync.Core.Application.Sync;

/// <summary>
/// Executes a <see cref="SyncPlan"/> dependency-first, isolating failures to the affected branch.
/// </summary>
public sealed class SyncExecutor
{
    private const string FieldPathPrefix = "/fields/";
    private const int MaxListedFields = 3;

    private readonly ITfsClient _client;
    private readonly Uri _baseUrl;
    private readonly IDiagnosticLogger _logger;

    /// <summary>
    /// Initializes a new executor.
    /// </summary>
    /// <param name="client">The TFS client used to create, update, and link work items.</param>
    /// <param name="baseUrl">The collection base URL used to build relation URLs.</param>
    /// <param name="logger">
    /// The optional diagnostic logger; when omitted, diagnostics are discarded.
    /// </param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="client"/> or <paramref name="baseUrl"/> is <see langword="null"/>.
    /// </exception>
    public SyncExecutor(ITfsClient client, Uri baseUrl, IDiagnosticLogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(baseUrl);

        _client = client;
        _baseUrl = baseUrl;
        _logger = logger ?? NullDiagnosticLogger.Instance;
    }

    /// <summary>
    /// Executes <paramref name="plan"/>.
    /// </summary>
    /// <param name="plan">The plan to execute.</param>
    /// <param name="cancellationToken">A token that cancels the execution.</param>
    /// <returns>The per-item outcomes; failed branches do not stop unrelated branches.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="plan"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the operation.</exception>
    public async Task<SyncExecutionResult> ExecuteAsync(
        SyncPlan plan,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);

        Dictionary<string, int> ids = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        HashSet<string> blocked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Dictionary<int, bool> verifiedExternalTargets = [];
        List<SyncRunResult> results = new List<SyncRunResult>(plan.Items.Count);
        List<DeferredLinkBatch> deferred = [];

        for (int index = 0; index < plan.Items.Count; index++)
        {
            int position = index + 1;
            SyncPlanItem item = plan.Items[index];

            if (item.ParentReference is { } parentKey && blocked.Contains(parentKey))
            {
                blocked.Add(item.Reference);
                SyncRunResult skipped = new(
                    item.Reference,
                    SyncItemOutcome.Skipped,
                    item.TfsId,
                    $"Parent '{parentKey}' did not complete successfully.",
                    item.LocalId);
                results.Add(skipped);
                LogOutcome(position, plan.Items.Count, skipped);
                continue;
            }

            string progress = $"[{position}/{plan.Items.Count}] {item.Reference}";
            try
            {
                ItemExecution execution = item.Operation == SyncOperationKind.Create
                    ? await CreateAsync(item, progress, ids, verifiedExternalTargets, cancellationToken).ConfigureAwait(false)
                    : await UpdateAsync(item, progress, ids, verifiedExternalTargets, cancellationToken).ConfigureAwait(false);

                results.Add(execution.Result);
                if (execution.Result.Id is { } id)
                {
                    ids[item.Reference] = id;
                }

                if (execution.DeferredLinks.Count > 0 && execution.Result.Outcome is not (SyncItemOutcome.Failed or SyncItemOutcome.Skipped))
                {
                    deferred.Add(new DeferredLinkBatch(item, results.Count - 1, execution.DeferredLinks));
                }

                LogOutcome(position, plan.Items.Count, execution.Result);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception) when (IsRecoverable(exception))
            {
                blocked.Add(item.Reference);
                SyncRunResult failed = new(item.Reference, SyncItemOutcome.Failed, item.TfsId, exception.Message, item.LocalId);
                results.Add(failed);
                LogOutcome(position, plan.Items.Count, failed);
            }
        }

        await ApplyDeferredLinksAsync(deferred, results, ids, cancellationToken).ConfigureAwait(false);

        return new SyncExecutionResult(results);
    }

    private static bool IsRecoverable(Exception exception) =>
        exception is TfsApiException or HttpRequestException or OperationCanceledException;

    private static string? GetFieldName(WorkItemPatchOperation operation) =>
        operation.Path.StartsWith(FieldPathPrefix, StringComparison.Ordinal)
            ? operation.Path[FieldPathPrefix.Length..]
            : null;

    private static string CreateMessage(string workItemType, TfsWorkItem created, SyncPlanItem item, int relationLinks)
    {
        StringBuilder message = new StringBuilder(workItemType);
        if (created.Rev > 0)
        {
            message.Append(" (rev ").Append(created.Rev).Append(')');
        }

        if (item.ParentReference is { } parentKey)
        {
            message.Append(", linked to parent '").Append(parentKey).Append('\'');
        }
        else if (item.ParentId is { } externalParentId)
        {
            message.Append(", linked to #").Append(externalParentId);
        }

        if (relationLinks > 0)
        {
            message.Append(", ").Append(RelationLinkDetail(relationLinks, removed: 0));
        }

        return message.ToString();
    }

    private static string UpdateMessage(
        TfsWorkItem existing,
        TfsWorkItem updated,
        List<string> changedFields,
        bool linked,
        int relationLinks,
        int removedRelations)
    {
        StringBuilder body = new StringBuilder();
        int listed = Math.Min(changedFields.Count, MaxListedFields);
        for (int index = 0; index < listed; index++)
        {
            if (index > 0)
            {
                body.Append(", ");
            }

            body.Append(ShortFieldName(changedFields[index]));
        }

        if (changedFields.Count > MaxListedFields)
        {
            body.Append(", +").Append(changedFields.Count - MaxListedFields).Append(" more");
        }

        if (linked)
        {
            if (body.Length > 0)
            {
                body.Append(", ");
            }

            body.Append("parent link added");
        }

        string relationDetail = RelationLinkDetail(relationLinks, removedRelations);
        if (relationDetail.Length > 0)
        {
            if (body.Length > 0)
            {
                body.Append(", ");
            }

            body.Append(relationDetail);
        }

        if (body.Length == 0)
        {
            body.Append("updated");
        }

        return existing.Rev > 0 && updated.Rev > 0
            ? $"rev {existing.Rev} -> {updated.Rev}: {body}"
            : body.ToString();
    }

    private static string RelationLinkDetail(int added, int removed)
    {
        StringBuilder detail = new StringBuilder();
        if (added > 0)
        {
            detail.Append(added == 1 ? "1 relation link added" : $"{added} relation links added");
        }

        if (removed > 0)
        {
            if (detail.Length > 0)
            {
                detail.Append(", ");
            }

            detail.Append(removed == 1 ? "1 relation link removed" : $"{removed} relation links removed");
        }

        return detail.ToString();
    }

    private static string ShortFieldName(string fieldName)
    {
        int separator = fieldName.LastIndexOf('.');
        return separator >= 0 && separator < fieldName.Length - 1
            ? fieldName[(separator + 1)..]
            : fieldName;
    }

    private async Task<ItemExecution> CreateAsync(
        SyncPlanItem item,
        string progress,
        Dictionary<string, int> ids,
        Dictionary<int, bool> verifiedExternalTargets,
        CancellationToken cancellationToken)
    {
        string project = item.Project
            ?? throw new InvalidOperationException($"Work item '{item.Reference}' has no project.");
        string workItemType = item.WorkItemType
            ?? throw new InvalidOperationException($"Work item '{item.Reference}' has no type.");

        if (_logger.IsEnabled)
        {
            _logger.Log("sync", $"{progress}: CREATE {workItemType} in {project}");
        }

        List<WorkItemPatchOperation> operations = new List<WorkItemPatchOperation>(item.Operations.Count + 1 + item.Links.Count);
        operations.AddRange(item.Operations);

        if (item.ParentReference is { } parentKey)
        {
            operations.Add(WorkItemPatchBuilder.BuildParentLink(ids[parentKey], _baseUrl));
        }
        else if (item.ParentId is { } externalParentId)
        {
            operations.Add(WorkItemPatchBuilder.BuildParentLink(externalParentId, _baseUrl));
        }

        List<(string RelationType, int TargetId, string? Comment)> additions = [];
        List<DeferredLinkGroup> deferred = [];
        foreach (IGrouping<string, WorkItemLink> group in item.Links
            .GroupBy(static link => link.RelationType, StringComparer.OrdinalIgnoreCase)
            .OrderBy(static grouping => grouping.Key, StringComparer.OrdinalIgnoreCase))
        {
            List<(string RelationType, int TargetId, string? Comment)> resolvedLinks = [];
            bool unresolved = false;
            foreach (WorkItemLink link in group)
            {
                int? targetId = await ResolveTargetAsync(link, ids, verifiedExternalTargets, cancellationToken)
                    .ConfigureAwait(false);
                if (targetId is { } resolved)
                {
                    resolvedLinks.Add((group.Key, resolved, link.Comment));
                }
                else
                {
                    unresolved = true;
                }
            }

            // Defer the entire relation type, matching UpdateAsync, so the deferred reconciliation
            // never removes relations that were just added during CREATE.
            if (unresolved)
            {
                deferred.Add(new DeferredLinkGroup(group.Key, item.Reconcile.GetLink(group.Key), [.. group]));
            }
            else
            {
                additions.AddRange(resolvedLinks);
            }
        }

        operations.AddRange(WorkItemDiffer.BuildRelationOperations([], additions, _baseUrl));

        TfsWorkItem created = await _client
            .CreateWorkItemAsync(project, workItemType, operations, cancellationToken)
            .ConfigureAwait(false);

        return new(
            new SyncRunResult(
                item.Reference,
                SyncItemOutcome.Created,
                created.Id,
                CreateMessage(workItemType, created, item, additions.Count),
                item.LocalId),
            deferred);
    }

    private async Task<ItemExecution> UpdateAsync(
        SyncPlanItem item,
        string progress,
        Dictionary<string, int> ids,
        Dictionary<int, bool> verifiedExternalTargets,
        CancellationToken cancellationToken)
    {
        int id = item.TfsId!.Value;

        int? parentId = null;
        if (item.ParentReference is { } parentKey)
        {
            parentId = ids[parentKey];
        }
        else if (item.ParentId is { } externalParentId)
        {
            parentId = externalParentId;
        }

        bool parentManaged = item.ClearsParent || item.ParentReference is not null || item.ParentId is not null;

        if (item.Operations.Count == 0
            && !item.TagsDeclared
            && !parentManaged
            && item.LinkTypes.Count == 0)
        {
            return new(new SyncRunResult(item.Reference, SyncItemOutcome.Unchanged, item.TfsId, "No changes", item.LocalId), []);
        }

        if (_logger.IsEnabled)
        {
            _logger.Log("sync", $"{progress}: UPDATE #{id} — fetching current state");
        }

        TfsWorkItem existing = await _client
            .GetWorkItemAsync(id, cancellationToken)
            .ConfigureAwait(false);

        List<WorkItemPatchOperation> operations = new List<WorkItemPatchOperation>(
            item.Operations.Count + 1 + item.Links.Count + item.LinkTypes.Count);
        List<string> changedFields = new List<string>(item.Operations.Count + 1);
        foreach (WorkItemPatchOperation operation in item.Operations)
        {
            if (IsRedundantFieldOperation(operation, existing.Fields))
            {
                continue;
            }

            operations.Add(operation);
            if (GetFieldName(operation) is { } fieldName)
            {
                changedFields.Add(fieldName);
            }
        }

        if (item.TagsDeclared
            && WorkItemDiffer.BuildTagsOperation(
                item.Tags,
                declared: true,
                item.Reconcile.GetField(WorkItemFields.Tags),
                existing.Fields) is { } tagsOperation)
        {
            operations.Add(tagsOperation);
            changedFields.Add(WorkItemFields.Tags);
        }

        List<int> removeIndexes = [];
        List<(string RelationType, int TargetId, string? Comment)> additions = [];
        List<DeferredLinkGroup> deferred = [];
        bool needsParentLink = false;

        if (parentManaged)
        {
            WorkItemDiffer.RelationDiff parentDiff = WorkItemDiffer.DiffParent(parentId, existing);
            removeIndexes.AddRange(parentDiff.RemoveIndexes);
            if (parentDiff.AddTargets.Count > 0)
            {
                additions.Add((WorkItemFields.ParentRelation, parentDiff.AddTargets[0], null));
                needsParentLink = true;
            }
        }

        foreach (string relationType in item.LinkTypes.OrderBy(static type => type, StringComparer.OrdinalIgnoreCase))
        {
            ReconcileMode mode = item.Reconcile.GetLink(relationType);
            List<WorkItemLink> links = [.. item.Links.Where(link =>
                string.Equals(link.RelationType, relationType, StringComparison.OrdinalIgnoreCase))];

            List<int> desiredTargets = [];
            Dictionary<int, string?> comments = [];
            bool unresolved = false;
            foreach (WorkItemLink link in links)
            {
                int? targetId = await ResolveTargetAsync(link, ids, verifiedExternalTargets, cancellationToken)
                    .ConfigureAwait(false);
                if (targetId is { } resolved)
                {
                    desiredTargets.Add(resolved);
                    comments[resolved] = link.Comment;
                }
                else
                {
                    unresolved = true;
                }
            }

            if (unresolved)
            {
                deferred.Add(new DeferredLinkGroup(relationType, mode, links));
                continue;
            }

            WorkItemDiffer.RelationDiff diff = WorkItemDiffer.DiffLinkType(relationType, mode, desiredTargets, existing);
            removeIndexes.AddRange(diff.RemoveIndexes);
            foreach (int targetId in diff.AddTargets)
            {
                additions.Add((relationType, targetId, comments.GetValueOrDefault(targetId)));
            }
        }

        int relationAdds = additions.Count - (needsParentLink ? 1 : 0);
        int relationRemoves = removeIndexes.Distinct().Count();
        operations.AddRange(WorkItemDiffer.BuildRelationOperations(removeIndexes, additions, _baseUrl));

        if (_logger.IsEnabled)
        {
            string relationDetail = relationAdds == 0 && relationRemoves == 0
                ? string.Empty
                : $", {relationAdds} link(s) added, {relationRemoves} link(s) removed";
            _logger.Log(
                "sync",
                $"{progress}: diff -> {changedFields.Count} field(s) changed "
                + $"[{string.Join(", ", changedFields)}], parent link needed: {needsParentLink.ToString().ToLowerInvariant()}"
                + relationDetail);
        }

        if (operations.Count == 0)
        {
            return new(
                new SyncRunResult(
                    item.Reference,
                    SyncItemOutcome.Unchanged,
                    id,
                    existing.Rev > 0 ? $"Up to date (rev {existing.Rev})" : "No changes",
                    item.LocalId),
                deferred);
        }

        TfsWorkItem updated = await _client
            .UpdateWorkItemAsync(id, operations, cancellationToken)
            .ConfigureAwait(false);

        // Fields such as identity objects or server-normalized HTML can still produce a no-op revision.
        if (existing.Rev > 0 && updated.Rev == existing.Rev)
        {
            return new(
                new SyncRunResult(
                    item.Reference,
                    SyncItemOutcome.Unchanged,
                    id,
                    existing.Rev > 0 ? $"Up to date (rev {existing.Rev}, no-op)" : "No changes",
                    item.LocalId),
                deferred);
        }

        return new(
            new SyncRunResult(
                item.Reference,
                SyncItemOutcome.Updated,
                id,
                UpdateMessage(existing, updated, changedFields, needsParentLink, relationAdds, relationRemoves),
                item.LocalId),
            deferred);
    }

    private async Task<int?> ResolveTargetAsync(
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

    private async Task ApplyDeferredLinksAsync(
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
                string detail = RelationLinkDetail(additions.Count, relationRemoves);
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

    private void LogOutcome(int position, int total, SyncRunResult result)
    {
        if (!_logger.IsEnabled)
        {
            return;
        }

        StringBuilder message = new StringBuilder();
        message.Append('[').Append(position).Append('/').Append(total).Append("] ");
        message.Append(result.Reference).Append(": ");
        message.Append(result.Outcome.ToString().ToUpperInvariant());
        if (result.Id is { } id)
        {
            message.Append(" #").Append(id);
        }

        if (!string.IsNullOrEmpty(result.Message))
        {
            message.Append(" — ").Append(result.Message);
        }

        _logger.Log("sync", message.ToString());
    }

    private static bool IsRedundantFieldOperation(
        WorkItemPatchOperation operation,
        IReadOnlyDictionary<string, string> fields)
    {
        if (operation.Kind is not (PatchOperationKind.Add or PatchOperationKind.Replace)
            || !operation.Path.StartsWith(FieldPathPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        string fieldName = operation.Path[FieldPathPrefix.Length..];
        if (!fields.TryGetValue(fieldName, out string? currentValue)
            || operation.Value is not string desiredValue)
        {
            return false;
        }

        if (string.Equals(fieldName, WorkItemFields.Description, StringComparison.OrdinalIgnoreCase))
        {
            return DescriptionHtmlComparer.AreEquivalent(currentValue, desiredValue);
        }

        // Titles are opaque text: "007" and "7" are different titles, not the same number.
        if (string.Equals(fieldName, WorkItemFields.Title, StringComparison.OrdinalIgnoreCase))
        {
            return string.Equals(currentValue, desiredValue, StringComparison.Ordinal);
        }

        // TFS returns identity fields such as System.AssignedTo or custom user fields as
        // "DisplayName <uniqueName>"; a manifest that names the user by display name is unchanged.
        if (IdentityValueComparer.IsIdentityValue(currentValue))
        {
            return IdentityValueComparer.AreEquivalent(currentValue, desiredValue);
        }

        // Only plain decimal syntax is numeric equivalence; thousands separators ("1,000" vs
        // "1000") are intentionally not treated as equal.
        if (decimal.TryParse(
                currentValue,
                NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,
                out decimal currentNumber)
            && decimal.TryParse(
                desiredValue,
                NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,
                out decimal desiredNumber))
        {
            return currentNumber == desiredNumber;
        }

        return string.Equals(currentValue, desiredValue, StringComparison.Ordinal);
    }

    private sealed record ItemExecution(SyncRunResult Result, List<DeferredLinkGroup> DeferredLinks);

    private sealed record DeferredLinkBatch(SyncPlanItem Item, int ResultIndex, List<DeferredLinkGroup> Groups);

    private sealed record DeferredLinkGroup(string RelationType, ReconcileMode Mode, List<WorkItemLink> Links);
}
