namespace TfsSync.Core.Domain;

/// <summary>
/// Represents the effective settings of a work item after manifest defaults and presets are merged.
/// </summary>
public sealed record WorkItemSpec
{
    /// <summary>
    /// Gets the effective Azure DevOps work item type.
    /// </summary>
    public string? WorkItemType { get; init; }

    /// <summary>
    /// Gets the effective work item title.
    /// </summary>
    public string? Title { get; init; }

    /// <summary>
    /// Gets the effective inline Markdown description.
    /// </summary>
    public string? Description { get; init; }

    /// <summary>
    /// Gets the effective path to a Markdown description file.
    /// </summary>
    public string? DescriptionFile { get; init; }

    /// <summary>
    /// Gets the interpolated UTF-8 contents of <see cref="DescriptionFile"/> when the file was readable.
    /// </summary>
    public string? DescriptionFileContent { get; init; }

    /// <summary>
    /// Gets the Markdown description used for rendering and image validation.
    /// </summary>
    public string? EffectiveDescription => DescriptionFileContent ?? Description;

    /// <summary>
    /// Gets the effective HTML rendering profile.
    /// </summary>
    public string? HtmlProfile { get; init; }

    /// <summary>
    /// Gets the effective attachments after presets, defaults, and the item are merged.
    /// </summary>
    public IReadOnlyList<WorkItemAttachment> Attachments { get; init; } = [];

    /// <summary>
    /// Gets the effective field values.
    /// </summary>
    public IReadOnlyDictionary<string, string> Fields { get; init; } = FrozenDictionary<string, string>.Empty;

    /// <summary>
    /// Gets the effective tags.
    /// </summary>
    public IReadOnlyList<string> Tags { get; init; } = [];
}
