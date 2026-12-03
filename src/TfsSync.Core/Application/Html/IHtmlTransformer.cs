using TfsSync.Core.Domain;

namespace TfsSync.Core.Application.Html;

/// <summary>
/// Sanitizes rendered HTML and applies a <see cref="HtmlStyleProfile"/>.
/// </summary>
public interface IHtmlTransformer
{
    /// <summary>
    /// Removes unsafe markup from <paramref name="html"/> and applies the requested profile.
    /// </summary>
    /// <param name="html">The HTML produced by the Markdown renderer.</param>
    /// <param name="profile">The HTML style profile to apply.</param>
    /// <returns>Canonical HTML for a TFS work item description.</returns>
    string Transform(string html, HtmlStyleProfile profile);
}
