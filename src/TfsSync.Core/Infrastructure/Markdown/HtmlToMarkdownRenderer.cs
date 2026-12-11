using System.Net;
using System.Text;

namespace TfsSync.Core.Infrastructure.Markdown;

/// <summary>
/// Renders parsed HTML nodes as CommonMark/GFM Markdown.
/// </summary>
internal static class HtmlToMarkdownRenderer
{
    internal static string Render(List<HtmlNode> nodes) => RenderBlocks(nodes, 0);

    internal static string RenderBlocks(List<HtmlNode> nodes, int depth)
    {
        List<string> blocks = [];
        StringBuilder inline = new();

        foreach (HtmlNode node in nodes)
        {
            if (node is HtmlElement element && HtmlTagSets.IsBlockElement(element))
            {
                FlushInline(inline, blocks);
                string block = RenderBlock(element, depth);
                if (block.Length > 0)
                {
                    blocks.Add(block);
                }
            }
            else
            {
                AppendInline(node, inline);
            }
        }

        FlushInline(inline, blocks);
        return string.Join("\n\n", blocks);
    }

    internal static string RenderBlock(HtmlElement element, int depth)
    {
        string tag = element.TagName;
        if (HtmlTagSets.TryGetHeadingLevel(tag, out int level))
        {
            string heading = RenderInlineNodes(element.Children).Trim();
            return heading.Length == 0
                ? string.Empty
                : new string('#', level) + " " + heading;
        }

        if (HtmlTagSets.IsTag(tag, "p")
            || HtmlTagSets.IsTag(tag, "div")
            || HtmlTagSets.IsTag(tag, "section")
            || HtmlTagSets.IsTag(tag, "article"))
        {
            return RenderBlocks(element.Children, depth);
        }

        if (HtmlTagSets.IsTag(tag, "ul") || HtmlTagSets.IsTag(tag, "ol"))
        {
            return HtmlMarkdownListRenderer.RenderList(element, depth);
        }

        if (HtmlTagSets.IsTag(tag, "blockquote"))
        {
            return HtmlMarkdownListRenderer.RenderBlockquote(element, depth);
        }

        if (HtmlTagSets.IsTag(tag, "pre"))
        {
            return HtmlMarkdownCodeRenderer.RenderPre(element);
        }

        if (HtmlTagSets.IsTag(tag, "table"))
        {
            return HtmlMarkdownTableRenderer.RenderTable(element);
        }

        if (HtmlTagSets.IsTag(tag, "hr"))
        {
            return "---";
        }

        return RenderBlocks(element.Children, depth);
    }

    internal static void AppendInline(HtmlNode node, StringBuilder builder)
    {
        if (node is HtmlText text)
        {
            builder.Append(HtmlMarkdownText.NormalizeInlineText(text.Value));
        }
        else if (node is HtmlElement element)
        {
            builder.Append(RenderInlineElement(element));
        }
    }

    internal static string RenderInlineNodes(List<HtmlNode> nodes)
    {
        StringBuilder builder = new();
        foreach (HtmlNode node in nodes)
        {
            AppendInline(node, builder);
        }

        return builder.ToString();
    }

    private static void FlushInline(StringBuilder inline, List<string> blocks)
    {
        string value = inline.ToString().Trim();
        inline.Clear();
        if (value.Length > 0)
        {
            blocks.Add(value);
        }
    }

    private static string RenderInlineElement(HtmlElement element)
    {
        string tag = element.TagName;
        if (HtmlTagSets.IsTag(tag, "br"))
        {
            return "\n";
        }

        if (HtmlTagSets.IsTag(tag, "strong") || HtmlTagSets.IsTag(tag, "b"))
        {
            return WrapInline("**", RenderInlineNodes(element.Children));
        }

        if (HtmlTagSets.IsTag(tag, "em") || HtmlTagSets.IsTag(tag, "i"))
        {
            return WrapInline("*", RenderInlineNodes(element.Children));
        }

        if (HtmlTagSets.IsTag(tag, "s") || HtmlTagSets.IsTag(tag, "del") || HtmlTagSets.IsTag(tag, "strike"))
        {
            return WrapInline("~~", RenderInlineNodes(element.Children));
        }

        if (HtmlTagSets.IsTag(tag, "code"))
        {
            return RenderInlineCode(element.Children);
        }

        if (HtmlTagSets.IsTag(tag, "a"))
        {
            return RenderLink(element);
        }

        if (HtmlTagSets.IsTag(tag, "img"))
        {
            return RenderImage(element);
        }

        return HtmlTagSets.IsBlockElement(element)
            ? RenderBlocks(element.Children, 0)
            : RenderInlineNodes(element.Children);
    }

    private static string WrapInline(string marker, string content)
    {
        string trimmed = content.Trim();
        return trimmed.Length == 0 ? string.Empty : marker + trimmed + marker;
    }

    private static string RenderInlineCode(List<HtmlNode> nodes)
    {
        string content = HtmlMarkdownText.ExtractText(nodes, preserveNonBreakingSpaces: true).Trim();
        content = content.Replace('\n', ' ');
        if (content.Length == 0)
        {
            return string.Empty;
        }

        if (!content.Contains('`'))
        {
            return "`" + content + "`";
        }

        bool pad = content[0] == '`' || content[^1] == '`';
        return pad
            ? "`` " + content + " ``"
            : "``" + content + "``";
    }

    private static string RenderLink(HtmlElement element)
    {
        string text = RenderInlineNodes(element.Children).Trim();
        string? href = GetAttribute(element, "href");
        if (string.IsNullOrWhiteSpace(href))
        {
            return text;
        }

        string url = WebUtility.HtmlDecode(href).Trim();
        if (url.Length == 0 || IsUnsafeUrl(url))
        {
            return text;
        }

        if (text.Length == 0)
        {
            return url;
        }

        return string.Equals(text, url, StringComparison.Ordinal)
            ? url
            : "[" + text + "](" + url + ")";
    }

    private static string RenderImage(HtmlElement element)
    {
        string alt = GetAttribute(element, "alt") is { } altValue
            ? WebUtility.HtmlDecode(altValue).Trim()
            : string.Empty;
        string? source = GetAttribute(element, "src");
        if (string.IsNullOrWhiteSpace(source))
        {
            return alt;
        }

        string url = WebUtility.HtmlDecode(source).Trim();
        return url.Length == 0 || IsUnsafeUrl(url)
            ? alt
            : "![" + alt + "](" + url + ")";
    }

    private static string? GetAttribute(HtmlElement element, string name) =>
        element.Attributes.TryGetValue(name, out string? value) ? value : null;

    private static bool IsUnsafeUrl(string url)
    {
        string trimmed = url.TrimStart();
        return trimmed.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("vbscript:", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("data:", StringComparison.OrdinalIgnoreCase);
    }
}
