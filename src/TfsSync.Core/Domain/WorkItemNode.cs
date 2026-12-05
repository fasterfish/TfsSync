namespace TfsSync.Core.Domain;

/// <summary>
/// Represents a work item declared in a manifest before preset resolution.
/// </summary>
public sealed record WorkItemNode
{
    /// <summary>
    /// Gets the unique key that identifies the item within the manifest.
    /// </summary>
    public required string Key { get; init; }

    /// <summary>
    /// Gets the identifier of an existing work item to update; <see langword="null"/> creates a new item.
    /// </summary>
    public int? Id { get; init; }

    /// <summary>
    /// Gets the names of the presets applied to this item, in declaration order.
    /// </summary>
    /// <remarks>
    /// Presets merge in declaration order; later presets override earlier presets. When the list is
    /// empty, the manifest <c>defaults.presets</c> list applies instead.
    /// </remarks>
    public IReadOnlyList<string> Presets { get; init; } = [];

    /// <summary>
    /// Gets the Azure DevOps work item type, for example <c>Feature</c> or <c>Task</c>.
    /// </summary>
    public string? WorkItemType { get; init; }

    /// <summary>
    /// Gets the work item title.
    /// </summary>
    public string? Title { get; init; }

    /// <summary>
    /// Gets the inline Markdown description.
    /// </summary>
    public string? DescriptionMarkdown { get; init; }

    /// <summary>
    /// Gets the path to a Markdown file that contains the description.
    /// </summary>
    public string? DescriptionFile { get; init; }

    /// <summary>
    /// Gets the field values declared for the item.
    /// </summary>
    public IReadOnlyDictionary<string, string> Fields { get; init; } = FrozenDictionary<string, string>.Empty;

    /// <summary>
    /// Gets the tags declared for the item.
    /// </summary>
    public IReadOnlyList<string> Tags { get; init; } = [];

    /// <summary>
    /// Gets the HTML rendering profile override for this item, if any.
    /// </summary>
    public string? HtmlProfile { get; init; }

    /// <summary>
    /// Gets the arbitrary links declared for the item, keyed by link type alias or relation reference name.
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyList<WorkItemLinkTarget>> Links { get; init; }
        = FrozenDictionary<string, IReadOnlyList<WorkItemLinkTarget>>.Empty;

    /// <summary>
    /// Gets the key of another item in the same manifest that becomes the parent of this item.
    /// </summary>
    public string? ParentKey { get; init; }

    /// <summary>
    /// Gets the identifier of an existing work item that becomes the parent of this item.
    /// </summary>
    public int? ParentId { get; init; }

    /// <summary>
    /// Gets a value indicating whether the item declares a description, either inline or from a file.
    /// </summary>
    public bool HasDescription => DescriptionMarkdown is not null || DescriptionFile is not null;

    /// <summary>
    /// Gets a value indicating whether the item declares both an inline description and a description file.
    /// </summary>
    public bool HasConflictingDescriptionSources =>
        DescriptionMarkdown is not null && DescriptionFile is not null;
}
