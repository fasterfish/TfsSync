using System.Globalization;
using TfsSync.Core.Application.Api;

namespace TfsSync.Core.Application.Sync;

/// <summary>
/// Implements the update half of <see cref="OnlinePlanEvaluator"/>.
/// </summary>
public sealed partial class OnlinePlanEvaluator
{
    private static bool HasManagedChanges(SyncPlanItem item) =>
        item.Operations.Count > 0
        || item.TagsDeclared
        || item.ClearsParent || item.ParentReference is not null || item.ParentId is not null
        || item.LinkTypes.Count > 0
        || item.Attachments.Count > 0;

    private async Task<Dictionary<int, TfsWorkItem>> PrefetchUpdatesAsync(
        SyncPlan plan,
        CancellationToken cancellationToken)
    {
        List<int> fetchIds = [];
        HashSet<int> seen = [];
        foreach (SyncPlanItem item in plan.Items)
        {
            if (item.Operation == SyncOperationKind.Update
                && HasManagedChanges(item)
                && item.TfsId is { } tfsId
                && tfsId > 0
                && seen.Add(tfsId))
            {
                fetchIds.Add(tfsId);
            }
        }

        if (fetchIds.Count < 2)
        {
            return [];
        }

        try
        {
            IReadOnlyList<TfsWorkItem>? batch = await _client
                .GetWorkItemsBatchAsync(fetchIds, cancellationToken)
                .ConfigureAwait(false);

            Dictionary<int, TfsWorkItem> prefetched = new Dictionary<int, TfsWorkItem>(fetchIds.Count);
            if (batch is { Count: > 0 })
            {
                foreach (TfsWorkItem workItem in batch)
                {
                    prefetched[workItem.Id] = workItem;
                }
            }

            if (_logger.IsEnabled)
            {
                _logger.Log(
                    "online",
                    $"prefetched {prefetched.Count}/{fetchIds.Count} work item(s) via batch");
            }

            return prefetched;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is TfsApiException or HttpRequestException)
        {
            _logger.Log(
                "online",
                $"batch read failed ({exception.Message}); falling back to per-item reads");
            return [];
        }
    }

