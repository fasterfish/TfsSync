using System.Diagnostics.CodeAnalysis;

namespace TfsSync.Core.Domain;

/// <summary>
/// Represents manifest-wide defaults inherited by every work item.
/// </summary>
public sealed record ManifestDefaults
{
    /// <summary>
    /// Gets the default Azure DevOps project name.
    /// </summary>
    public string? Project { get; init; }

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
    /// Gets the default collection/organization base URL used when neither <c>--url</c> nor
    /// <c>TFS_URL</c> is set.
    /// </summary>
    [SuppressMessage(
        "Design",
        "CA1056:URI-like properties should not be strings",
        Justification = "Manifest defaults are raw YAML scalars validated by the connection resolver.")]
    public string? Url { get; init; }

    /// <summary>
    /// Gets the default authentication mode (<c>none</c>, <c>pat</c>, or <c>ntlm</c>) used when
    /// neither <c>--auth</c> nor <c>TFS_AUTH</c> is set.
    /// </summary>
    public string? Auth { get; init; }

    /// <summary>
    /// Gets the default <c>api-version</c> query value used when neither <c>--api-version</c> nor
    /// <c>TFS_API_VERSION</c> is set.
    /// </summary>
    public string? ApiVersion { get; init; }

    /// <summary>
    /// Gets a value indicating whether created work item identifiers are written back into the
    /// manifest after a successful <c>apply</c>.
    /// </summary>
    public bool WriteBack { get; init; }
}
