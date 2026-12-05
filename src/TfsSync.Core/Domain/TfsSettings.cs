using System.Diagnostics.CodeAnalysis;

namespace TfsSync.Core.Domain;

/// <summary>
/// Represents the connection and project settings declared under <c>tfs</c> in a manifest.
/// </summary>
public sealed record TfsSettings
{
    /// <summary>
    /// Gets the collection/organization base URL used when neither <c>--url</c> nor
    /// <c>TFS_URL</c> is set.
    /// </summary>
    [SuppressMessage(
        "Design",
        "CA1056:URI-like properties should not be strings",
        Justification = "Manifest settings are raw YAML scalars validated by the connection resolver.")]
    public string? Url { get; init; }

    /// <summary>
    /// Gets the authentication mode (<c>none</c>, <c>pat</c>, or <c>ntlm</c>) used when
    /// neither <c>--auth</c> nor <c>TFS_AUTH</c> is set.
    /// </summary>
    public string? Auth { get; init; }

    /// <summary>
    /// Gets the <c>api-version</c> query value used when neither <c>--api-version</c> nor
    /// <c>TFS_API_VERSION</c> is set.
    /// </summary>
    public string? ApiVersion { get; init; }

    /// <summary>
    /// Gets the default Azure DevOps project name.
    /// </summary>
    public string? Project { get; init; }
}
