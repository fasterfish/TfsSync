using System.Text.Json;
using TfsSync.Core.Application.Sync;

namespace TfsSync.Cli.Infrastructure;

/// <summary>
/// Writes the <c>apply --json</c> payloads without any Spectre.Console tables or markup.
/// </summary>
internal static class ApplyJsonWriter
{
    /// <summary>
    /// Writes the dry-run payload for <paramref name="plan"/>.
    /// </summary>
    /// <param name="console">The target console.</param>
    /// <param name="plan">The plan to serialize.</param>
    public static void WriteDryRun(IAnsiConsole console, SyncPlan plan)
    {
        ArgumentNullException.ThrowIfNull(console);
        ArgumentNullException.ThrowIfNull(plan);

        ApplyDryRunJson payload = new ApplyDryRunJson
        {
            DryRun = true,
            CreateCount = plan.CreateCount,
            UpdateCount = plan.UpdateCount,
            LinkCount = plan.LinkCount,
            Items =
            [
                .. plan.Items.Select(static item => new ApplyDryRunItemJson
                {
                    LocalId = item.LocalId,
                    Id = item.TfsId,
                    Operation = item.Operation == SyncOperationKind.Create ? "create" : "update",
                    Depth = item.Depth,
                    ParentLocalId = item.ParentReference,
                    ParentId = item.ParentId,
                    Project = item.Project,
                    WorkItemType = item.WorkItemType,
                    Title = item.Title,
                    ClearsParent = item.ClearsParent,
                    TagsDeclared = item.TagsDeclared,
                    Tags = [.. item.Tags],
                    Reconcile = new ApplyDryRunReconcileJson
                    {
                        Fields = FormatReconcile(item.Reconcile.Fields),
                        Links = FormatReconcile(item.Reconcile.Links),
                    },
                    Links =
                    [
                        .. item.Links.Select(static link => new ApplyDryRunLinkJson
                        {
                            Rel = link.RelationType,
                            TargetLocalId = link.TargetLocalId,
                            TargetId = link.TargetId,
                        })
                    ],
                    Attachments = [.. item.Attachments.Select(static attachment => attachment.EffectiveFileName)],
                })
            ],
        };

        Write(console, JsonSerializer.Serialize(payload, CliJsonContext.Default.ApplyDryRunJson));
    }

    /// <summary>
    /// Writes the live execution payload.
    /// </summary>
    /// <param name="console">The target console.</param>
    /// <param name="result">The execution result to serialize.</param>
    /// <param name="writeBackApplied">Whether created identifiers were written back to the manifest.</param>
    public static void WriteLive(IAnsiConsole console, SyncExecutionResult result, bool writeBackApplied)
    {
        ArgumentNullException.ThrowIfNull(console);
        ArgumentNullException.ThrowIfNull(result);

        ApplyLiveJson payload = new ApplyLiveJson
        {
            DryRun = false,
            WriteBackApplied = writeBackApplied,
            CreatedCount = result.CreatedCount,
            UpdatedCount = result.UpdatedCount,
            UnchangedCount = result.UnchangedCount,
            SkippedCount = result.SkippedCount,
            FailedCount = result.FailedCount,
            Items =
            [
                .. result.Items.Select(static item => new ApplyLiveItemJson
                {
                    LocalId = item.LocalId,
                    Id = item.Id,
                    Outcome = FormatOutcome(item.Outcome),

                    Message = item.Message,
                })
            ],
        };

        Write(console, JsonSerializer.Serialize(payload, CliJsonContext.Default.ApplyLiveJson));
    }

    /// <summary>
    /// Writes the online read-only dry-run payload for <paramref name="evaluation"/>.
    /// </summary>
    /// <param name="console">The target console.</param>
    /// <param name="evaluation">The online evaluation to serialize.</param>
    public static void WriteOnlineDryRun(IAnsiConsole console, OnlinePlanEvaluation evaluation)
    {
        ArgumentNullException.ThrowIfNull(console);
        ArgumentNullException.ThrowIfNull(evaluation);

        ApplyOnlineDryRunJson payload = new ApplyOnlineDryRunJson
        {
            DryRun = true,
            Online = true,
            CreateCount = evaluation.CreateCount,
            UpdateCount = evaluation.UpdateCount,
            UnchangedCount = evaluation.UnchangedCount,
            ErrorCount = evaluation.ErrorCount,
            Items =
            [
                .. evaluation.Items.Select(static item => new ApplyOnlineDryRunItemJson
                {
                    LocalId = item.PlanItem.LocalId,
                    Id = item.PlanItem.TfsId,
                    Action = FormatOnlineAction(item.Action),
                    CurrentRev = item.CurrentRev,
                    WorkItemType = item.PlanItem.WorkItemType,
                    Title = item.PlanItem.Title,
                    ChangedFields = [.. item.ChangedFields],
                    FieldChanges =
                    [
                        .. item.FieldChanges.Select(static change => new ApplyOnlineFieldChangeJson
                        {
                            Field = change.Field,
                            CurrentValue = change.CurrentValue,
                            DesiredValue = change.DesiredValue,
                        })
                    ],
                    ParentChange = item.ParentDiff is { } parent
                        ? new ApplyOnlineParentChangeJson
                        {
                            CurrentParentId = parent.CurrentParentId,
                            DesiredParentId = parent.DesiredParentId,
                            DesiredParentLocalId = parent.DesiredParentLocalId,
                            Detached = parent.Detached,
                        }
                        : null,
                    LinkChanges =
                    [
                        .. item.LinkChanges.Select(static change => new ApplyOnlineLinkChangeJson
                        {
                            RelationType = change.RelationType,
                            Kind = FormatLinkKind(change.Kind),
                            Target = change.Target,
                        })
                    ],
                    AttachmentsToAdd = [.. item.AttachmentsToAdd],
                    Error = item.ErrorMessage,
                })
            ],
        };

        Write(console, JsonSerializer.Serialize(payload, CliJsonContext.Default.ApplyOnlineDryRunJson));
    }

    private static string FormatOnlineAction(OnlinePlanAction action) => action switch
    {
        OnlinePlanAction.Create => "create",
        OnlinePlanAction.Update => "update",
        OnlinePlanAction.Unchanged => "unchanged",
        OnlinePlanAction.Error => "error",
        _ => "unknown",
    };

    private static string FormatLinkKind(OnlineLinkChangeKind kind) =>
        kind == OnlineLinkChangeKind.Add ? "add" : "remove";

    private static string FormatOutcome(SyncItemOutcome outcome) => outcome switch
    {
        SyncItemOutcome.Created => "created",
        SyncItemOutcome.Updated => "updated",
        SyncItemOutcome.Unchanged => "unchanged",
        SyncItemOutcome.Skipped => "skipped",
        SyncItemOutcome.Failed => "failed",
        _ => "unknown",
    };

    private static Dictionary<string, string> FormatReconcile(
        IReadOnlyDictionary<string, ReconcileMode> policies)
    {
        Dictionary<string, string> result = new(StringComparer.Ordinal);
        foreach (KeyValuePair<string, ReconcileMode> pair in policies.OrderBy(
            static entry => entry.Key,
            StringComparer.Ordinal))
        {
            result[pair.Key] = pair.Value == ReconcileMode.Replace ? "replace" : "append";
        }

        return result;
    }

    private static void Write(IAnsiConsole console, string json) =>
        console.Profile.Out.Writer.WriteLine(json);
}
