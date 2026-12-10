using TfsSync.Core.Infrastructure.Markdown;

namespace TfsSync.Core.Tests.Infrastructure.Markdown;

public sealed class HtmlToMarkdownConverterTests
{
    private readonly HtmlToMarkdownConverter _converter = new();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  \r\n\t ")]
    public void Convert_BlankInput_ReturnsEmpty(string? html)
    {
        _converter.Convert(html).ShouldBeEmpty();
    }

    [Fact]
    public void Convert_UnquotedTfsWrapper_RendersDefinitionOfDoneListWithLinks()
    {
        const string html = """
            <div class=tfs-description-content>
            <p><strong>Definition of Done</strong></p>
            <ul>
            <li>Unit tests pass</li>
            <li>Code reviewed by a peer</li>
            <li>Docs updated in <a href="https://example.com/wiki">the wiki</a></li>
            </ul>
            </div>
            """;

        string markdown = _converter.Convert(html);

        markdown.ShouldBe("""
            **Definition of Done**

            - Unit tests pass
            - Code reviewed by a peer
            - Docs updated in [the wiki](https://example.com/wiki)
            """);
    }

    [Fact]
    public void Convert_Headings_RendersHashPrefixesForAllLevels()
    {
        const string html = "<h1>One</h1><h2>Two</h2><h3>Three</h3><h4>Four</h4><h5>Five</h5><h6>Six</h6>";

        string markdown = _converter.Convert(html);

        markdown.ShouldBe("""
            # One

            ## Two

            ### Three

            #### Four

            ##### Five

            ###### Six
            """);
    }

    [Fact]
    public void Convert_ParagraphsBreaksAndRules_RendersBlankLinesAndThematicBreak()
    {
        const string html = "<p>First<br/>Second</p><hr><p>Third</p>";

        string markdown = _converter.Convert(html);

        markdown.ShouldBe("""
            First
            Second

            ---

            Third
            """);
    }

    [Fact]
    public void Convert_InlineFormatting_RendersEmphasisStrikethroughAndCodeSpans()
    {
        const string html = "<p><b>bold</b> <i>italic</i> <s>gone</s> <code>var x</code> <code>a ` b</code></p>";

        string markdown = _converter.Convert(html);

        markdown.ShouldBe("**bold** *italic* ~~gone~~ `var x` ``a ` b``");
    }

    [Fact]
    public void Convert_FencedCodeBlock_PreservesIndentationLanguageAndEntities()
    {
        const string html = "<pre><code class=\"language-csharp\">public class A\n{\n    public string? Name { get; set; } // &amp; more\n}</code></pre>";

        string markdown = _converter.Convert(html);

        markdown.ShouldBe("""
            ```csharp
            public class A
            {
                public string? Name { get; set; } // & more
            }
            ```
            """);
    }

    [Fact]
    public void Convert_FencedCodeBlock_WithBackticksInContent_UsesLongerFence()
    {
        const string html = "<pre>alpha\n```\nomega</pre>";

        string markdown = _converter.Convert(html);

        markdown.ShouldBe("""
            ````
            alpha
            ```
            omega
            ````
            """);
    }

    [Fact]
    public void Convert_NestedLists_IndentsTwoSpacesPerLevel()
    {
        const string html = """
            <ul>
            <li>Parent
            <ol>
            <li>Child one</li>
            <li>Child two
            <ul><li>Grandchild</li></ul>
            </li>
            </ol>
            </li>
            <li>Second parent</li>
            </ul>
            """;

        string markdown = _converter.Convert(html);

        markdown.ShouldBe("""
            - Parent
              1. Child one
              2. Child two
                - Grandchild
            - Second parent
            """);
    }

    [Fact]
    public void Convert_Blockquote_PrefixesEveryLine()
    {
        const string html = "<blockquote><p>Quoted</p><p>Still quoted</p></blockquote>";

        string markdown = _converter.Convert(html);

        markdown.ShouldBe("""
            > Quoted
            >
            > Still quoted
            """);
    }

    [Fact]
    public void Convert_Table_RendersGfmWithInlineStylesAndEscapedPipes()
    {
        const string html = """
            <table style="border-collapse:collapse;margin:0.5em 0;">
            <thead>
            <tr>
            <th style="border:1px solid #d0d7de;padding:4px 8px;text-align:left;">Name</th>
            <th style="text-align:left;">Value</th>
            </tr>
            </thead>
            <tbody>
            <tr>
            <td style="border:1px solid #d0d7de;">a | b</td>
            <td>line<br>two</td>
            </tr>
            </tbody>
            </table>
            """;

        string markdown = _converter.Convert(html);

        markdown.ShouldBe("""
            | Name | Value |
            | --- | --- |
            | a \| b | line two |
            """);
    }

    [Fact]
    public void Convert_LinksAndImages_CoversMissingHrefEmptyTextAndUnsafeUrls()
    {
        const string html = """
            <p><a href="https://example.com">https://example.com</a></p>
            <p><a href="https://example.com"></a></p>
            <p><a>plain text</a></p>
            <p><a href="javascript:alert(1)">unsafe</a></p>
            <p><img src="https://example.com/image.png" alt="Diagram"></p>
            """;

        string markdown = _converter.Convert(html);

        markdown.ShouldBe("""
            https://example.com

            https://example.com

            plain text

            unsafe

            ![Diagram](https://example.com/image.png)
            """);
    }

    [Fact]
    public void Convert_UnsafeElementsAndComments_AreRemovedWithTheirContents()
    {
        const string html = """
            <div>
            <!-- hidden note -->
            <script>alert('x')</script>
            <style>p { color: red; }</style>
            <iframe src="https://example.com">fallback</iframe>
            <object data="x">object</object>
            <embed src="y">
            <p>Safe text</p>
            </div>
            """;

        string markdown = _converter.Convert(html);

        markdown.ShouldBe("Safe text");
    }

    [Fact]
    public void Convert_MalformedAndUnclosedTags_DoesNotThrowAndUnwrapsText()
    {
        string markdown = _converter.Convert("<div><p>Hello <strong>world</div></span>");

        markdown.ShouldBe("Hello **world**");
        _converter.Convert("<p>a < b and c</p>").ShouldBe("a < b and c");
        _converter.Convert("<ul><li>one<li>two").ShouldBe("- one\n- two");
    }

    [Fact]
    public void Convert_IsDeterministicAcrossRuns()
    {
        const string html = """
            <div class=tfs-description-content>
            <h2>Plan &amp; notes</h2>
            <p>Ship <strong>fast</strong>.</p>
            <ul><li>one<ul><li>nested</li></ul></li></ul>
            <pre><code class="lang-bash">dotnet test &lt;project&gt;</code></pre>
            <table><tr><th>a</th><th>b</th></tr><tr><td>1</td><td>2</td></tr></table>
            </div>
            """;

        string first = _converter.Convert(html);
        string second = new HtmlToMarkdownConverter().Convert(html);

        second.ShouldBe(first);
        first.ShouldNotContain("\r");
    }
}
