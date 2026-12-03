using System.Collections.Frozen;

namespace TfsSync.Core.Domain;

/// <summary>
/// Selects how canonicalized HTML is rendered for a TFS work item description.
/// </summary>
public enum HtmlStyleProfile
{
    /// <summary>
    /// Emits the sanitized Markdown HTML without any wrapper or inline styles.
    /// </summary>
    Plain = 0,

    /// <summary>
    /// Wraps the sanitized HTML in the <c>tfs-description-content</c> container.
    /// </summary>
    Default = 1,

    /// <summary>
    /// Wraps the sanitized HTML and adds compact inline styles so tables, code, and quotes render in the TFS Web UI.
    /// </summary>
    InlineStyled = 2,
}

/// <summary>
/// Parses the profile names accepted by manifests, presets, and the CLI.
/// </summary>
public static class HtmlStyleProfileParser
{
    private static readonly FrozenDictionary<string, HtmlStyleProfile> Profiles =
        new Dictionary<string, HtmlStyleProfile>(StringComparer.OrdinalIgnoreCase)
        {
            ["plain"] = HtmlStyleProfile.Plain,
            ["default"] = HtmlStyleProfile.Default,
            ["inline-styled"] = HtmlStyleProfile.InlineStyled,
            ["inlinestyled"] = HtmlStyleProfile.InlineStyled,
        }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Attempts to parse <paramref name="value"/> as an <see cref="HtmlStyleProfile"/>.
    /// </summary>
    /// <param name="value">The profile name; blank input maps to <see cref="HtmlStyleProfile.Default"/>.</param>
    /// <param name="profile">The parsed profile when the method succeeds.</param>
    /// <returns><see langword="true"/> when the name is recognized or blank; otherwise <see langword="false"/>.</returns>
    public static bool TryParse(string? value, out HtmlStyleProfile profile)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            profile = HtmlStyleProfile.Default;
            return true;
        }

        return Profiles.TryGetValue(value.Trim(), out profile);
    }

    /// <summary>
    /// Parses <paramref name="value"/> or returns <see cref="HtmlStyleProfile.Default"/> when it is unknown.
    /// </summary>
    /// <param name="value">The profile name to parse.</param>
    /// <returns>The parsed profile, or <see cref="HtmlStyleProfile.Default"/> for unknown input.</returns>
    public static HtmlStyleProfile ParseOrDefault(string? value)
    {
        return TryParse(value, out HtmlStyleProfile profile) ? profile : HtmlStyleProfile.Default;
    }
}
