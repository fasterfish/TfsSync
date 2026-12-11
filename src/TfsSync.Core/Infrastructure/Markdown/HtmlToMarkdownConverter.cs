using TfsSync.Core.Application.Html;

namespace TfsSync.Core.Infrastructure.Markdown;

/// <summary>
/// Deterministic, dependency-free conversion of TFS HTML descriptions into CommonMark/GFM Markdown.
/// </summary>
public sealed class HtmlToMarkdownConverter : IHtmlToMarkdownConverter
{
    /// <inheritdoc />
    public string Convert(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return string.Empty;
        }

        string normalized = html
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n');
        HtmlElement root = HtmlNodeParser.Parse(normalized);
        string rendered = HtmlToMarkdownRenderer.Render(root.Children);
        return HtmlMarkdownPostProcessor.Process(rendered);
    }
}
