namespace TfsSync.Core.Infrastructure.Markdown;

/// <summary>
/// Shared tag sets and element classification helpers for the HTML-to-Markdown pipeline.
/// </summary>
internal static class HtmlTagSets
{
    internal static readonly IReadOnlyDictionary<string, string> EmptyAttributes =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    internal static readonly FrozenSet<string> VoidTags = CreateTagSet(
        "area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "param", "source", "track", "wbr");

    internal static readonly FrozenSet<string> SkippedTags = CreateTagSet(
        "script", "style", "iframe", "object", "embed");

    internal static readonly FrozenSet<string> BlockTags = CreateTagSet(
        "p", "div", "section", "article", "header", "footer", "main", "nav", "aside", "figure", "figcaption",
        "dl", "dt", "dd", "form", "fieldset", "h1", "h2", "h3", "h4", "h5", "h6", "ul", "ol", "li",
        "table", "thead", "tbody", "tfoot", "tr", "th", "td", "blockquote", "pre", "hr");

    internal static bool IsTag(string tag, string name) =>
        string.Equals(tag, name, StringComparison.OrdinalIgnoreCase);

    internal static bool IsBlockElement(HtmlElement element) => BlockTags.Contains(element.TagName);

    internal static bool TryGetHeadingLevel(string tag, out int level)
    {
        level = 0;
        if (tag.Length != 2 || tag[0] is not ('h' or 'H') || tag[1] is < '1' or > '6')
        {
            return false;
        }

        level = tag[1] - '0';
        return true;
    }

    private static FrozenSet<string> CreateTagSet(params string[] tags) =>
        tags.ToFrozenSet(StringComparer.OrdinalIgnoreCase);
}
