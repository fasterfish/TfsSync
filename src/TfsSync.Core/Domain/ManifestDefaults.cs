namespace TfsSync.Core.Domain;

/// <summary>
/// Represents manifest-wide defaults inherited by every work item.
/// </summary>
/// <remarks>
/// The shape matches a preset body (without <c>name</c>) so the same template rules apply to
/// presets, inline presets, and manifest defaults.
/// </remarks>
public sealed record ManifestDefaults
{
    /// <summary>
    /// Gets the presets applied to every work item that does not declare its own <c>presets</c> list.
    /// </summary>
    /// <remarks>
    /// Presets merge in declaration order; later presets override earlier presets.
    /// </remarks>
    public IReadOnlyList<string> Presets { get; init; } = [];

    /// <summary>
    /// Gets the default Azure DevOps work item type used when neither the item nor its presets declare one.
    /// </summary>
    public string? Type { get; init; }

    /// <summary>
    /// Gets the default HTML rendering profile.
    /// </summary>
    public string? HtmlProfile { get; init; }

    /// <summary>
    /// Gets the default field values contributed to every work item.
    /// </summary>
    public IReadOnlyDictionary<string, string> Fields { get; init; } = FrozenDictionary<string, string>.Empty;

    /// <summary>
    /// Gets the default short field aliases, mapping an alias to a TFS field reference name.
    /// </summary>
    public IReadOnlyDictionary<string, string> FieldAliases { get; init; } = FrozenDictionary<string, string>.Empty;

    /// <summary>
    /// Gets the default short link aliases, mapping an alias to a TFS relation reference name.
    /// </summary>
    public IReadOnlyDictionary<string, string> LinkAliases { get; init; } = FrozenDictionary<string, string>.Empty;

    /// <summary>
    /// Gets the default tags contributed to every work item.
    /// </summary>
    public IReadOnlyList<string> Tags { get; init; } = [];
}
