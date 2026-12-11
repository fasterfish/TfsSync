using System.Text.Json.Serialization;

namespace TfsSync.Cli.Infrastructure;

/// <summary>
/// The machine-readable payload written by <c>apply --dry-run --json</c>.
/// </summary>
internal sealed class ApplyDryRunJson
{
    public bool DryRun { get; init; }

    public int CreateCount { get; init; }

    public int UpdateCount { get; init; }

    public int LinkCount { get; init; }

    public ApplyDryRunItemJson[] Items { get; init; } = [];
}

/// <summary>
/// One planned work item inside <see cref="ApplyDryRunJson"/>.
/// </summary>
internal sealed class ApplyDryRunItemJson
{
    public string? LocalId { get; init; }

    public int? Id { get; init; }

    public string Operation { get; init; } = string.Empty;

    public int Depth { get; init; }

    public string? ParentLocalId { get; init; }

    public int? ParentId { get; init; }

    public string? Project { get; init; }

    public string? WorkItemType { get; init; }

    public string? Title { get; init; }

    public bool ClearsParent { get; init; }

    public bool TagsDeclared { get; init; }

    public string[] Tags { get; init; } = [];

    public ApplyDryRunReconcileJson Reconcile { get; init; } = new();

    public ApplyDryRunLinkJson[] Links { get; init; } = [];

    public string[] Attachments { get; init; } = [];
}

/// <summary>
/// The effective collection reconciliation policy inside <see cref="ApplyDryRunItemJson"/>.
/// </summary>
internal sealed class ApplyDryRunReconcileJson
{
    public Dictionary<string, string> Fields { get; init; } = new(StringComparer.Ordinal);

    public Dictionary<string, string> Links { get; init; } = new(StringComparer.Ordinal);
}

/// <summary>
/// One arbitrary work item link inside <see cref="ApplyDryRunItemJson"/>.
/// </summary>
internal sealed class ApplyDryRunLinkJson
{
    public string Rel { get; init; } = string.Empty;

    public string? TargetLocalId { get; init; }

    public int? TargetId { get; init; }
}

/// <summary>
/// The machine-readable payload written by an online read-only <c>apply --dry-run --online --json</c>.
/// </summary>
internal sealed class ApplyOnlineDryRunJson
{
    public bool DryRun { get; init; }

    public bool Online { get; init; }

    public int CreateCount { get; init; }

    public int UpdateCount { get; init; }

    public int UnchangedCount { get; init; }

    public int ErrorCount { get; init; }

    public ApplyOnlineDryRunItemJson[] Items { get; init; } = [];
}

/// <summary>
/// One evaluated work item inside <see cref="ApplyOnlineDryRunJson"/>.
/// </summary>
internal sealed class ApplyOnlineDryRunItemJson
{
    public string? LocalId { get; init; }

    public int? Id { get; init; }

    public string Action { get; init; } = string.Empty;

    public int? CurrentRev { get; init; }

    public string? WorkItemType { get; init; }

    public string? Title { get; init; }

    public string[] ChangedFields { get; init; } = [];

    public ApplyOnlineFieldChangeJson[] FieldChanges { get; init; } = [];

    public ApplyOnlineParentChangeJson? ParentChange { get; init; }

    public ApplyOnlineLinkChangeJson[] LinkChanges { get; init; } = [];

    public string[] AttachmentsToAdd { get; init; } = [];

    public string? Error { get; init; }
}

/// <summary>
/// One changed field inside <see cref="ApplyOnlineDryRunItemJson"/>.
/// </summary>
internal sealed class ApplyOnlineFieldChangeJson
{
    public string Field { get; init; } = string.Empty;

    public string? CurrentValue { get; init; }

    public string? DesiredValue { get; init; }
}

/// <summary>
/// The parent hierarchy difference inside <see cref="ApplyOnlineDryRunItemJson"/>.
/// </summary>
internal sealed class ApplyOnlineParentChangeJson
{
    public int? CurrentParentId { get; init; }

    public int? DesiredParentId { get; init; }

    public string? DesiredParentLocalId { get; init; }

    public bool Detached { get; init; }
}

/// <summary>
/// One link difference inside <see cref="ApplyOnlineDryRunItemJson"/>.
/// </summary>
internal sealed class ApplyOnlineLinkChangeJson
{
    public string RelationType { get; init; } = string.Empty;

    public string Kind { get; init; } = string.Empty;

    public string Target { get; init; } = string.Empty;
}

/// <summary>
/// The machine-readable payload written by a live <c>apply --json</c>.
/// </summary>
internal sealed class ApplyLiveJson
{
    public bool DryRun { get; init; }

    public bool WriteBackApplied { get; init; }

    public int CreatedCount { get; init; }

    public int UpdatedCount { get; init; }

    public int UnchangedCount { get; init; }

    public int SkippedCount { get; init; }

    public int FailedCount { get; init; }

    public ApplyLiveItemJson[] Items { get; init; } = [];
}

/// <summary>
/// One executed work item inside <see cref="ApplyLiveJson"/>.
/// </summary>
internal sealed class ApplyLiveItemJson
{
    public string? LocalId { get; init; }

    public int? Id { get; init; }

    public string Outcome { get; init; } = string.Empty;

    public string? Message { get; init; }
}

/// <summary>
/// The machine-readable payload written by <c>query --json</c>.
/// </summary>
internal sealed class QueryResultJson
{
    public string Project { get; init; } = string.Empty;

    public string Wiql { get; init; } = string.Empty;

    public int TotalCount { get; init; }

    public int ReturnedCount { get; init; }

    public bool Truncated { get; init; }

    public QueryItemJson[] Items { get; init; } = [];
}

/// <summary>
/// One work item inside <see cref="QueryResultJson"/>.
/// </summary>
internal sealed class QueryItemJson
{
    public int Id { get; init; }

    public string WorkItemType { get; init; } = string.Empty;

    public string State { get; init; } = string.Empty;

    public string Title { get; init; } = string.Empty;

    public string AssignedTo { get; init; } = string.Empty;

    public string AreaPath { get; init; } = string.Empty;

    public string IterationPath { get; init; } = string.Empty;

    public string[] Tags { get; init; } = [];
}

/// <summary>
/// Source-generated JSON metadata for the <c>apply --json</c> payloads.
/// </summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(ApplyDryRunJson))]
[JsonSerializable(typeof(ApplyOnlineDryRunJson))]
[JsonSerializable(typeof(ApplyLiveJson))]
[JsonSerializable(typeof(QueryResultJson))]
internal sealed partial class CliJsonContext : JsonSerializerContext;
