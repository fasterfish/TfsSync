using System.Collections.Frozen;

namespace TfsSync.Core.Domain;

/// <summary>
/// Represents a reusable preset that contributes defaults to work items.
/// </summary>
public sealed record PresetDocument
{
    /// <summary>
    /// Gets the preset name used by <c>extends</c> references and manifest <c>preset</c> values.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// Gets the name of the preset this preset inherits from, if any.
    /// </summary>
    public string? Extends { get; init; }

    /// <summary>
    /// Gets the Azure DevOps work item type contributed by the preset.
    /// </summary>
    public string? WorkItemType { get; init; }

    /// <summary>
    /// Gets the HTML rendering profile contributed by the preset.
    /// </summary>
    public string? HtmlProfile { get; init; }

    /// <summary>
    /// Gets the field values contributed by the preset.
    /// </summary>
    public IReadOnlyDictionary<string, string> Fields { get; init; } = FrozenDictionary<string, string>.Empty;

    /// <summary>
    /// Gets the tags contributed by the preset.
    /// </summary>
    public IReadOnlyList<string> Tags { get; init; } = [];
}
