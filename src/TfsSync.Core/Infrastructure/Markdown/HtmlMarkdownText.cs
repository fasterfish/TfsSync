using System.Net;
using System.Text;

namespace TfsSync.Core.Infrastructure.Markdown;

/// <summary>
/// Text extraction, entity decoding, and whitespace normalization helpers.
/// </summary>
internal static class HtmlMarkdownText
{
    internal static string ExtractText(List<HtmlNode> nodes, bool preserveNonBreakingSpaces)
    {
        StringBuilder builder = new();
        AppendTextContent(builder, nodes, preserveNonBreakingSpaces);
        return builder.ToString();
    }

    internal static string NormalizeInlineText(string value)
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

    internal static string CollapseWhitespace(string value)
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
                if (HtmlTagSets.IsTag(element.TagName, "br"))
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

    private static string DecodeText(string value, bool preserveNonBreakingSpaces)
    {
        string decoded = WebUtility.HtmlDecode(value)
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n');
        return preserveNonBreakingSpaces ? decoded : decoded.Replace('\u00A0', ' ');
    }
}
