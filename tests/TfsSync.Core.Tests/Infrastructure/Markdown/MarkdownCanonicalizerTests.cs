using TfsSync.Core.Application.Html;
using TfsSync.Core.Domain;
using TfsSync.Core.Infrastructure.Markdown;

namespace TfsSync.Core.Tests.Infrastructure.Markdown;

public sealed class MarkdownCanonicalizerTests
{
    private readonly MarkdownCanonicalizer _canonicalizer = new(new HtmlTransformer());

    [Fact]
    public void Constructor_NullTransformer_ThrowsArgumentNullException()
    {
        Should.Throw<ArgumentNullException>(() => new MarkdownCanonicalizer(null!));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \n\t ")]
    public void Canonicalize_BlankMarkdown_ReturnsEmptyInEveryProfile(string? markdown)
    {
        _canonicalizer.Canonicalize(markdown, HtmlStyleProfile.Plain).ShouldBeEmpty();
        _canonicalizer.Canonicalize(markdown, HtmlStyleProfile.Default).ShouldBeEmpty();
        _canonicalizer.Canonicalize(markdown, HtmlStyleProfile.InlineStyled).ShouldBeEmpty();
    }

    [Fact]
    public void Canonicalize_Heading_RendersHeadingElement()
    {
        string result = _canonicalizer.Canonicalize("# Title", HtmlStyleProfile.Plain);

        result.ShouldBe("<h1 id=\"title\">Title</h1>\n");
    }

    [Fact]
    public void Canonicalize_Table_RendersTableForPlainProfile()
    {
        const string Markdown = "| A | B |\n| --- | --- |\n| 1 | 2 |";

        string result = _canonicalizer.Canonicalize(Markdown, HtmlStyleProfile.Plain);

        result.ShouldContain("<table>");
        result.ShouldContain("<th>A</th>");
        result.ShouldContain("<td>1</td>");
        result.ShouldNotContain("style=");
    }

    [Fact]
    public void Canonicalize_Table_InlineStyledAddsCellStyles()
    {
        const string Markdown = "| A |\n| --- |\n| 1 |";

        string result = _canonicalizer.Canonicalize(Markdown, HtmlStyleProfile.InlineStyled);

        result.ShouldContain("<table style=\"border-collapse:collapse;");
        result.ShouldContain("<th style=\"border:1px solid #d0d7de;");
        result.ShouldContain("<td style=\"border:1px solid #d0d7de;");
    }

    [Fact]
    public void Canonicalize_FencedCode_RendersLanguageClass()
    {
        const string Markdown = "```csharp\nvar x = 1;\n```";

        string result = _canonicalizer.Canonicalize(Markdown, HtmlStyleProfile.Plain);

        result.ShouldContain("<pre><code class=\"language-csharp\">var x = 1;");
    }

    [Fact]
    public void Canonicalize_FencedCode_InlineStyledStylesPreButNotNestedCode()
    {
        const string Markdown = "```csharp\nvar x = 1;\n```";

        string result = _canonicalizer.Canonicalize(Markdown, HtmlStyleProfile.InlineStyled);

        result.ShouldContain("<pre style=\"background-color:#f6f8fa;");
        result.ShouldContain("<code class=\"language-csharp\">");
        result.ShouldNotContain("font-family:Consolas");
    }

    [Fact]
    public void Canonicalize_Blockquote_RendersQuoteForPlainProfile()
    {
        string result = _canonicalizer.Canonicalize("> quoted **text**", HtmlStyleProfile.Plain);

        result.ShouldContain("<blockquote>");
        result.ShouldContain("<strong>text</strong>");
        result.ShouldNotContain("style=");
    }

    [Fact]
    public void Canonicalize_Blockquote_InlineStyledAddsQuoteStyle()
    {
        string result = _canonicalizer.Canonicalize("> quoted", HtmlStyleProfile.InlineStyled);

        result.ShouldContain("<blockquote style=\"border-left:4px solid #d0d7de;");
    }

    [Fact]
    public void Canonicalize_StyleAndScriptElements_AreStripped()
    {
        const string Markdown = "<style>body { color: red; }</style>\n\n# Hi\n\n<script>alert('x')</script>";

        string result = _canonicalizer.Canonicalize(Markdown, HtmlStyleProfile.Plain);

        result.ShouldContain("<h1 id=\"hi\">Hi</h1>");
        result.ShouldNotContain("<style", Case.Insensitive);
        result.ShouldNotContain("<script", Case.Insensitive);
        result.ShouldNotContain("color: red");
        result.ShouldNotContain("alert(");
    }

    [Fact]
    public void Canonicalize_Profiles_ProduceDifferentOutput()
    {
        const string Markdown = "| A |\n| --- |\n| 1 |";

        string plain = _canonicalizer.Canonicalize(Markdown, HtmlStyleProfile.Plain);
        string defaultProfile = _canonicalizer.Canonicalize(Markdown, HtmlStyleProfile.Default);
        string inline = _canonicalizer.Canonicalize(Markdown, HtmlStyleProfile.InlineStyled);

        plain.ShouldNotContain("tfs-description-content");
        defaultProfile.ShouldStartWith("<div class=\"tfs-description-content\">");
        defaultProfile.ShouldNotContain("style=");
        inline.ShouldContain("style=\"border-collapse:collapse;");
        string.Equals(inline, defaultProfile, StringComparison.Ordinal).ShouldBeFalse();
    }

    [Fact]
    public void Canonicalize_RepeatedRuns_AreDeterministic()
    {
        const string Markdown = "# Title\n\n| A |\n| --- |\n| 1 |\n\n> quote\n\n```\ncode\n```";

        string first = _canonicalizer.Canonicalize(Markdown, HtmlStyleProfile.InlineStyled);
        string second = _canonicalizer.Canonicalize(Markdown, HtmlStyleProfile.InlineStyled);

        second.ShouldBe(first);
    }

    [Fact]
    public void Canonicalize_TwoIndependentInstances_ProduceIdenticalOutput()
    {
        const string Markdown = "# Title\n\n- one\n- two";

        string first = _canonicalizer.Canonicalize(Markdown, HtmlStyleProfile.Default);
        string second = new MarkdownCanonicalizer(new HtmlTransformer()).Canonicalize(Markdown, HtmlStyleProfile.Default);

        second.ShouldBe(first);
    }

    [Fact]
    public void Canonicalize_Output_UsesLineFeedOnly()
    {
        string result = _canonicalizer.Canonicalize("# Title\n\ntext", HtmlStyleProfile.Default);

        result.ShouldNotContain("\r");
    }
}
