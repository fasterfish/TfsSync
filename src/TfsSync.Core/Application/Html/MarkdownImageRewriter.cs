using System.Net;
using System.Text.RegularExpressions;

namespace TfsSync.Core.Application.Html;

/// <summary>
/// Finds local image sources in Markdown and HTML and rewrites HTML image URLs.
/// </summary>
public static partial class MarkdownImageRewriter
{
    /// <summary>
    /// Determines whether <paramref name="source"/> points outside the manifest, for example an HTTP URL.
    /// </summary>
    /// <param name="source">The image source or URL.</param>
    /// <returns><see langword="true"/> for absolute remote, inline, or fragment sources.</returns>
    public static bool IsExternalSource(string source)
    {
        ArgumentNullException.ThrowIfNull(source);

        string value = source.Trim();
        return value.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("//", StringComparison.Ordinal)
            || value.StartsWith("data:", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("cid:", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith('#');
    }

    /// <summary>
    /// Extracts distinct local image targets from Markdown image syntax and HTML <c>img</c> tags.
    /// </summary>
    /// <param name="markdown">The Markdown text, or <see langword="null"/>.</param>
    /// <returns>The local targets in encounter order, excluding fenced code blocks and inline code.</returns>
    public static IReadOnlyList<string> ExtractLocalImageSourcesFromMarkdown(string? markdown)
    {
        string masked = MaskCode(markdown ?? string.Empty);
        List<string> result = [];
        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (Match match in MarkdownImageRegex().Matches(masked))
        {
            Group target = match.Groups["angle"].Success ? match.Groups["angle"] : match.Groups["bare"];
            AddSource(result, seen, target.Value);
        }

        AddHtmlSources(masked, result, seen);
        return result;
    }

    /// <summary>
    /// Extracts distinct local <c>src</c> values from real HTML <c>img</c> tags.
    /// </summary>
    /// <param name="html">The HTML fragment, or <see langword="null"/>.</param>
    /// <returns>The local sources in encounter order.</returns>
    public static IReadOnlyList<string> ExtractLocalImageSourcesFromHtml(string? html)
    {
        List<string> result = [];
        AddHtmlSources(html ?? string.Empty, result, new HashSet<string>(StringComparer.Ordinal));
        return result;
    }

    /// <summary>
    /// Extracts every distinct <c>src</c> value from real HTML <c>img</c> tags, including external URLs.
    /// </summary>
    /// <param name="html">The HTML fragment, or <see langword="null"/>.</param>
    /// <returns>The HTML-decoded sources in encounter order.</returns>
    public static IReadOnlyList<string> ExtractAllImageSourcesFromHtml(string? html)
    {
        List<string> result = [];
        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match tag in ImageTagRegex().Matches(html ?? string.Empty))
        {
            Match source = SrcAttributeRegex().Match(tag.Value);
            if (!source.Success)
            {
                continue;
            }

            string value = WebUtility.HtmlDecode(source.Groups["value"].Value).Trim();
            if (value.Length > 0 && seen.Add(value))
            {
                result.Add(value);
            }
        }

        return result;
    }

    /// <summary>
    /// Replaces matching <c>src</c> attribute values inside HTML <c>img</c> tags.
    /// </summary>
    /// <param name="html">The HTML fragment.</param>
    /// <param name="replacements">Local source to absolute attachment URL replacements.</param>
    /// <returns>The rewritten HTML with every other character preserved.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="html"/> or <paramref name="replacements"/> is <see langword="null"/>.</exception>
    public static string RewriteHtmlImageSources(
        string html,
        IReadOnlyDictionary<string, Uri> replacements)
    {
        ArgumentNullException.ThrowIfNull(html);
        ArgumentNullException.ThrowIfNull(replacements);

        return ImageTagRegex().Replace(html, tag => SrcAttributeRegex().Replace(tag.Value, attribute =>
        {
            string source = attribute.Groups["value"].Value;
            if (!replacements.TryGetValue(source, out Uri? replacement)
                && !replacements.TryGetValue(WebUtility.HtmlDecode(source), out replacement))
            {
                return attribute.Value;
            }

            Group value = attribute.Groups["value"];
            string encoded = WebUtility.HtmlEncode(replacement.AbsoluteUri);
            int start = value.Index - attribute.Index;
            return attribute.Value[..start] + encoded + attribute.Value[(start + value.Length)..];
        }));
    }

    private static void AddHtmlSources(string html, List<string> result, HashSet<string> seen)
    {
        foreach (Match tag in ImageTagRegex().Matches(html))
        {
            Match source = SrcAttributeRegex().Match(tag.Value);
            if (source.Success)
            {
                AddSource(result, seen, WebUtility.HtmlDecode(source.Groups["value"].Value));
            }
        }
    }

    private static void AddSource(List<string> result, HashSet<string> seen, string source)
    {
        string value = source.Trim();
        if (value.Length == 0 || IsExternalSource(value))
        {
            return;
        }

        if (seen.Add(value))
        {
            result.Add(value);
        }
    }

    private static string MaskCode(string input)
    {
        char[] buffer = input.ToCharArray();
        int index = 0;
        while (index < buffer.Length)
        {
            if (IsLineStart(buffer, index)
                && TryMaskFence(buffer, index, out int fenceEnd))
            {
                index = fenceEnd;
                continue;
            }

            if (buffer[index] == '`' && TryMaskInlineCode(buffer, index, out int codeEnd))
            {
                index = codeEnd;
                continue;
            }

            index++;
        }

        return new string(buffer);
    }

    private static bool IsLineStart(char[] buffer, int index) =>
        index == 0 || buffer[index - 1] == '\n';

    private static bool TryMaskFence(char[] buffer, int lineStart, out int end)
    {
        int marker = lineStart;
        while (marker < buffer.Length && marker - lineStart < 3 && buffer[marker] == ' ')
        {
            marker++;
        }

        if (marker >= buffer.Length || (buffer[marker] != '`' && buffer[marker] != '~'))
        {
            end = lineStart;
            return false;
        }

        char fence = buffer[marker];
        int fenceLength = CountRun(buffer, marker, fence);
        if (fenceLength < 3)
        {
            end = lineStart;
            return false;
        }

        int search = marker + fenceLength;
        search = FindLineEnd(buffer, search);
        while (search < buffer.Length)
        {
            int nextLine = search + 1;
            int close = nextLine;
            while (close < buffer.Length && close - nextLine < 3 && buffer[close] == ' ')
            {
                close++;
            }

            int closeLength = CountRun(buffer, close, fence);
            int closeLineEnd = FindLineEnd(buffer, close);
            if (closeLength >= fenceLength
                && IsBlankUntilLineEnd(buffer, close + closeLength, closeLineEnd))
            {
                int closingEnd = Math.Min(closeLineEnd + 1, buffer.Length);
                Mask(buffer, lineStart, closingEnd);
                end = closingEnd;
                return true;
            }

            search = closeLineEnd;
        }

        Mask(buffer, lineStart, buffer.Length);
        end = buffer.Length;
        return true;
    }

    private static int FindLineEnd(char[] buffer, int start)
    {
        int newline = Array.IndexOf(buffer, '\n', start);
        return newline < 0 ? buffer.Length : newline;
    }

    private static bool TryMaskInlineCode(char[] buffer, int start, out int end)
    {
        int runLength = CountRun(buffer, start, '`');
        int search = start + runLength;
        while (search < buffer.Length)
        {
            if (buffer[search] != '`')
            {
                search++;
                continue;
            }

            int closeLength = CountRun(buffer, search, '`');
            if (closeLength == runLength)
            {
                end = search + closeLength;
                Mask(buffer, start, end);
                return true;
            }

            search += closeLength;
        }

        end = start;
        return false;
    }

    private static int CountRun(char[] buffer, int start, char value)
    {
        int index = start;
        while (index < buffer.Length && buffer[index] == value)
        {
            index++;
        }

        return index - start;
    }

    private static bool IsBlankUntilLineEnd(char[] buffer, int start, int lineEnd)
    {
        for (int index = start; index < lineEnd; index++)
        {
            if (!char.IsWhiteSpace(buffer[index]))
            {
                return false;
            }
        }

        return true;
    }

    private static void Mask(char[] buffer, int start, int end)
    {
        for (int index = start; index < end; index++)
        {
            if (buffer[index] is not ('\r' or '\n'))
            {
                buffer[index] = ' ';
            }
        }
    }

    [GeneratedRegex(
        @"!\[(?<alt>[^\]]*)\]\(\s*(?:<(?<angle>[^>\r\n]*)>|(?<bare>[^\s\)]+))(?:\s+(?:""[^""]*""|'[^']*'))?\s*\)",
        RegexOptions.None,
        1000)]
    private static partial Regex MarkdownImageRegex();

    [GeneratedRegex(@"<img\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.Singleline, 1000)]
    private static partial Regex ImageTagRegex();

    [GeneratedRegex(
        @"\bsrc\s*=\s*(?:""(?<value>[^""]*)""|'(?<value>[^']*)'|(?<value>[^\s>]+))",
        RegexOptions.IgnoreCase,
        1000)]
    private static partial Regex SrcAttributeRegex();
}
