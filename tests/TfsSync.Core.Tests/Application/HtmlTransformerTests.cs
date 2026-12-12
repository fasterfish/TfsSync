using TfsSync.Core.Application.Html;
using TfsSync.Core.Domain;

namespace TfsSync.Core.Tests.Application;

public sealed class HtmlTransformerTests
{
    private readonly HtmlTransformer _transformer = new();

    [Fact]
    public void Transform_NullHtml_ThrowsArgumentNullException() => Should.Throw<ArgumentNullException>(() => _transformer.Transform(null!, HtmlStyleProfile.Plain));

    [Theory]
    [InlineData(HtmlStyleProfile.Plain)]
    [InlineData(HtmlStyleProfile.Default)]
    [InlineData(HtmlStyleProfile.InlineStyled)]
    public void Transform_EmptyHtml_ReturnsEmptyForEveryProfile(HtmlStyleProfile profile) => _transformer.Transform(string.Empty, profile).ShouldBeEmpty();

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

    [Fact]
    public void Transform_EventHandlerTextOutsideTags_IsPreserved()
    {
        const string Html = "<p>onError=retry and onclick=noop()</p><pre><code>onError=retry</code></pre>";

        string result = _transformer.Transform(Html, HtmlStyleProfile.Plain);

        result.ShouldBe(Html);
    }

    [Theory]
    [InlineData("<a href=\"javascript:alert(1)\">x</a>", "<a>x</a>")]
    [InlineData("<a href='JaVaScRiPt:alert(1)'>x</a>", "<a>x</a>")]
    [InlineData("<img src=\"javascript:alert(1)\">", "<img>")]
    [InlineData("<img src=javascript:alert(1)>", "<img>")]
    public void Transform_JavaScriptUrls_AreRemoved(string html, string expected)
    {
        string result = _transformer.Transform(html, HtmlStyleProfile.Plain);

        result.ShouldBe(expected);
    }

    [Theory]
    [InlineData("<p>a</p><iframe src=\"x\"></iframe><p>b</p>", "<p>a</p><p>b</p>")]
    [InlineData("<p>a</p><object data=\"x\"><param name=\"p\" value=\"v\"></object><p>b</p>", "<p>a</p><p>b</p>")]
    [InlineData("<p>a<embed src=\"x\">b</p>", "<p>ab</p>")]
    [InlineData("<p>a<embed src=\"x\" />b</p>", "<p>ab</p>")]
    [InlineData("<iframe src=\"x\">", "")]
    public void Transform_EmbeddedElements_AreRemoved(string html, string expected)
    {
        string result = _transformer.Transform(html, HtmlStyleProfile.Plain);

        result.ShouldBe(expected);
        result.ShouldNotContain("<iframe", Case.Insensitive);
        result.ShouldNotContain("<object", Case.Insensitive);
        result.ShouldNotContain("<embed", Case.Insensitive);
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
    public void Transform_ExistingTextAlign_IsNotOverriddenOrDuplicated()
    {
        const string Html = "<th style=\"text-align:center\">H</th>";

        string result = _transformer.Transform(Html, HtmlStyleProfile.InlineStyled);

        result.ShouldContain("style=\"text-align:center;border:1px solid #d0d7de;");
        result.ShouldNotContain("text-align:left");
    }

    [Fact]
    public void Transform_CodeInsidePre_DoesNotReceiveInlineCodeStyle()
    {
        const string Html = "<pre><code class=\"language-csharp\">var x = 1;</code></pre>";

        string result = _transformer.Transform(Html, HtmlStyleProfile.InlineStyled);

        result.ShouldContain("<pre style=\"background-color:#f6f8fa;");
        result.ShouldContain("<code class=\"language-csharp\">var x = 1;</code>");
        result.ShouldNotContain("font-family:Consolas");
    }

    [Fact]
    public void Transform_InlineCodeOutsidePre_ReceivesPaddingAndBackground()
    {
        const string Html = "<p><code>x</code></p>";

        string result = _transformer.Transform(Html, HtmlStyleProfile.InlineStyled);

        result.ShouldContain(
            "<code style=\"font-family:Consolas,'Courier New',monospace;font-size:90%;"
            + "background-color:#f6f8fa;padding:1px 4px;\">");
    }

    [Fact]
    public void Transform_RepeatedRuns_AreDeterministic()
    {
        const string Html = "<blockquote><p>quote</p></blockquote>";

        string first = _transformer.Transform(Html, HtmlStyleProfile.InlineStyled);
        string second = _transformer.Transform(Html, HtmlStyleProfile.InlineStyled);

        second.ShouldBe(first);
    }

    [Fact]
    public void Transform_NestedScriptBypass_IsFullyStripped()
    {
        string result = _transformer.Transform(
            "<scr<script></script>ipt>alert(1)</script>",
            HtmlStyleProfile.Plain);

        result.ShouldBeEmpty();
    }

    [Fact]
    public void Transform_NestedStyleBypass_IsFullyStripped()
    {
        string result = _transformer.Transform(
            "<sty<style></style>le>body{color:red}</style>",
            HtmlStyleProfile.Plain);

        result.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("<img alt=\">\" onerror=\"alert(1)\">", "<img alt=\">\">")]
    [InlineData("<img/onerror=alert(1) src=x>", "<img src=x>")]
    [InlineData("<a/href=\"javascript:alert(1)\">x</a>", "<a>x</a>")]
    [InlineData("<a href=\"&#106;avascript:alert(1)\">x</a>", "<a>x</a>")]
    [InlineData("<a href=\"vbscript:msgbox(1)\">x</a>", "<a>x</a>")]
    [InlineData("<a href=\"  java&#x09;script:alert(1)\">x</a>", "<a>x</a>")]
    [InlineData("<img src=\"data:text/html;base64,AAAA\">", "<img>")]
    [InlineData("<form action=\"javascript:alert(1)\">x</form>", "<form>x</form>")]
    [InlineData("<button formaction=\"javascript:alert(1)\">x</button>", "<button>x</button>")]
    public void Transform_QuotedAndEntityEncodedUnsafeAttributes_AreSanitized(string html, string expected)
    {
        string result = _transformer.Transform(html, HtmlStyleProfile.Plain);

        result.ShouldNotContain("onerror", Case.Insensitive);
        result.ShouldNotContain("javascript:", Case.Insensitive);
        result.ShouldNotContain("vbscript:", Case.Insensitive);
        result.ShouldNotContain("data:text/html", Case.Insensitive);
        result.ShouldBe(expected);
    }

    [Fact]
    public void Transform_DangerousSchemesOutsideTags_AndInsideCode_ArePreserved()
    {
        const string Html =
            "<p>javascript:alert(1) and vbscript:msgbox(1) stay prose</p>"
            + "<pre><code>&#106;avascript:alert(1)</code></pre>";

        string result = _transformer.Transform(Html, HtmlStyleProfile.Plain);

        result.ShouldBe(Html);
    }
}
