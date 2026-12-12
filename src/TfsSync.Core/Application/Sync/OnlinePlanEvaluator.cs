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
/// Represents the current and desired value of one field that an online dry run would change.
/// </summary>
/// <param name="Field">The Azure DevOps field reference name.</param>
/// <param name="CurrentValue">
/// The current server value, or <see langword="null"/> when the item is created or the value is absent.
/// </param>
/// <param name="DesiredValue">The desired value, or <see langword="null"/> when the field is removed.</param>
public sealed record OnlineFieldChange(string Field, string? CurrentValue, string? DesiredValue);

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

    /// <summary>
    /// Gets the per-field current and desired values; empty when no field would change.
    /// </summary>
    public IReadOnlyList<OnlineFieldChange> FieldChanges { get; init; } = [];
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
/// The evaluator only calls the read-only <see cref="ITfsClient.GetWorkItemsBatchAsync"/> and
/// <see cref="ITfsClient.GetWorkItemAsync"/>; it never creates or updates work items, which keeps
/// <c>apply --dry-run --online</c> strictly read-only.
/// </remarks>
public sealed partial class OnlinePlanEvaluator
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

        Dictionary<int, TfsWorkItem> prefetched =
            await PrefetchUpdatesAsync(plan, cancellationToken).ConfigureAwait(false);

        List<OnlinePlanItem> items = new List<OnlinePlanItem>(plan.Items.Count);
        for (int index = 0; index < plan.Items.Count; index++)
        {
            SyncPlanItem item = plan.Items[index];
            items.Add(item.Operation == SyncOperationKind.Create
                ? EvaluateCreate(item)
                : await EvaluateUpdateAsync(item, prefetched, cancellationToken).ConfigureAwait(false));
        }

        return new OnlinePlanEvaluation(items);
    }

    private static OnlinePlanItem EvaluateCreate(SyncPlanItem item)
    {
        List<string> changedFields = [];
        List<OnlineFieldChange> fieldChanges = [];
        foreach (WorkItemPatchOperation operation in item.Operations)
        {
            if (FieldOperationFilter.GetFieldName(operation) is { } fieldName)
            {
                changedFields.Add(fieldName);
                fieldChanges.Add(new OnlineFieldChange(
                    fieldName,
                    CurrentValue: null,
                    DesiredValue: FormatOperationValue(operation.Value)));
            }
        }

        if (item.TagsDeclared
            && item.Tags.Count > 0
            && !changedFields.Contains(WorkItemFields.Tags, StringComparer.OrdinalIgnoreCase))
        {
            changedFields.Add(WorkItemFields.Tags);
            fieldChanges.Add(new OnlineFieldChange(
                WorkItemFields.Tags,
                CurrentValue: null,
                DesiredValue: string.Join("; ", item.Tags)));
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
            FieldChanges = fieldChanges,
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

    private static string? FormatOperationValue(object? value) => value switch
    {
        null => null,
        string text => text,
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString(),
    };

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
