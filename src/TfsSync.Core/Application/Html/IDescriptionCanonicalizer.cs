using TfsSync.Core.Domain;

namespace TfsSync.Core.Application.Html;

/// <summary>
/// Converts Markdown into canonical, TFS-safe HTML for a work item description.
/// </summary>
public interface IDescriptionCanonicalizer
{
    /// <summary>
    /// Renders <paramref name="markdown"/> into canonical HTML using <paramref name="profile"/>.
    /// </summary>
    /// <param name="markdown">The Markdown source; blank input produces an empty string.</param>
    /// <param name="profile">The HTML style profile to apply.</param>
    /// <returns>Sanitized HTML that is safe to send to TFS.</returns>
    string Canonicalize(string? markdown, HtmlStyleProfile profile);
}
