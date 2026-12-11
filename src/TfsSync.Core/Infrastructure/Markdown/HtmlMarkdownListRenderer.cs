using System.Globalization;
using System.Text;

namespace TfsSync.Core.Infrastructure.Markdown;

/// <summary>
/// Renders ordered/unordered lists and blockquotes.
/// </summary>
internal static class HtmlMarkdownListRenderer
{
    internal static string RenderList(HtmlElement list, int depth)
    {
        bool ordered = HtmlTagSets.IsTag(list.TagName, "ol");
        string indent = new(' ', depth * 2);
        List<string> lines = [];
        int number = 1;

        foreach (HtmlNode child in list.Children)
        {
            if (child is not HtmlElement item || !HtmlTagSets.IsTag(item.TagName, "li"))
            {
                continue;
            }

            string marker = ordered
                ? number.ToString(CultureInfo.InvariantCulture) + ". "
                : "- ";
            number++;
            string continuation = new(' ', indent.Length + marker.Length);
            List<ListItemLine> itemLines = RenderListItemLines(item, depth);
            if (itemLines.Count == 0)
            {
                lines.Add(indent + marker.TrimEnd());
                continue;
            }

            lines.Add(indent + marker + itemLines[0].Text);
            for (int i = 1; i < itemLines.Count; i++)
            {
                ListItemLine line = itemLines[i];
                if (line.Text.Length == 0)
                {
                    lines.Add(string.Empty);
                }
                else
                {
                    lines.Add(line.PreIndented ? line.Text : continuation + line.Text);
                }
            }
        }

        return string.Join('\n', lines);
    }

    internal static string RenderBlockquote(HtmlElement element, int depth)
    {
        string inner = HtmlToMarkdownRenderer.RenderBlocks(element.Children, depth);
        if (inner.Length == 0)
        {
            return string.Empty;
        }

        StringBuilder builder = new();
        string[] lines = inner.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            if (i > 0)
            {
                builder.Append('\n');
            }

            if (lines[i].Length == 0)
            {
                builder.Append('>');
            }
            else
            {
                builder.Append("> ").Append(lines[i]);
            }
        }

        return builder.ToString();
    }

    private static List<ListItemLine> RenderListItemLines(HtmlElement item, int depth)
    {
        List<ListItemLine> lines = [];
        StringBuilder inline = new();

        foreach (HtmlNode child in item.Children)
        {
            if (child is HtmlElement element && HtmlTagSets.IsBlockElement(element))
            {
                FlushItemInline(inline, lines);
                if (HtmlTagSets.IsTag(element.TagName, "ul") || HtmlTagSets.IsTag(element.TagName, "ol"))
                {
                    AddItemBlock(lines, RenderList(element, depth + 1), preIndented: true);
                }
                else
                {
                    AddItemBlock(lines, HtmlToMarkdownRenderer.RenderBlock(element, depth + 1), preIndented: false);
                }
            }
            else
            {
                HtmlToMarkdownRenderer.AppendInline(child, inline);
            }
        }

        FlushItemInline(inline, lines);
        return lines;
    }

    private static void FlushItemInline(StringBuilder inline, List<ListItemLine> lines)
    {
        string value = inline.ToString().Trim();
        inline.Clear();
        AddItemBlock(lines, value, preIndented: false);
    }

    private static void AddItemBlock(List<ListItemLine> target, string block, bool preIndented)
    {
        if (block.Length == 0)
        {
            return;
        }

        foreach (string line in block.Split('\n'))
        {
            target.Add(new ListItemLine(line.TrimEnd(), preIndented));
        }
    }

    private readonly record struct ListItemLine(string Text, bool PreIndented);
}
