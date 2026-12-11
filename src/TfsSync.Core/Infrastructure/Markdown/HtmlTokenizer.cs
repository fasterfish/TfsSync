namespace TfsSync.Core.Infrastructure.Markdown;

/// <summary>
/// A single tokenized HTML tag.
/// </summary>
internal readonly record struct HtmlTag(
    string Name,
    IReadOnlyDictionary<string, string> Attributes,
    bool IsEnd,
    bool SelfClosing,
    bool IsMarkup)
{
    public static HtmlTag Markup { get; } =
        new(string.Empty, HtmlTagSets.EmptyAttributes, IsEnd: false, SelfClosing: false, IsMarkup: true);
}

/// <summary>
/// Tolerant, allocation-light tokenizer for HTML tags.
/// </summary>
internal static class HtmlTokenizer
{
    internal static bool TryReadTag(string html, int start, out HtmlTag tag, out int end)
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
            ? HtmlTagSets.EmptyAttributes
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
}
