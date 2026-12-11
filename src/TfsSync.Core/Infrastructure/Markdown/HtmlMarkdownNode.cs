namespace TfsSync.Core.Infrastructure.Markdown;

/// <summary>
/// Base type for parsed HTML nodes.
/// </summary>
internal abstract class HtmlNode;

/// <summary>
/// A text node.
/// </summary>
internal sealed class HtmlText(string value) : HtmlNode
{
    public string Value { get; } = value;
}

/// <summary>
/// An element node with its attributes and children.
/// </summary>
internal sealed class HtmlElement(string tagName, IReadOnlyDictionary<string, string>? attributes = null) : HtmlNode
{
    public string TagName { get; } = tagName;

    public IReadOnlyDictionary<string, string> Attributes { get; } = attributes ?? HtmlTagSets.EmptyAttributes;

    public List<HtmlNode> Children { get; } = [];
}
