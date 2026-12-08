namespace TfsSync.Core.Domain;

/// <summary>
/// Represents a work item after manifest defaults and presets have been resolved.
/// </summary>
public sealed record ResolvedWorkItem
{
    /// <summary>
    /// Gets the unified identifier of the item.
    /// </summary>
    public required WorkItemId Id { get; init; }

    /// <summary>
    /// Gets the Azure DevOps project that contains the item.
    /// </summary>
    public string? Project { get; init; }

    /// <summary>
    /// Gets the effective settings of the item.
    /// </summary>
    public required WorkItemSpec Spec { get; init; }

    /// <summary>
    /// Gets the arbitrary links declared for the item, with link types and targets resolved.
    /// </summary>
    /// <remarks>
    /// Parent links are exposed through <see cref="Parent"/> instead of this list.
    /// </remarks>
    public IReadOnlyList<WorkItemLink> Links { get; init; } = [];

    /// <summary>
    /// Gets the resolved parent link target, or <see langword="null"/> when no parent is declared.
    /// </summary>
    public LinkTarget? Parent { get; init; }

    /// <summary>
    /// Gets a value indicating whether the item declared an explicit <c>links.parent: null</c>.
    /// </summary>
    /// <remarks>
    /// The planner and executor use this flag to detach an existing server parent.
    /// </remarks>
    public bool ClearsParent { get; init; }

    /// <summary>
    /// Gets a value indicating whether the resolved fields declared <c>System.Tags</c>.
    /// </summary>
    /// <remarks>
    /// An omitted tags field is unmanaged, so server tags are left untouched. An explicitly empty
    /// declaration is managed and clears tags when the reconciliation policy is <c>replace</c>.
    /// </remarks>
    public bool DeclaresTags { get; init; }

    /// <summary>
    /// Gets the canonical multi-target link types that the manifest declares.
    /// </summary>
    /// <remarks>
    /// Declared types are managed even when every declaration is an explicit empty list. Types that
    /// are absent from this set and from <see cref="Links"/> are unmanaged.
    /// </remarks>
    public IReadOnlySet<string> DeclaredLinkTypes { get; init; } = FrozenSet<string>.Empty;

    /// <summary>
    /// Gets the effective server reconciliation policy for collections.
    /// </summary>
    public ReconcilePolicy Reconcile { get; init; } = new();
}
