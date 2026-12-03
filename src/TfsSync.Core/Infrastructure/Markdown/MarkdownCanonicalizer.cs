using Markdig;
using TfsSync.Core.Application.Html;
using TfsSync.Core.Domain;

namespace TfsSync.Core.Infrastructure.Markdown;

/// <summary>
/// Renders Markdown with Markdig and delegates sanitization and styling to an <see cref="IHtmlTransformer"/>.
/// </summary>
public sealed class MarkdownCanonicalizer : IDescriptionCanonicalizer
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UseAdvancedExtensions()
        .Build();

    private readonly IHtmlTransformer _htmlTransformer;

    /// <summary>
    /// Initializes a new instance of the <see cref="MarkdownCanonicalizer"/> class.
    /// </summary>
    /// <param name="htmlTransformer">The transformer applied to the rendered HTML.</param>
    /// <exception cref="ArgumentNullException"><paramref name="htmlTransformer"/> is <see langword="null"/>.</exception>
    public MarkdownCanonicalizer(IHtmlTransformer htmlTransformer)
    {
        ArgumentNullException.ThrowIfNull(htmlTransformer);
        _htmlTransformer = htmlTransformer;
    }

    /// <inheritdoc />
    public string Canonicalize(string? markdown, HtmlStyleProfile profile)
    {
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return string.Empty;
        }

        string html = global::Markdig.Markdown.ToHtml(markdown, Pipeline);
        return _htmlTransformer.Transform(html, profile);
    }
}
