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
    /// Gets the names of the presets this preset inherits from.
    /// </summary>
    /// <remarks>
    /// Parents apply in declaration order; later parents override earlier parents, and this
    /// preset overrides every parent.
    /// </remarks>
    public IReadOnlyList<string> Extends { get; init; } = [];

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
    /// Gets the short field aliases contributed by the preset, mapping an alias to a TFS field reference name.
    /// </summary>
    public IReadOnlyDictionary<string, string> FieldAliases { get; init; } = FrozenDictionary<string, string>.Empty;

    /// <summary>
    /// Gets the tags contributed by the preset.
    /// </summary>
    public IReadOnlyList<string> Tags { get; init; } = [];
}
