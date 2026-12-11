using System.Text;

namespace TfsSync.Core.Infrastructure.Markdown;

/// <summary>
/// Renders fenced code blocks with language detection.
/// </summary>
internal static class HtmlMarkdownCodeRenderer
{
    internal static string RenderPre(HtmlElement element)
    {
        HtmlElement? code = FindFirstElement(element.Children, "code");
        string content = HtmlMarkdownText.ExtractText(element.Children, preserveNonBreakingSpaces: true);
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
            if (node is HtmlElement element && HtmlTagSets.IsTag(element.TagName, tag))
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
}
