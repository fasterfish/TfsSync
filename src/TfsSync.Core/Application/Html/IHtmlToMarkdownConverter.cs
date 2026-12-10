namespace TfsSync.Core.Application.Html;

/// <summary>
/// Converts HTML into CommonMark/GFM Markdown.
/// </summary>
public interface IHtmlToMarkdownConverter
{
    /// <summary>
    /// Converts <paramref name="html"/> into Markdown.
    /// </summary>
    /// <param name="html">The HTML to convert; <see langword="null"/> or whitespace yields an empty string.</param>
    /// <returns>The Markdown representation of <paramref name="html"/>.</returns>
    string Convert(string? html);
}
