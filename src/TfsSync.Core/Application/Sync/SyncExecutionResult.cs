namespace TfsSync.Core.Application.Sync;

/// <summary>
/// Describes what happened to a single planned work item during execution.
/// </summary>
public enum SyncItemOutcome
{
    /// <summary>
    /// The work item was created.
    /// </summary>
    Created = 0,

    /// <summary>
    /// The work item was updated, linked, or both.
    /// </summary>
    Updated = 1,

    /// <summary>
    /// The work item already matched the plan and no request was needed.
    /// </summary>
    Unchanged = 2,

    /// <summary>
    /// The work item was skipped because its parent failed or was skipped.
    /// </summary>
    Skipped = 3,

    /// <summary>
    /// The work item could not be created or updated.
    /// </summary>
    Failed = 4,
}

/// <summary>
/// Represents the execution outcome of a single planned work item.
/// </summary>
public sealed record SyncRunResult
{
    /// <summary>
    /// Gets the manifest key of the work item.
    /// </summary>
    public required string Key { get; init; }

    /// <summary>
    /// Gets the outcome of the operation.
    /// </summary>
    public required SyncItemOutcome Outcome { get; init; }

    /// <summary>
    /// Gets the work item identifier known after execution, when available.
    /// </summary>
    public int? Id { get; init; }

    /// <summary>
    /// Gets an optional human-readable detail, such as a failure reason.
    /// </summary>
    public string? Message { get; init; }
}

/// <summary>
/// Represents the outcome of executing a <see cref="SyncPlan"/>.
/// </summary>
public sealed class SyncExecutionResult
{
    internal SyncExecutionResult(IReadOnlyList<SyncRunResult> items)
    {
        Items = items;
    }

    /// <summary>
    /// Gets the per-item execution results in plan order.
    /// </summary>
    public IReadOnlyList<SyncRunResult> Items { get; }

    /// <summary>
    /// Gets the number of created work items.
    /// </summary>
    public int CreatedCount => Items.Count(static item => item.Outcome == SyncItemOutcome.Created);

    /// <summary>
    /// Gets the number of updated work items.
    /// </summary>
    public int UpdatedCount => Items.Count(static item => item.Outcome == SyncItemOutcome.Updated);

    /// <summary>
    /// Gets the number of unchanged work items.
    /// </summary>
    public int UnchangedCount => Items.Count(static item => item.Outcome == SyncItemOutcome.Unchanged);

    /// <summary>
    /// Gets the number of skipped work items.
    /// </summary>
    public int SkippedCount => Items.Count(static item => item.Outcome == SyncItemOutcome.Skipped);

    /// <summary>
    /// Gets the number of failed work items.
    /// </summary>
    public int FailedCount => Items.Count(static item => item.Outcome == SyncItemOutcome.Failed);

    /// <summary>
    /// Gets a value indicating whether at least one work item failed.
    /// </summary>
    public bool HasFailures => FailedCount > 0;
}
