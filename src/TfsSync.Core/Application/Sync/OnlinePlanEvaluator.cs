using System.Globalization;
using TfsSync.Core.Application.Api;

namespace TfsSync.Core.Application.Sync;

/// <summary>
/// Identifies what an online dry run would do with a planned work item.
/// </summary>
public enum OnlinePlanAction
{
    /// <summary>
    /// The work item does not exist yet and would be created.
    /// </summary>
    Create = 0,

    /// <summary>
    /// The work item exists and at least one field, the parent, or a link would change.
    /// </summary>
    Update = 1,

    /// <summary>
    /// The work item exists and already matches the manifest.
    /// </summary>
    Unchanged = 2,

    /// <summary>
    /// The current server state could not be read, so the work item was not evaluated.
    /// </summary>
    Error = 3,
}

/// <summary>
/// Identifies whether an online dry run would add or remove a link.
/// </summary>
public enum OnlineLinkChangeKind
{
    /// <summary>
    /// The link would be added.
    /// </summary>
    Add = 0,

    /// <summary>
    /// The link would be removed.
    /// </summary>
    Remove = 1,
}

/// <summary>
/// Represents one link that an online dry run would add or remove.
/// </summary>
/// <param name="RelationType">The canonical TFS relation reference name.</param>
/// <param name="Kind">Whether the link is added or removed.</param>
/// <param name="Target">The target reference, either <c>#1234</c> or a local manifest id.</param>
public sealed record OnlineLinkChange(string RelationType, OnlineLinkChangeKind Kind, string Target);

/// <summary>
/// Represents the parent hierarchy difference that an online dry run would apply.
/// </summary>
/// <param name="CurrentParentId">The current server parent identifier, or <see langword="null"/> for a root item.</param>
/// <param name="DesiredParentId">The desired external parent identifier, or <see langword="null"/>.</param>
/// <param name="DesiredParentLocalId">The desired local parent id, or <see langword="null"/>.</param>
/// <param name="Detached">Whether the manifest detaches the item from its server parent.</param>
public sealed record OnlineParentDiff(
    int? CurrentParentId,
    int? DesiredParentId,
    string? DesiredParentLocalId,
    bool Detached);

/// <summary>
/// Represents the read-only online evaluation of one planned work item.
/// </summary>
/// <param name="PlanItem">The planned work item that was evaluated.</param>
/// <param name="Action">The action the executor would perform.</param>
/// <param name="CurrentRev">The current server revision, or <see langword="null"/> for creates and errors.</param>
/// <param name="ChangedFields">The field reference names that would change.</param>
/// <param name="ParentDiff">The parent hierarchy difference, or <see langword="null"/> when the parent is unchanged.</param>
/// <param name="LinkChanges">The links that would be added or removed.</param>
/// <param name="ErrorMessage">The failure message for <see cref="OnlinePlanAction.Error"/> items.</param>
public sealed record OnlinePlanItem(
    SyncPlanItem PlanItem,
    OnlinePlanAction Action,
    int? CurrentRev,
    IReadOnlyList<string> ChangedFields,
    OnlineParentDiff? ParentDiff,
    IReadOnlyList<OnlineLinkChange> LinkChanges,
    string? ErrorMessage)
{
    /// <summary>
    /// Gets the effective file names of the attachments an apply would upload.
    /// </summary>
    public IReadOnlyList<string> AttachmentsToAdd { get; init; } = [];
}

/// <summary>
/// Represents the read-only result of evaluating a <see cref="SyncPlan"/> against the live server state.
/// </summary>
public sealed class OnlinePlanEvaluation
{
    internal OnlinePlanEvaluation(IReadOnlyList<OnlinePlanItem> items)
    {
        Items = items;
    }

    /// <summary>
    /// Gets the per-item evaluations in plan order.
    /// </summary>
    public IReadOnlyList<OnlinePlanItem> Items { get; }

    /// <summary>
    /// Gets the number of work items that would be created.
    /// </summary>
    public int CreateCount => Items.Count(static item => item.Action == OnlinePlanAction.Create);

    /// <summary>
    /// Gets the number of work items that would be updated.
    /// </summary>
    public int UpdateCount => Items.Count(static item => item.Action == OnlinePlanAction.Update);

    /// <summary>
    /// Gets the number of work items that already match the manifest.
    /// </summary>
    public int UnchangedCount => Items.Count(static item => item.Action == OnlinePlanAction.Unchanged);

    /// <summary>
    /// Gets the number of work items whose server state could not be read.
    /// </summary>
    public int ErrorCount => Items.Count(static item => item.Action == OnlinePlanAction.Error);

    /// <summary>
    /// Gets a value indicating whether at least one work item failed evaluation.
    /// </summary>
    public bool HasErrors => ErrorCount > 0;
}

/// <summary>
/// Evaluates a <see cref="SyncPlan"/> against the live server state without writing anything.
/// </summary>
/// <remarks>
/// The evaluator only calls <see cref="ITfsClient.GetWorkItemAsync"/>; it never creates or updates
/// work items, which keeps <c>apply --dry-run --online</c> strictly read-only.
/// </remarks>
public sealed class OnlinePlanEvaluator
{
    private readonly ITfsClient _client;
    private readonly IDiagnosticLogger _logger;

