using TfsSync.Core.Application.Html;
using TfsSync.Core.Domain;

namespace TfsSync.Core.Tests.Application;

public sealed class HtmlTransformerTests
{
    private readonly HtmlTransformer _transformer = new();

    [Fact]
    public void Transform_NullHtml_ThrowsArgumentNullException()
    {
        Should.Throw<ArgumentNullException>(() => _transformer.Transform(null!, HtmlStyleProfile.Plain));
    }

    [Theory]
    [InlineData(HtmlStyleProfile.Plain)]
    [InlineData(HtmlStyleProfile.Default)]
    [InlineData(HtmlStyleProfile.InlineStyled)]
    public void Transform_EmptyHtml_ReturnsEmptyForEveryProfile(HtmlStyleProfile profile)
    {
        _transformer.Transform(string.Empty, profile).ShouldBeEmpty();
    }

    [Fact]
    public void Transform_Plain_ReturnsBodyWithoutWrapper()
    {
        string result = _transformer.Transform("<p>Hello</p>", HtmlStyleProfile.Plain);

        result.ShouldBe("<p>Hello</p>");
    }

    [Fact]
    public void Transform_Default_WrapsContentInDescriptionDiv()
    {
        string result = _transformer.Transform("<p>Hello</p>", HtmlStyleProfile.Default);

        result.ShouldBe("<div class=\"tfs-description-content\">\n<p>Hello</p></div>");
    }

    [Fact]
    public void Transform_InlineStyled_WrapsAndAddsStyles()
    {
        const string Html = "<table><tr><th>H</th><td>C</td></tr></table>";

        string result = _transformer.Transform(Html, HtmlStyleProfile.InlineStyled);

        result.ShouldStartWith("<div class=\"tfs-description-content\">");
        result.ShouldContain("<table style=\"border-collapse:collapse;");
        result.ShouldContain("<th style=\"border:1px solid #d0d7de;");
        result.ShouldContain("<td style=\"border:1px solid #d0d7de;");
    }

    [Theory]
    [InlineData("<script>alert('x')</script>")]
    [InlineData("<SCRIPT type=\"text/javascript\">alert('x')</SCRIPT>")]
    [InlineData("<script src=\"a.js\" />")]
    [InlineData("<script>alert('x')")]
    [InlineData("<style>body { color: red; }</style>")]
    [InlineData("<STYLE type=\"text/css\">body{}</STYLE>")]
    [InlineData("<style type=\"text/css\" />")]
    [InlineData("<style>body { color: red; }")]
    public void Transform_UnsafeElements_AreStripped(string html)
    {
        string result = _transformer.Transform(html, HtmlStyleProfile.Plain);

        result.ShouldNotContain("<script", Case.Insensitive);
        result.ShouldNotContain("</script", Case.Insensitive);
        result.ShouldNotContain("<style", Case.Insensitive);
        result.ShouldNotContain("</style", Case.Insensitive);
        result.ShouldNotContain("alert(");
        result.ShouldNotContain("color: red");
    }

    [Fact]
    public void Transform_SurroundingContent_IsPreservedWhileScriptIsStripped()
    {
        const string Html = "<p>before</p><script>alert('x')</script><p>after</p>";

        string result = _transformer.Transform(Html, HtmlStyleProfile.Plain);

        result.ShouldBe("<p>before</p><p>after</p>");
    }

    [Theory]
    [InlineData(" onclick=\"evil()\"")]
    [InlineData(" onclick='evil()'")]
    [InlineData(" ONMOUSEOVER=evil()")]
    public void Transform_EventHandlerAttributes_AreStripped(string attribute)
    {
        string result = _transformer.Transform($"<a href=\"x\"{attribute}>x</a>", HtmlStyleProfile.Plain);

        result.ShouldBe("<a href=\"x\">x</a>");
    }

    [Fact]
    public void Transform_ExistingStyleAttribute_IsMergedWithInlineStyle()
    {
        const string Html = "<td style=\"color:red\">a</td>";

        string result = _transformer.Transform(Html, HtmlStyleProfile.InlineStyled);

        result.ShouldContain("style=\"color:red;border:1px solid #d0d7de;");
    }

    [Fact]
    public void Transform_RepeatedRuns_AreDeterministic()
    {
        const string Html = "<blockquote><p>quote</p></blockquote>";

        string first = _transformer.Transform(Html, HtmlStyleProfile.InlineStyled);
        string second = _transformer.Transform(Html, HtmlStyleProfile.InlineStyled);

        second.ShouldBe(first);
    }
}
