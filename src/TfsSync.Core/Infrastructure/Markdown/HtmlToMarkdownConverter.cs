using System.Globalization;
using System.Net;
using System.Text;
using TfsSync.Core.Application.Html;

namespace TfsSync.Core.Infrastructure.Markdown;

/// <summary>
/// Deterministic, dependency-free conversion of TFS HTML descriptions into CommonMark/GFM Markdown.
/// </summary>
public sealed class HtmlToMarkdownConverter : IHtmlToMarkdownConverter
{
    private static readonly IReadOnlyDictionary<string, string> EmptyAttributes =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    private static readonly FrozenSet<string> VoidTags = CreateTagSet(
        "area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "param", "source", "track", "wbr");

    private static readonly FrozenSet<string> SkippedTags = CreateTagSet(
        "script", "style", "iframe", "object", "embed");

    private static readonly FrozenSet<string> BlockTags = CreateTagSet(
        "p", "div", "section", "article", "header", "footer", "main", "nav", "aside", "figure", "figcaption",
        "dl", "dt", "dd", "form", "fieldset", "h1", "h2", "h3", "h4", "h5", "h6", "ul", "ol", "li",
        "table", "thead", "tbody", "tfoot", "tr", "th", "td", "blockquote", "pre", "hr");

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
        HtmlElement root = Parse(normalized);
        string rendered = RenderBlocks(root.Children, 0);
        return PostProcess(rendered);
    }

    private static FrozenSet<string> CreateTagSet(params string[] tags) =>
        tags.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    private static bool IsTag(string tag, string name) =>
        string.Equals(tag, name, StringComparison.OrdinalIgnoreCase);

    private static bool IsBlockElement(HtmlElement element) => BlockTags.Contains(element.TagName);

    private static bool TryGetHeadingLevel(string tag, out int level)
    {
        level = 0;
        if (tag.Length != 2 || tag[0] is not ('h' or 'H') || tag[1] is < '1' or > '6')
        {
            return false;
        }

        level = tag[1] - '0';
        return true;
    }

    // ---------------------------------------------------------------------------------------------
    // HTML parser (tolerant, allocation-light tokenizer + open-element stack)
    // ---------------------------------------------------------------------------------------------

    private static HtmlElement Parse(string html)
    {
        HtmlElement root = new("#root");
        List<HtmlElement> stack = [root];
        int index = 0;
        int textStart = 0;
        string? skipTag = null;
        int skipDepth = 0;

        while (index < html.Length)
        {
            if (html[index] != '<')
            {
                index++;
                continue;
            }

            if (!TryReadTag(html, index, out HtmlTag tag, out int tagEnd))
            {
                index++;
                continue;
            }

            AppendText(stack, html, textStart, index, skipTag is not null);

            if (tag.IsMarkup)
            {
                index = tagEnd;
                textStart = index;
                continue;
            }

            if (skipTag is not null)
            {
                if (IsTag(tag.Name, skipTag))
                {
                    if (tag.IsEnd)
                    {
                        skipDepth--;
                        if (skipDepth == 0)
                        {
                            skipTag = null;
                        }
                    }
                    else if (!tag.SelfClosing)
                    {
                        skipDepth++;
                    }
                }

                index = tagEnd;
                textStart = index;
                continue;
            }

            if (tag.IsEnd)
            {
                CloseElement(stack, tag.Name);
            }
            else if (SkippedTags.Contains(tag.Name))
            {
                if (!tag.SelfClosing && !VoidTags.Contains(tag.Name))
                {
                    skipTag = tag.Name;
                    skipDepth = 1;
                }
            }
            else
            {
                if (IsTag(tag.Name, "li"))
                {
                    CloseImpliedListItem(stack);
                }

                HtmlElement element = new(tag.Name, tag.Attributes);
                stack[^1].Children.Add(element);
                if (!tag.SelfClosing && !VoidTags.Contains(tag.Name))
                {
                    stack.Add(element);
                }
            }

            index = tagEnd;
            textStart = index;
        }

        AppendText(stack, html, textStart, html.Length, skipTag is not null);
        return root;
    }

    private static void AppendText(List<HtmlElement> stack, string html, int start, int end, bool skipping)
    {
        if (skipping || end <= start)
        {
            return;
        }

        stack[^1].Children.Add(new HtmlText(html[start..end]));
    }

    private static void CloseElement(List<HtmlElement> stack, string name)
    {
        for (int i = stack.Count - 1; i > 0; i--)
        {
            if (IsTag(stack[i].TagName, name))
            {
                stack.RemoveRange(i, stack.Count - i);
                return;
            }
        }
    }

