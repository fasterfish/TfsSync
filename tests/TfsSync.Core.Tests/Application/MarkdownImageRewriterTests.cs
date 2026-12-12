using TfsSync.Core.Application.Html;

namespace TfsSync.Core.Tests.Application;

public sealed class MarkdownImageRewriterTests
{
    [Fact]
    public void ExtractLocalImageSourcesFromMarkdown_ReadsTitlesAndAngleDestinations()
    {
        const string markdown = """
            # Images
            ![one](images/one.png "First")
            ![two](<images/two picture.png> 'Second')
            """;

        IReadOnlyList<string> sources = MarkdownImageRewriter.ExtractLocalImageSourcesFromMarkdown(markdown);

        sources.ShouldBe(["images/one.png", "images/two picture.png"], ignoreOrder: false);
    }

    [Fact]
    public void ExtractLocalImageSourcesFromMarkdown_IgnoresFencedAndInlineCode()
    {
        const string markdown = """
            ```md
            ![fenced](fenced.png)
            ```
            ~~~html
            <img src="tilde.png">
            ~~~
            Inline `![inline](inline.png)` stays code.
            ![real](real.png)
            """;

        IReadOnlyList<string> sources = MarkdownImageRewriter.ExtractLocalImageSourcesFromMarkdown(markdown);

        sources.ShouldBe(["real.png"]);
    }

    [Fact]
    public void ExtractLocalImageSourcesFromHtml_ReadsQuotedImageTags()
    {
        const string html = """
            <p>before</p>
            <img src="images/a.png" alt="A">
            <IMG SRC='images/b.png'>
            <img src="https://example.com/c.png">
            <span>after</span>
            """;

        IReadOnlyList<string> sources = MarkdownImageRewriter.ExtractLocalImageSourcesFromHtml(html);

        sources.ShouldBe(["images/a.png", "images/b.png"], ignoreOrder: false);
    }

    [Fact]
    public void ExtractLocalImageSourcesFromMarkdown_IgnoresExternalSourcesButKeepsFileUri()
    {
        const string markdown = """
            ![a](http://example.com/a.png)
            ![b](https://example.com/b.png)
            ![c](//cdn.example.com/c.png)
            ![d](data:image/png;base64,AAAA)
            ![e](mailto:owner@example.com)
            ![f](#anchor)
            ![g](file:///tmp/g.png)
            ![h](images/h.png)
            """;

        IReadOnlyList<string> sources = MarkdownImageRewriter.ExtractLocalImageSourcesFromMarkdown(markdown);

        sources.ShouldBe(["file:///tmp/g.png", "images/h.png"], ignoreOrder: false);
    }

    [Fact]
    public void RewriteHtmlImageSources_PreservesOtherAttributesAndEncodesAmpersands()
    {
        const string html = """
            <img alt="A" src="images/a.png" width="10">
            <p src="images/a.png">outside</p>
            """;
        Dictionary<string, Uri> replacements = new(StringComparer.Ordinal)
        {
            ["images/a.png"] = new Uri("https://example.com/a.png?x=1&y=2"),
        };

        string result = MarkdownImageRewriter.RewriteHtmlImageSources(html, replacements);

        result.ShouldContain("src=\"https://example.com/a.png?x=1&amp;y=2\"");
        result.ShouldContain("alt=\"A\"");
        result.ShouldContain("width=\"10\"");
        result.ShouldContain("<p src=\"images/a.png\">outside</p>");
    }

    [Theory]
    [InlineData("<img src='images/a.png'>", "src='https://example.com/a.png?x=1&amp;y=2'")]
    [InlineData("<img src=images/a.png>", "src=https://example.com/a.png?x=1&amp;y=2")]
    public void RewriteHtmlImageSources_HandlesSingleQuotedAndUnquotedValues(string html, string expected)
    {
        Dictionary<string, Uri> replacements = new(StringComparer.Ordinal)
        {
            ["images/a.png"] = new Uri("https://example.com/a.png?x=1&y=2"),
        };

        string result = MarkdownImageRewriter.RewriteHtmlImageSources(html, replacements);

        result.ShouldContain(expected);
    }

    [Theory]
    [InlineData("http://example.com/a.png", true)]
    [InlineData("HTTPS://EXAMPLE.COM/a.png", true)]
    [InlineData("//cdn.example.com/a.png", true)]
    [InlineData("data:image/png;base64,AAAA", true)]
    [InlineData("mailto:owner@example.com", true)]
    [InlineData("cid:image-1", true)]
    [InlineData("#anchor", true)]
    [InlineData("file:///tmp/a.png", false)]
    [InlineData("images/a.png", false)]
    public void IsExternalSource_ClassifiesSources(string source, bool expected)
    {
        MarkdownImageRewriter.IsExternalSource(source).ShouldBe(expected);
    }

    [Fact]
    public void ExtractLocalImageSourcesFromHtml_DecodesHtmlEntities()
    {
        IReadOnlyList<string> sources =
            MarkdownImageRewriter.ExtractLocalImageSourcesFromHtml("<img src=\"./r&amp;d.png\">");

        sources.ShouldBe(["./r&d.png"]);
    }

    [Fact]
    public void RewriteHtmlImageSources_MatchesHtmlEncodedSource()
    {
        const string Html = "<img src=\"./r&amp;d.png\" alt=\"r\">";
        Dictionary<string, Uri> replacements = new(StringComparer.Ordinal)
        {
            ["./r&d.png"] = new Uri("https://example.com/rd.png"),
        };

        string result = MarkdownImageRewriter.RewriteHtmlImageSources(Html, replacements);

        result.ShouldContain("src=\"https://example.com/rd.png\"");
        result.ShouldContain("alt=\"r\"");
    }
}