    private async Task<OnlinePlanItem> EvaluateUpdateAsync(
        SyncPlanItem item,
        Dictionary<int, TfsWorkItem> prefetched,
        CancellationToken cancellationToken)
    {
        if (!HasManagedChanges(item))
        {
            return Unchanged(item, currentRev: null);
        }

        bool parentManaged = item.ClearsParent || item.ParentReference is not null || item.ParentId is not null;

        TfsWorkItem existing;
        if (prefetched.TryGetValue(item.TfsId!.Value, out TfsWorkItem? cached) && cached is not null)
        {
            existing = cached;
        }
        else
        {
            try
            {
                existing = await _client
                    .GetWorkItemAsync(item.TfsId.Value, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception) when (exception is TfsApiException or HttpRequestException)
            {
                _logger.Log("online", $"{item.Reference}: could not read current state: {exception.Message}");
                return new OnlinePlanItem(
                    item,
                    OnlinePlanAction.Error,
                    CurrentRev: null,
                    ChangedFields: [],
                    ParentDiff: null,
                    LinkChanges: [],
                    exception.Message);
            }
        }

        IReadOnlyList<WorkItemAttachment> missingAttachments =
            AttachmentSyncCoordinator.FindMissingAttachments(item.Attachments, existing);
        List<string> attachmentsToAdd = missingAttachments
            .Select(static attachment => attachment.EffectiveFileName)
            .ToList();

        IReadOnlyList<WorkItemPatchOperation> fieldOperations =
            await AttachmentSyncCoordinator.ReuseExistingDescriptionImagesReadOnlyAsync(
                    item,
                    existing.Fields.GetValueOrDefault(WorkItemFields.Description),
                    item.Operations,
                    cancellationToken)
                .ConfigureAwait(false);

        List<string> changedFields = [];
        List<OnlineFieldChange> fieldChanges = [];
        foreach (WorkItemPatchOperation operation in fieldOperations)
        {
            if (FieldOperationFilter.IsRedundantFieldOperation(operation, existing.Fields)
                || FieldOperationFilter.GetFieldName(operation) is not { } fieldName)
            {
                continue;
            }

            changedFields.Add(fieldName);
            fieldChanges.Add(new OnlineFieldChange(
                fieldName,
                existing.Fields.TryGetValue(fieldName, out string? currentValue) ? currentValue : null,
                operation.Kind == PatchOperationKind.Remove
                    ? null
                    : FormatOperationValue(operation.Value)));
        }

        WorkItemPatchOperation? tagsOperation = item.TagsDeclared
            ? WorkItemDiffer.BuildTagsOperation(
                item.Tags,
                declared: true,
                item.Reconcile.GetField(WorkItemFields.Tags),
                existing.Fields)
            : null;
        if (tagsOperation is not null)
        {
            changedFields.Add(WorkItemFields.Tags);
            fieldChanges.Add(new OnlineFieldChange(
                WorkItemFields.Tags,
                existing.Fields.TryGetValue(WorkItemFields.Tags, out string? currentTags) ? currentTags : null,
                tagsOperation.Kind == PatchOperationKind.Remove
                    ? null
                    : FormatOperationValue(tagsOperation.Value)));
        }

        OnlineParentDiff? parentDiff = null;
        if (parentManaged)
        {
            int? currentParentId = GetCurrentParentId(existing);
            if (item.ParentReference is { } parentLocal)
            {
                parentDiff = new OnlineParentDiff(currentParentId, null, parentLocal, Detached: false);
            }
            else
            {
                WorkItemDiffer.RelationDiff diff = WorkItemDiffer.DiffParent(
                    item.ClearsParent ? null : item.ParentId,
                    existing);
                if (!diff.IsEmpty)
                {
                    parentDiff = new OnlineParentDiff(
                        currentParentId,
                        item.ParentId,
                        DesiredParentLocalId: null,
                        item.ClearsParent);
                }
            }
        }

        List<OnlineLinkChange> linkChanges = [];
        foreach (string relationType in item.LinkTypes.OrderBy(
            static type => type,
            StringComparer.OrdinalIgnoreCase))
        {
            List<int> externalTargets = [];
            List<string> localTargets = [];
            foreach (WorkItemLink link in item.Links)
            {
                if (!string.Equals(link.RelationType, relationType, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (link.TargetId is { } targetId)
                {
                    externalTargets.Add(targetId);
                }

                if (link.TargetLocalId is { } localId)
                {
                    localTargets.Add(localId);
                }
            }

            WorkItemDiffer.RelationDiff diff = WorkItemDiffer.DiffLinkType(
                relationType,
                item.Reconcile.GetLink(relationType),
                externalTargets,
                existing);

            foreach (int removeIndex in diff.RemoveIndexes)
            {
                int? removedTarget = removeIndex >= 0 && removeIndex < existing.Relations.Count
                    ? GetTargetId(existing.Relations[removeIndex])
                    : null;
                linkChanges.Add(new OnlineLinkChange(
                    relationType,
                    OnlineLinkChangeKind.Remove,
                    removedTarget is { } id ? "#" + id.ToString(CultureInfo.InvariantCulture) : "#?"));
            }

            foreach (int targetId in diff.AddTargets)
            {
                linkChanges.Add(new OnlineLinkChange(
                    relationType,
                    OnlineLinkChangeKind.Add,
                    "#" + targetId.ToString(CultureInfo.InvariantCulture)));
            }

            foreach (string localId in localTargets)
            {
                linkChanges.Add(new OnlineLinkChange(relationType, OnlineLinkChangeKind.Add, localId));
            }
        }

        _logger.Log(
            "online",
            $"{item.Reference}: {changedFields.Count} field(s), "
            + $"parent change: {(parentDiff is null ? "no" : "yes")}, "
            + $"{linkChanges.Count} link change(s), "
            + $"{attachmentsToAdd.Count} attachment(s) to add");

        if (changedFields.Count == 0 && parentDiff is null && linkChanges.Count == 0 && attachmentsToAdd.Count == 0)
        {
            return Unchanged(item, existing.Rev);
        }

        return new OnlinePlanItem(
            item,
            OnlinePlanAction.Update,
            existing.Rev,
            changedFields,
            parentDiff,
            linkChanges,
            ErrorMessage: null)
        {
            AttachmentsToAdd = attachmentsToAdd,
            FieldChanges = fieldChanges,
        };
    }
}
