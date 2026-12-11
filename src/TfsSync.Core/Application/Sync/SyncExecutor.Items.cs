using TfsSync.Core.Application.Api;

namespace TfsSync.Core.Application.Sync;

/// <summary>
/// Holds the per-item create and update implementation of <see cref="SyncExecutor"/>.
/// </summary>
public sealed partial class SyncExecutor
{
    private async Task<ItemExecution> CreateAsync(
        SyncPlanItem item,
        string progress,
        Dictionary<string, int> ids,
        Dictionary<int, bool> verifiedExternalTargets,
        AttachmentSyncCoordinator coordinator,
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

        IReadOnlyList<WorkItemPatchOperation> plannedOperations =
            await coordinator.RewriteDescriptionImagesAsync(item, project, item.Operations, cancellationToken)
                .ConfigureAwait(false);
        List<WorkItemPatchOperation> operations = new List<WorkItemPatchOperation>(plannedOperations.Count + 1 + item.Links.Count);
        operations.AddRange(plannedOperations);

        if (item.ParentReference is { } parentKey)
        {
            operations.Add(WorkItemPatchBuilder.BuildParentLink(ids[parentKey], _baseUrl));
        }
        else if (item.ParentId is { } externalParentId)
        {
            operations.Add(WorkItemPatchBuilder.BuildParentLink(externalParentId, _baseUrl));
        }

        List<(string RelationType, int TargetId, string? Comment)> additions = [];
        List<DeferredLinkApplier.DeferredLinkGroup> deferred = [];
        foreach (IGrouping<string, WorkItemLink> group in item.Links
            .GroupBy(static link => link.RelationType, StringComparer.OrdinalIgnoreCase)
            .OrderBy(static grouping => grouping.Key, StringComparer.OrdinalIgnoreCase))
        {
            List<(string RelationType, int TargetId, string? Comment)> resolvedLinks = [];
            bool unresolved = false;
            foreach (WorkItemLink link in group)
            {
                int? targetId = await _linkApplier.ResolveTargetAsync(link, ids, verifiedExternalTargets, cancellationToken)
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
                deferred.Add(new DeferredLinkApplier.DeferredLinkGroup(group.Key, item.Reconcile.GetLink(group.Key), [.. group]));
            }
            else
            {
                additions.AddRange(resolvedLinks);
            }
        }

        operations.AddRange(WorkItemDiffer.BuildRelationOperations([], additions, _baseUrl));

        IReadOnlyList<WorkItemPatchOperation> attachmentOperations =
            await coordinator.UploadAndBuildAttachmentOperationsAsync(item, project, item.Attachments, cancellationToken)
                .ConfigureAwait(false);
        operations.AddRange(attachmentOperations);

        TfsWorkItem created = await _client
            .CreateWorkItemAsync(project, workItemType, operations, cancellationToken)
            .ConfigureAwait(false);

        return new(
            new SyncRunResult(
                item.Reference,
                SyncItemOutcome.Created,
                created.Id,
                SyncOutcomeFormatter.CreateMessage(
                    workItemType,
                    created,
                    item,
                    additions.Count,
                    attachmentOperations.Count),
                item.LocalId),
            deferred);
    }

    private async Task<ItemExecution> UpdateAsync(
        SyncPlanItem item,
        string progress,
        Dictionary<string, int> ids,
        Dictionary<int, bool> verifiedExternalTargets,
        AttachmentSyncCoordinator coordinator,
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
            && item.LinkTypes.Count == 0
            && item.Attachments.Count == 0)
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

        string? effectiveProject = item.Project
            ?? (existing.Fields.TryGetValue("System.TeamProject", out string? existingProject)
                && !string.IsNullOrWhiteSpace(existingProject)
                    ? existingProject.Trim()
                    : null);

        IReadOnlyList<WorkItemPatchOperation> plannedOperations =
            await coordinator.RewriteDescriptionImagesAsync(
                    item,
                    effectiveProject,
                    item.Operations,
                    cancellationToken,
                    existingDescriptionHtml: existing.Fields.GetValueOrDefault(WorkItemFields.Description))
                .ConfigureAwait(false);

        List<WorkItemPatchOperation> operations = new List<WorkItemPatchOperation>(
            plannedOperations.Count + 1 + item.Links.Count + item.LinkTypes.Count);
        List<string> changedFields = new List<string>(plannedOperations.Count + 1);
        foreach (WorkItemPatchOperation operation in plannedOperations)
        {
            if (FieldOperationFilter.IsRedundantFieldOperation(operation, existing.Fields))
            {
                continue;
            }

            operations.Add(operation);
            if (FieldOperationFilter.GetFieldName(operation) is { } fieldName)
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
        List<DeferredLinkApplier.DeferredLinkGroup> deferred = [];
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
                int? targetId = await _linkApplier.ResolveTargetAsync(link, ids, verifiedExternalTargets, cancellationToken)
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
                deferred.Add(new DeferredLinkApplier.DeferredLinkGroup(relationType, mode, links));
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

        IReadOnlyList<WorkItemAttachment> missingAttachments =
            AttachmentSyncCoordinator.FindMissingAttachments(item.Attachments, existing);
        IReadOnlyList<WorkItemPatchOperation> attachmentOperations =
            await coordinator.UploadAndBuildAttachmentOperationsAsync(
                    item,
                    effectiveProject,
                    missingAttachments,
                    cancellationToken)
                .ConfigureAwait(false);
        operations.AddRange(attachmentOperations);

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
                SyncOutcomeFormatter.UpdateMessage(
                    existing,
                    updated,
                    changedFields,
                    needsParentLink,
                    relationAdds,
                    relationRemoves,
                    attachmentOperations.Count),
                item.LocalId),
            deferred);
    }

    private void LogOutcome(int position, int total, SyncRunResult result)
    {
        if (!_logger.IsEnabled)
        {
            return;
        }

        _logger.Log("sync", SyncOutcomeFormatter.FormatOutcomeLog(position, total, result));
    }

    private sealed record ItemExecution(
        SyncRunResult Result,
        List<DeferredLinkApplier.DeferredLinkGroup> DeferredLinks);
}
