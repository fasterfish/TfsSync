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
/// Source-generated JSON metadata for the <c>apply --json</c> payloads.
/// </summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(ApplyDryRunJson))]
[JsonSerializable(typeof(ApplyLiveJson))]
internal sealed partial class CliJsonContext : JsonSerializerContext;
