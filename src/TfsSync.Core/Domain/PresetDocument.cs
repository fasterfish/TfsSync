namespace TfsSync.Core.Domain;

/// <summary>
/// Represents a reusable preset that contributes defaults to work items.
/// </summary>
public sealed record PresetDocument
{
    /// <summary>
    /// Gets the preset name referenced by <c>presets</c> lists in presets, manifest defaults, and work items.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// Gets the names of the presets referenced by this preset.
    /// </summary>
    /// <remarks>
    /// Referenced presets apply in declaration order; later presets override earlier presets, and this
    /// preset overrides every referenced preset.
    /// </remarks>
    public IReadOnlyList<string> Presets { get; init; } = [];

    /// <summary>
    /// Gets the Azure DevOps work item type contributed by the preset.
    /// </summary>
    public string? Type { get; init; }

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
    /// Gets the short link aliases contributed by the preset, mapping an alias to a TFS relation reference name.
    /// </summary>
    public IReadOnlyDictionary<string, string> LinkAliases { get; init; } = FrozenDictionary<string, string>.Empty;

    /// <summary>
    /// Gets the tags contributed by the preset.
    /// </summary>
    public IReadOnlyList<string> Tags { get; init; } = [];
}
