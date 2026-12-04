namespace TfsSync.Core.Application.Sync;

/// <summary>
/// Represents a deterministic, parent-first execution plan for a manifest.
/// </summary>
public sealed class SyncPlan
{
    internal SyncPlan(IReadOnlyList<SyncPlanItem> items)
    {
        Items = items;
    }

    /// <summary>
    /// Gets the work item actions in topological (parent-first) order.
    /// </summary>
    public IReadOnlyList<SyncPlanItem> Items { get; }

    /// <summary>
    /// Gets the number of work items that are created.
    /// </summary>
    public int CreateCount => Items.Count(static item => item.Operation == SyncOperationKind.Create);

    /// <summary>
    /// Gets the number of work items that are updated.
    /// </summary>
    public int UpdateCount => Items.Count(static item => item.Operation == SyncOperationKind.Update);

    /// <summary>
    /// Gets the number of parent links that the executor creates.
    /// </summary>
    public int LinkCount => Items.Count(static item => item.RequiresParentLink);
}
