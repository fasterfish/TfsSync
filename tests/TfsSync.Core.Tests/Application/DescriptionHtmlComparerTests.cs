using TfsSync.Core.Application.Html;

namespace TfsSync.Core.Tests.Application;

public sealed class DescriptionHtmlComparerTests
{
    [Fact]
    public void AreEquivalent_TfsNormalizedPlainHtmlWithUnquotedAttributesAndTrailingSpaces_ReturnsTrue()
    {
        const string Desired =
            "<h1 id=\"overview\">Overview</h1>\n"
            + "<p>Intro paragraph.</p>\n"
            + "<table>\n"
            + "<tr><td>Alpha</td><td>One</td></tr>\n"
            + "</table>\n"
            + "<pre><code class=\"language-csharp\">var x = 1;\n</code></pre>\n";
        const string Current =
            "  <h1 id=overview>Overview </h1>\r\n"
            + "<p>Intro paragraph. </p>\r\n"
            + "<table>\r\n"
            + "<tr><td>Alpha </td><td>One </td></tr>\r\n"
            + "</table>\r\n"
            + "<pre><code class=language-csharp>var x = 1;\r\n</code></pre>\r\n  ";

        DescriptionHtmlComparer.AreEquivalent(Current, Desired).ShouldBeTrue();
    }

    [Fact]
    public void AreEquivalent_TfsNormalizedDefaultHtmlWithUnquotedContainerClass_ReturnsTrue()
    {
        const string Desired =
            "<div class=\"tfs-description-content\">\n"
            + "<h2 id=\"details\">Details</h2>\n"
            + "<p>Body text.</p>\n"
            + "</div>";
        const string Current =
            " <div class=tfs-description-content>\r\n"
            + "<h2 id=details>Details </h2>\r\n"
            + "<p>Body text. </p>\r\n"
            + "</div> ";

        DescriptionHtmlComparer.AreEquivalent(Current, Desired).ShouldBeTrue();
    }

    [Fact]
    public void AreEquivalent_TfsNormalizedInlineStyledHtmlKeepsQuotedStyles_ReturnsTrue()
    {
        const string Desired =
            "<div class=\"tfs-description-content\">\n"
            + "<h2 id=\"details\">Details</h2>\n"
            + "<table style=\"border-collapse:collapse;margin:0.5em 0;\">\n"
            + "<tr><td style=\"border:1px solid #d0d7de;padding:4px 8px;\">Alpha</td></tr>\n"
            + "</table>\n"
            + "</div>";
        const string Current =
            "<div class=tfs-description-content>\r\n"
            + "<h2 id=details>Details </h2>\r\n"
            + "<table style=\"border-collapse:collapse;margin:0.5em 0;\">\r\n"
            + "<tr><td style=\"border:1px solid #d0d7de;padding:4px 8px;\">Alpha </td></tr>\r\n"
            + "</table>\r\n"
            + "</div>";

        DescriptionHtmlComparer.AreEquivalent(Current, Desired).ShouldBeTrue();
    }

    [Fact]
    public void AreEquivalent_TfsNormalizedVoidElementsImgBrHr_ReturnsTrue()
    {
        const string Desired =
            "<p><img src=\"https://tfs/attachments/id?fileName=arch.5be29390.png\" alt=\"Architecture diagram\" /></p>\n"
            + "<br />\n"
            + "<hr />\n";
        const string Current =
            "<p><img src=\"https://tfs/attachments/id?fileName=arch.5be29390.png\" alt=\"Architecture diagram\"> </p>\n"
            + "<br>\n"
            + "<hr>\n";

        DescriptionHtmlComparer.AreEquivalent(Current, Desired).ShouldBeTrue();
    }

    [Fact]
    public void AreEquivalent_VoidElementUnquotedAttributeAdjacentToSelfClose_ReturnsTrue()
    {
        DescriptionHtmlComparer.AreEquivalent("<img src=\"diagram.png\">", "<img src=diagram.png/>").ShouldBeTrue();
    }

    [Fact]
    public void AreEquivalent_VoidElementSrcChange_ReturnsFalse()
    {
        DescriptionHtmlComparer
            .AreEquivalent(
                "<p><img src=\"diagram-changed.png\" alt=\"Diagram\"> </p>",
                "<p><img src=\"diagram.png\" alt=\"Diagram\" /></p>")
            .ShouldBeFalse();
        DescriptionHtmlComparer
            .AreEquivalent(
                "<p><img src=\"diagram.png\" alt=\"Changed\"> </p>",
                "<p><img src=\"diagram.png\" alt=\"Diagram\" /></p>")
            .ShouldBeFalse();
    }

    [Fact]
    public void AreEquivalent_TextChange_ReturnsFalse()
    {
        const string Desired = "<p>Original text.</p>";
        const string Current = "<p>Original text changed. </p>";

        DescriptionHtmlComparer.AreEquivalent(Current, Desired).ShouldBeFalse();
    }

    [Fact]
    public void AreEquivalent_TableCellChange_ReturnsFalse()
    {
        const string Desired = "<table><tr><td>Alpha</td><td>One</td></tr></table>";
        const string Current = "<table><tr><td>Alpha changed </td><td>One </td></tr></table>";

        DescriptionHtmlComparer.AreEquivalent(Current, Desired).ShouldBeFalse();
    }

    [Fact]
    public void AreEquivalent_CodeChangeInsidePreBlock_ReturnsFalse()
    {
        const string Desired = "<pre><code class=\"language-csharp\">var x = 1;</code></pre>";
        const string Current = "<pre><code class=language-csharp>var x = 2;</code></pre>";

        DescriptionHtmlComparer.AreEquivalent(Current, Desired).ShouldBeFalse();
    }

    [Fact]
    public void AreEquivalent_TrailingWhitespaceInsideCodeBlock_IsPreservedAndReturnsFalse()
    {
        const string Desired = "<pre><code class=\"language-csharp\">var x = 1;</code></pre>";
        const string Current = "<pre><code class=language-csharp>var x = 1; </code></pre>";

        DescriptionHtmlComparer.AreEquivalent(Current, Desired).ShouldBeFalse();
    }

    [Fact]
    public void Normalize_IsDeterministicAndDoesNotMutateDesiredQuotedAttributes()
    {
        const string Html = "<div class=\"tfs-description-content\"><p>Text </p></div>";

        string first = DescriptionHtmlComparer.Normalize(Html);
        string second = DescriptionHtmlComparer.Normalize(Html);

        second.ShouldBe(first);
        first.ShouldContain("class=\"tfs-description-content\"");
        first.ShouldEndWith("Text</p></div>");
    }
}
