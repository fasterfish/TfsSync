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
    /// The planner uses this flag to detach a parent; task 2 owns the server-side diff behavior.
    /// </remarks>
    public bool ClearsParent { get; init; }
}
