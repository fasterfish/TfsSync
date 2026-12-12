using System.Text;
using System.Text.RegularExpressions;

namespace TfsSync.Core.Application.Html;

/// <summary>
/// Compares description HTML after undoing the normalization on-prem TFS applies when it stores a
/// work item, so idempotent runs do not report false-positive <c>System.Description</c> updates.
/// </summary>
/// <remarks>
/// The normalization is deterministic and only affects markup outside <c>&lt;pre&gt;</c> and
/// <c>&lt;code&gt;</c> content: line endings, insignificant trailing whitespace before closing
/// block/cell tags, simple unquoted attribute values, and the self-closing syntax of HTML void
/// elements. Code content is compared verbatim.
/// </remarks>
internal static partial class DescriptionHtmlComparer
{
    private static readonly FrozenSet<string> BlockClosingTags =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "p",
            "div",
            "h1",
            "h2",
            "h3",
            "h4",
            "h5",
            "h6",
            "table",
            "thead",
            "tbody",
            "tfoot",
            "tr",
            "td",
            "th",
            "ul",
            "ol",
            "li",
            "dl",
            "dt",
            "dd",
            "blockquote",
            "section",
            "article",
            "header",
            "footer",
        }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    private static readonly FrozenSet<string> VoidElements =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "area",
            "base",
            "br",
            "col",
            "embed",
            "hr",
            "img",
            "input",
            "link",
            "meta",
            "param",
            "source",
            "track",
            "wbr",
        }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Determines whether <paramref name="current"/> and <paramref name="desired"/> are equivalent
    /// descriptions once server-side normalization is removed from both sides.
    /// </summary>
    /// <param name="current">The value reported by the server.</param>
    /// <param name="desired">The value TfsSync would send.</param>
    /// <returns><see langword="true"/> when both values normalize to the same markup.</returns>
    public static bool AreEquivalent(string? current, string? desired)
    {
        if (ReferenceEquals(current, desired))
        {
            return true;
        }

        if (current is null || desired is null)
        {
            return false;
        }

        return string.Equals(Normalize(current), Normalize(desired), StringComparison.Ordinal);
    }

    /// <summary>
    /// Normalizes <paramref name="html"/> for comparison with the server-normalized value without
    /// altering the HTML that is sent in PATCH payloads.
    /// </summary>
    /// <param name="html">The HTML to normalize.</param>
    /// <returns>A deterministic comparison key for the supplied markup.</returns>
    public static string Normalize(string html)
    {
        ArgumentNullException.ThrowIfNull(html);

        string normalized = html
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Trim();

        return normalized.Length == 0 ? normalized : NormalizeMarkup(normalized);
    }

    private static string NormalizeMarkup(string html)
    {
        StringBuilder builder = new(html.Length);
        int position = 0;
        int protectedDepth = 0;

        foreach (Match tagMatch in TagRegex().Matches(html))
        {
            string text = html[position..tagMatch.Index];
            builder.Append(protectedDepth > 0
                ? text
                : TrimBeforeClosingBlockTag(text, tagMatch.Value));

            string tag = tagMatch.Value;
            if (!tag.StartsWith("<!", StringComparison.Ordinal))
            {
                string tagName = ReadTagName(tag);
                bool isClosing = IsClosingTag(tag);

                string normalizedTag = protectedDepth == 0 && !isClosing && VoidElements.Contains(tagName)
                    ? NormalizeVoidElementClosing(tag)
                    : tag;

                builder.Append(NormalizeAttributes(normalizedTag));

                if (IsProtectedElement(tagName))
                {
                    if (isClosing)
                    {
                        if (protectedDepth > 0)
                        {
                            protectedDepth--;
                        }
                    }
                    else if (!tag.EndsWith("/>", StringComparison.Ordinal))
                    {
                        protectedDepth++;
                    }
                }
            }
            else
            {
                builder.Append(tag);
            }

            position = tagMatch.Index + tagMatch.Length;
        }

        string tail = html[position..];
        builder.Append(protectedDepth > 0 ? tail : TrimBeforeClosingBlockTag(tail, string.Empty));
        return builder.ToString();
    }

    private static string NormalizeVoidElementClosing(string tag) =>
        VoidElementClosingRegex().Replace(tag, ">");

    private static string NormalizeAttributes(string tag) =>
        UnquotedAttributeRegex().Replace(
            tag,
            static match => $"{match.Groups["name"].Value}=\"{match.Groups["value"].Value}\"");

    private static string TrimBeforeClosingBlockTag(string text, string nextTag)
    {
        if (text.Length == 0 || nextTag.Length == 0 || !IsClosingTag(nextTag))
        {
            return text;
        }

        string tagName = ReadTagName(nextTag);
        return BlockClosingTags.Contains(tagName) ? text.TrimEnd() : text;
    }

    private static bool IsProtectedElement(string tagName) =>
        tagName.Equals("pre", StringComparison.OrdinalIgnoreCase)
        || tagName.Equals("code", StringComparison.OrdinalIgnoreCase);

    private static bool IsClosingTag(string tag) =>
        tag.Length > 1 && tag[1] == '/';

    private static string ReadTagName(string tag)
    {
        Match match = TagNameRegex().Match(tag);
        return match.Success ? match.Groups["name"].Value : string.Empty;
    }

    [GeneratedRegex(@"<[^>]+>", RegexOptions.None, 1000)]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"<(?:/\s*)?(?<name>[A-Za-z][A-Za-z0-9:-]*)", RegexOptions.IgnoreCase, 1000)]
    private static partial Regex TagNameRegex();

    [GeneratedRegex(@"\s*/?>$", RegexOptions.None, 1000)]
    private static partial Regex VoidElementClosingRegex();

    [GeneratedRegex(@"(?<=\s)(?<name>[A-Za-z_:][-A-Za-z0-9_:.]*)\s*=\s*(?<value>[^\s""'=<>`]+)", RegexOptions.None, 1000)]
    private static partial Regex UnquotedAttributeRegex();
}