    private static void CloseImpliedListItem(List<HtmlElement> stack)
    {
        for (int i = stack.Count - 1; i > 0; i--)
        {
            string tag = stack[i].TagName;
            if (IsTag(tag, "ul") || IsTag(tag, "ol"))
            {
                return;
            }

            if (IsTag(tag, "li"))
            {
                stack.RemoveRange(i, stack.Count - i);
                return;
            }
        }
    }

    private static bool TryReadTag(string html, int start, out HtmlTag tag, out int end)
    {
        tag = default;
        end = start;
        int length = html.Length;
        int cursor = start + 1;
        if (cursor >= length)
        {
            return false;
        }

        char first = html[cursor];
        if (first == '!')
        {
            if (cursor + 2 < length && html[cursor + 1] == '-' && html[cursor + 2] == '-')
            {
                int commentEnd = html.IndexOf("-->", cursor + 3, StringComparison.Ordinal);
                end = commentEnd < 0 ? length : commentEnd + 3;
                tag = HtmlTag.Markup;
                return true;
            }

            int declarationEnd = html.IndexOf('>', cursor);
            if (declarationEnd < 0)
            {
                return false;
            }

            end = declarationEnd + 1;
            tag = HtmlTag.Markup;
            return true;
        }

        if (first == '?')
        {
            int instructionEnd = html.IndexOf('>', cursor);
            if (instructionEnd < 0)
            {
                return false;
            }

            end = instructionEnd + 1;
            tag = HtmlTag.Markup;
            return true;
        }

        bool isEnd = first == '/';
        int nameStart = isEnd ? cursor + 1 : cursor;
        if (nameStart >= length || !char.IsAsciiLetter(html[nameStart]))
        {
            return false;
        }

        int nameEnd = nameStart;
        while (nameEnd < length && IsNameChar(html[nameEnd]))
        {
            nameEnd++;
        }

        string name = html[nameStart..nameEnd];
        int tagEnd = FindTagEnd(html, nameEnd);
        if (tagEnd < 0)
        {
            return false;
        }

        string body = html[nameEnd..tagEnd];
        int bodyEnd = body.Length;
        while (bodyEnd > 0 && char.IsWhiteSpace(body[bodyEnd - 1]))
        {
            bodyEnd--;
        }

        bool selfClosing = bodyEnd > 0 && body[bodyEnd - 1] == '/';
        if (selfClosing)
        {
            bodyEnd--;
        }

        IReadOnlyDictionary<string, string> attributes = isEnd
            ? EmptyAttributes
            : ParseAttributes(body[..bodyEnd]);
        tag = new HtmlTag(name, attributes, isEnd, selfClosing, false);
        end = tagEnd + 1;
        return true;
    }

    private static int FindTagEnd(string html, int start)
    {
        char quote = '\0';
        for (int i = start; i < html.Length; i++)
        {
            char character = html[i];
            if (quote != '\0')
            {
                if (character == quote)
                {
                    quote = '\0';
                }

                continue;
            }

            if (character is '"' or '\'')
            {
                quote = character;
                continue;
            }

            if (character == '>')
            {
                return i;
            }
        }

        return -1;
    }

    private static bool IsNameChar(char character) =>
        char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or ':' or '.';

    private static Dictionary<string, string> ParseAttributes(string text)
    {
        Dictionary<string, string> attributes = new(StringComparer.OrdinalIgnoreCase);
        int index = 0;
        while (index < text.Length)
        {
            while (index < text.Length && char.IsWhiteSpace(text[index]))
            {
                index++;
            }

            if (index >= text.Length)
            {
                break;
            }

            int nameStart = index;
            while (index < text.Length && !char.IsWhiteSpace(text[index]) && text[index] != '=')
            {
                index++;
            }

            string name = text[nameStart..index];
            if (name.Length == 0)
            {
                index++;
                continue;
            }

            while (index < text.Length && char.IsWhiteSpace(text[index]))
            {
                index++;
            }

            string value = string.Empty;
            if (index < text.Length && text[index] == '=')
            {
                index++;
                while (index < text.Length && char.IsWhiteSpace(text[index]))
                {
                    index++;
                }

                value = ReadAttributeValue(text, ref index);
            }

            attributes.TryAdd(name, value);
        }

        return attributes;
    }

