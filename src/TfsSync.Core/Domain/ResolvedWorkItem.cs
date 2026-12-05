namespace TfsSync.Core.Domain;

/// <summary>
/// Represents a work item after manifest defaults and presets have been resolved.
/// </summary>
public sealed record ResolvedWorkItem
{
    /// <summary>
    /// Gets the unique key that identifies the item within the manifest.
    /// </summary>
    public required string Key { get; init; }

    /// <summary>
    /// Gets the Azure DevOps project that contains the item.
    /// </summary>
    public string? Project { get; init; }

    /// <summary>
    /// Gets the identifier of the existing work item to update; <see langword="null"/> creates a new item.
    /// </summary>
    public int? Id { get; init; }

    /// <summary>
    /// Gets the effective settings of the item.
    /// </summary>
    public required WorkItemSpec Spec { get; init; }

    /// <summary>
    /// Gets the arbitrary links declared for the item, with link types and target keys resolved.
    /// </summary>
    public IReadOnlyList<WorkItemLink> Links { get; init; } = [];

    /// <summary>
    /// Gets the key of another resolved item that becomes the parent of this item.
    /// </summary>
    public string? ParentKey { get; init; }

    /// <summary>
    /// Gets the identifier of an existing work item that becomes the parent of this item.
    /// </summary>
    public int? ParentId { get; init; }
}
