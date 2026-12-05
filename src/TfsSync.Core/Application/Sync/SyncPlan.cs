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
    /// Gets the total number of relation links that the executor adds.
    /// </summary>
    /// <remarks>
    /// The count includes every required parent link plus each arbitrary link declared by an item.
    /// </remarks>
    public int LinkCount => Items.Sum(static item => (item.RequiresParentLink ? 1 : 0) + item.Links.Count);
}