    private static string ReadAttributeValue(string text, ref int index)
    {
        if (index < text.Length && text[index] is '"' or '\'')
        {
            char quote = text[index];
            index++;
            int start = index;
            while (index < text.Length && text[index] != quote)
            {
                index++;
            }

            string quoted = text[start..index];
            if (index < text.Length)
            {
                index++;
            }

            return quoted;
        }

        int valueStart = index;
        while (index < text.Length && !char.IsWhiteSpace(text[index]))
        {
            index++;
        }

        return text[valueStart..index];
    }

    // ---------------------------------------------------------------------------------------------
    // Block renderer
    // ---------------------------------------------------------------------------------------------

    private static string RenderBlocks(List<HtmlNode> nodes, int depth)
    {
        List<string> blocks = [];
        StringBuilder inline = new();

        foreach (HtmlNode node in nodes)
        {
            if (node is HtmlElement element && IsBlockElement(element))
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

    private static void FlushInline(StringBuilder inline, List<string> blocks)
    {
        string value = inline.ToString().Trim();
        inline.Clear();
        if (value.Length > 0)
        {
            blocks.Add(value);
        }
    }

    private static void AppendInline(HtmlNode node, StringBuilder builder)
    {
        if (node is HtmlText text)
        {
            builder.Append(NormalizeInlineText(text.Value));
        }
        else if (node is HtmlElement element)
        {
            builder.Append(RenderInlineElement(element));
        }
    }

    private static string RenderBlock(HtmlElement element, int depth)
    {
        string tag = element.TagName;
        if (TryGetHeadingLevel(tag, out int level))
        {
            string heading = RenderInlineNodes(element.Children).Trim();
            return heading.Length == 0
                ? string.Empty
                : new string('#', level) + " " + heading;
        }

        if (IsTag(tag, "p") || IsTag(tag, "div") || IsTag(tag, "section") || IsTag(tag, "article"))
        {
            return RenderBlocks(element.Children, depth);
        }

        if (IsTag(tag, "ul") || IsTag(tag, "ol"))
        {
            return RenderList(element, depth);
        }

        if (IsTag(tag, "blockquote"))
        {
            return RenderBlockquote(element, depth);
        }

        if (IsTag(tag, "pre"))
        {
            return RenderPre(element);
        }

        if (IsTag(tag, "table"))
        {
            return RenderTable(element);
        }

        if (IsTag(tag, "hr"))
        {
            return "---";
        }

        return RenderBlocks(element.Children, depth);
    }

    // ---------------------------------------------------------------------------------------------
    // Inline renderer
    // ---------------------------------------------------------------------------------------------

    private static string RenderInlineNodes(List<HtmlNode> nodes)
    {
        StringBuilder builder = new();
        foreach (HtmlNode node in nodes)
        {
            AppendInline(node, builder);
        }

        return builder.ToString();
    }

    private static string RenderInlineElement(HtmlElement element)
    {
        string tag = element.TagName;
        if (IsTag(tag, "br"))
        {
            return "\n";
        }

        if (IsTag(tag, "strong") || IsTag(tag, "b"))
        {
            return WrapInline("**", RenderInlineNodes(element.Children));
        }

        if (IsTag(tag, "em") || IsTag(tag, "i"))
        {
            return WrapInline("*", RenderInlineNodes(element.Children));
        }

        if (IsTag(tag, "s") || IsTag(tag, "del") || IsTag(tag, "strike"))
        {
            return WrapInline("~~", RenderInlineNodes(element.Children));
        }

        if (IsTag(tag, "code"))
        {
            return RenderInlineCode(element.Children);
        }

        if (IsTag(tag, "a"))
        {
            return RenderLink(element);
        }

        if (IsTag(tag, "img"))
        {
            return RenderImage(element);
        }

        return IsBlockElement(element)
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
        string content = ExtractText(nodes, preserveNonBreakingSpaces: true).Trim();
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

    // ---------------------------------------------------------------------------------------------
    // Lists, blockquotes, code blocks and tables
    // ---------------------------------------------------------------------------------------------

    private static string RenderList(HtmlElement list, int depth)
    {
        bool ordered = IsTag(list.TagName, "ol");
        string indent = new(' ', depth * 2);
        List<string> lines = [];
        int number = 1;

        foreach (HtmlNode child in list.Children)
        {
            if (child is not HtmlElement item || !IsTag(item.TagName, "li"))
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

    private static List<ListItemLine> RenderListItemLines(HtmlElement item, int depth)
    {
        List<ListItemLine> lines = [];
        StringBuilder inline = new();

        foreach (HtmlNode child in item.Children)
        {
            if (child is HtmlElement element && IsBlockElement(element))
            {
                FlushItemInline(inline, lines);
                if (IsTag(element.TagName, "ul") || IsTag(element.TagName, "ol"))
                {
                    AddItemBlock(lines, RenderList(element, depth + 1), preIndented: true);
                }
                else
                {
                    AddItemBlock(lines, RenderBlock(element, depth + 1), preIndented: false);
                }
            }
            else
            {
                AppendInline(child, inline);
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

    private static string RenderBlockquote(HtmlElement element, int depth)
    {
        string inner = RenderBlocks(element.Children, depth);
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

    private static string RenderPre(HtmlElement element)
    {
        HtmlElement? code = FindFirstElement(element.Children, "code");
        string content = ExtractText(element.Children, preserveNonBreakingSpaces: true);
        if (content.StartsWith('\n'))
        {
            content = content[1..];
        }

        string? language = code is null ? null : GetCodeLanguage(code);
        language ??= GetCodeLanguage(element);
        string fence = new('`', GetFenceLength(content));

        StringBuilder builder = new();
        builder.Append(fence);
        if (!string.IsNullOrEmpty(language))
        {
            builder.Append(language);
        }

        builder.Append('\n');
        if (content.Length > 0)
        {
            builder.Append(content);
            if (!content.EndsWith('\n'))
            {
                builder.Append('\n');
            }
        }

        builder.Append(fence);
        return builder.ToString();
    }

    private static HtmlElement? FindFirstElement(List<HtmlNode> nodes, string tag)
    {
        foreach (HtmlNode node in nodes)
        {
            if (node is HtmlElement element && IsTag(element.TagName, tag))
            {
                return element;
            }
        }

        foreach (HtmlNode node in nodes)
        {
            if (node is HtmlElement element && FindFirstElement(element.Children, tag) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    private static string? GetCodeLanguage(HtmlElement element)
    {
        if (!element.Attributes.TryGetValue("class", out string? classes))
        {
            return null;
        }

        foreach (string token in classes.Split([' ', '\t', '\n', '\r', '\f'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (token.StartsWith("language-", StringComparison.OrdinalIgnoreCase))
            {
                return SanitizeLanguage(token["language-".Length..]);
            }

            if (token.StartsWith("lang-", StringComparison.OrdinalIgnoreCase))
            {
                return SanitizeLanguage(token["lang-".Length..]);
            }
        }

        return null;
    }

    private static string? SanitizeLanguage(string value)
    {
        int end = 0;
        while (end < value.Length
            && (char.IsAsciiLetterOrDigit(value[end]) || value[end] is '+' or '-' or '_' or '#' or '.'))
        {
            end++;
        }

        return end == 0 ? null : value[..end];
    }

    private static int GetFenceLength(string content)
    {
        int longest = 0;
        int current = 0;
        foreach (char character in content)
        {
            if (character == '`')
            {
                current++;
                longest = Math.Max(longest, current);
            }
            else
            {
                current = 0;
            }
        }

        return Math.Max(3, longest + 1);
    }

    private static string RenderTable(HtmlElement table)
    {
        List<List<string>> rows = [];
        CollectTableRows(table, rows);
        if (rows.Count == 0)
        {
            return string.Empty;
        }

        int columns = 0;
        foreach (List<string> row in rows)
        {
            columns = Math.Max(columns, row.Count);
        }

        if (columns == 0)
        {
            return string.Empty;
        }

        StringBuilder builder = new();
        AppendTableRow(builder, rows[0], columns);
        builder.Append('\n').Append('|');
        for (int i = 0; i < columns; i++)
        {
            builder.Append(" --- |");
        }

        for (int i = 1; i < rows.Count; i++)
        {
            builder.Append('\n');
            AppendTableRow(builder, rows[i], columns);
        }

        return builder.ToString();
    }

    private static void CollectTableRows(HtmlElement container, List<List<string>> rows)
    {
        foreach (HtmlNode child in container.Children)
        {
            if (child is not HtmlElement element)
            {
                continue;
            }

            if (IsTag(element.TagName, "tr"))
            {
                rows.Add(ReadCells(element));
            }
            else if (!IsTag(element.TagName, "table"))
            {
                CollectTableRows(element, rows);
            }
        }
    }

    private static List<string> ReadCells(HtmlElement row)
    {
        List<string> cells = [];
        foreach (HtmlNode child in row.Children)
        {
            if (child is HtmlElement cell && (IsTag(cell.TagName, "th") || IsTag(cell.TagName, "td")))
            {
                string text = CollapseWhitespace(RenderInlineNodes(cell.Children));
                cells.Add(text.Replace("|", "\\|", StringComparison.Ordinal));
            }
        }

        return cells;
    }

    private static void AppendTableRow(StringBuilder builder, List<string> cells, int columns)
    {
        builder.Append('|');
        for (int i = 0; i < columns; i++)
        {
            builder.Append(' ');
            if (i < cells.Count)
            {
                builder.Append(cells[i]);
            }

            builder.Append(" |");
        }
    }

    // ---------------------------------------------------------------------------------------------
    // Text extraction and post-processing
    // ---------------------------------------------------------------------------------------------

    private static string ExtractText(List<HtmlNode> nodes, bool preserveNonBreakingSpaces)
    {
        StringBuilder builder = new();
        AppendTextContent(builder, nodes, preserveNonBreakingSpaces);
        return builder.ToString();
    }

    private static void AppendTextContent(StringBuilder builder, List<HtmlNode> nodes, bool preserveNonBreakingSpaces)
    {
        foreach (HtmlNode node in nodes)
        {
            if (node is HtmlText text)
            {
                builder.Append(DecodeText(text.Value, preserveNonBreakingSpaces));
            }
            else if (node is HtmlElement element)
            {
                if (IsTag(element.TagName, "br"))
                {
                    builder.Append('\n');
                }
                else
                {
                    AppendTextContent(builder, element.Children, preserveNonBreakingSpaces);
                }
            }
        }
    }

    private static string NormalizeInlineText(string value)
    {
        string decoded = DecodeText(value, preserveNonBreakingSpaces: false);
        StringBuilder builder = new(decoded.Length);
        bool pendingSpace = false;
        foreach (char character in decoded)
        {
            if (char.IsWhiteSpace(character))
            {
                pendingSpace = true;
                continue;
            }

            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }

            builder.Append(character);
        }

        if (pendingSpace)
        {
            builder.Append(' ');
        }

        return builder.ToString();
    }

    private static string CollapseWhitespace(string value)
    {
        StringBuilder builder = new(value.Length);
        bool pendingSpace = false;
        foreach (char character in value)
        {
            if (char.IsWhiteSpace(character))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }

            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }

            builder.Append(character);
        }

        return builder.ToString();
    }

    private static string DecodeText(string value, bool preserveNonBreakingSpaces)
    {
        string decoded = WebUtility.HtmlDecode(value)
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n');
        return preserveNonBreakingSpaces ? decoded : decoded.Replace('\u00A0', ' ');
    }

    private static string PostProcess(string markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return string.Empty;
        }

        List<string> lines = [];
        bool inFence = false;
        int fenceLength = 0;
        foreach (string raw in markdown.Split('\n'))
        {
            string trimmedStart = raw.TrimStart();
            if (inFence)
            {
                lines.Add(raw);
                if (TryReadFence(trimmedStart, out int closing)
                    && closing >= fenceLength
                    && trimmedStart[closing..].Trim().Length == 0)
                {
                    inFence = false;
                }

                continue;
            }

            if (TryReadFence(trimmedStart, out int opening))
            {
                inFence = true;
                fenceLength = opening;
                lines.Add(raw.TrimEnd());
                continue;
            }

            string line = raw.TrimEnd();
            if (line.Length == 0 && (lines.Count == 0 || lines[^1].Length == 0))
            {
                continue;
            }

            lines.Add(line);
        }

        while (lines.Count > 0 && lines[^1].Length == 0)
        {
            lines.RemoveAt(lines.Count - 1);
        }

        return string.Join('\n', lines);
    }

    private static bool TryReadFence(string line, out int length)
    {
        int count = 0;
        while (count < line.Length && line[count] == '`')
        {
            count++;
        }

        length = count;
        return count >= 3;
    }

    // ---------------------------------------------------------------------------------------------
    // HTML tree model
    // ---------------------------------------------------------------------------------------------

    private abstract class HtmlNode;

    private sealed class HtmlText(string value) : HtmlNode
    {
        public string Value { get; } = value;
    }

    private sealed class HtmlElement(string tagName, IReadOnlyDictionary<string, string>? attributes = null) : HtmlNode
    {
        public string TagName { get; } = tagName;

        public IReadOnlyDictionary<string, string> Attributes { get; } = attributes ?? EmptyAttributes;

        public List<HtmlNode> Children { get; } = [];
    }

    private readonly record struct HtmlTag(
        string Name,
        IReadOnlyDictionary<string, string> Attributes,
        bool IsEnd,
        bool SelfClosing,
        bool IsMarkup)
    {
        public static HtmlTag Markup { get; } = new(string.Empty, EmptyAttributes, IsEnd: false, SelfClosing: false, IsMarkup: true);
    }

    private readonly record struct ListItemLine(string Text, bool PreIndented);
}
