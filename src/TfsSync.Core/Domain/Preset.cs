namespace TfsSync.Core.Domain;

/// <summary>
/// Represents a named <see cref="WorkItemTemplate"/> that contributes values to work items.
/// </summary>
public sealed record Preset : WorkItemTemplate
{
    /// <summary>
    /// Gets the preset name referenced by <c>presets</c> lists in presets, manifest defaults, and work items.
    /// </summary>
    public required string Name { get; init; }
}
