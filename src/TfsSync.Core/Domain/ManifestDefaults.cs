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
    /// Gets the default HTML rendering profile.
    /// </summary>
    public string? HtmlProfile { get; init; }
}