    /// <summary>
    /// Initializes a new evaluator.
    /// </summary>
    /// <param name="client">The read-only TFS client used to fetch current work item state.</param>
    /// <param name="logger">The optional diagnostic logger; when omitted, diagnostics are discarded.</param>
    /// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
    public OnlinePlanEvaluator(ITfsClient client, IDiagnosticLogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(client);

        _client = client;
        _logger = logger ?? NullDiagnosticLogger.Instance;
    }

    /// <summary>
    /// Evaluates <paramref name="plan"/> without writing to the server.
    /// </summary>
    /// <param name="plan">The plan to evaluate.</param>
    /// <param name="cancellationToken">A token that cancels the evaluation.</param>
    /// <returns>The per-item actions, changed fields, and link differences.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="plan"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the evaluation.</exception>
    public async Task<OnlinePlanEvaluation> EvaluateAsync(
        SyncPlan plan,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);

        List<OnlinePlanItem> items = new List<OnlinePlanItem>(plan.Items.Count);
        for (int index = 0; index < plan.Items.Count; index++)
        {
            SyncPlanItem item = plan.Items[index];
            items.Add(item.Operation == SyncOperationKind.Create
                ? EvaluateCreate(item)
                : await EvaluateUpdateAsync(item, cancellationToken).ConfigureAwait(false));
        }

        return new OnlinePlanEvaluation(items);
    }

    private static OnlinePlanItem EvaluateCreate(SyncPlanItem item)
    {
        List<string> changedFields = [];
        foreach (WorkItemPatchOperation operation in item.Operations)
        {
            if (FieldOperationFilter.GetFieldName(operation) is { } fieldName)
            {
                changedFields.Add(fieldName);
            }
        }

        if (item.TagsDeclared
            && item.Tags.Count > 0
            && !changedFields.Contains(WorkItemFields.Tags, StringComparer.OrdinalIgnoreCase))
        {
            changedFields.Add(WorkItemFields.Tags);
        }

        OnlineParentDiff? parentDiff = item.RequiresParentLink
            ? new OnlineParentDiff(null, item.ParentId, item.ParentReference, false)
            : null;

        List<OnlineLinkChange> linkChanges = new List<OnlineLinkChange>(item.Links.Count);
        foreach (WorkItemLink link in item.Links)
        {
            linkChanges.Add(new OnlineLinkChange(
                link.RelationType,
                OnlineLinkChangeKind.Add,
                FormatTarget(link)));
        }

        List<string> attachmentsToAdd = item.Attachments
            .Select(static attachment => attachment.EffectiveFileName)
            .ToList();

        return new OnlinePlanItem(
            item,
            OnlinePlanAction.Create,
            CurrentRev: null,
            changedFields,
            parentDiff,
            linkChanges,
            ErrorMessage: null)
        {
            AttachmentsToAdd = attachmentsToAdd,
        };
    }

    private async Task<OnlinePlanItem> EvaluateUpdateAsync(
        SyncPlanItem item,
        CancellationToken cancellationToken)
    {
        bool parentManaged = item.ClearsParent || item.ParentReference is not null || item.ParentId is not null;

        if (item.Operations.Count == 0
            && !item.TagsDeclared
            && !parentManaged
            && item.LinkTypes.Count == 0
            && item.Attachments.Count == 0)
        {
            return Unchanged(item, currentRev: null);
        }

        TfsWorkItem existing;
        try
        {
            existing = await _client
                .GetWorkItemAsync(item.TfsId!.Value, cancellationToken)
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
        foreach (WorkItemPatchOperation operation in fieldOperations)
        {
            if (!FieldOperationFilter.IsRedundantFieldOperation(operation, existing.Fields)
                && FieldOperationFilter.GetFieldName(operation) is { } fieldName)
            {
                changedFields.Add(fieldName);
            }
        }

        if (item.TagsDeclared
            && WorkItemDiffer.BuildTagsOperation(
                item.Tags,
                declared: true,
                item.Reconcile.GetField(WorkItemFields.Tags),
                existing.Fields) is not null)
        {
            changedFields.Add(WorkItemFields.Tags);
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
        };
    }

    private static OnlinePlanItem Unchanged(SyncPlanItem item, int? currentRev) =>
        new(
            item,
            OnlinePlanAction.Unchanged,
            currentRev,
            ChangedFields: [],
            ParentDiff: null,
            LinkChanges: [],
            ErrorMessage: null);

    private static string FormatTarget(WorkItemLink link)
    {
        if (link.TargetLocalId is { } localId)
        {
            return localId;
        }

        return link.TargetId is { } targetId
            ? "#" + targetId.ToString(CultureInfo.InvariantCulture)
            : "?";
    }

    private static int? GetCurrentParentId(TfsWorkItem existing)
    {
        foreach (TfsWorkItemRelation relation in existing.Relations)
        {
            if (string.Equals(relation.Rel, WorkItemFields.ParentRelation, StringComparison.OrdinalIgnoreCase))
            {
                return GetTargetId(relation);
            }
        }

        return null;
    }

    private static int? GetTargetId(TfsWorkItemRelation relation)
    {
        if (relation.TargetId is { } targetId)
        {
            return targetId;
        }

        if (relation.Url is null)
        {
            return null;
        }

        string path = relation.Url.AbsolutePath.TrimEnd('/');
        int separator = path.LastIndexOf('/');
        return separator >= 0
            && int.TryParse(path.AsSpan(separator + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int parsed)
                ? parsed
                : null;
    }
}
