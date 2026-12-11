namespace TfsSync.Core.Domain;

/// <summary>
/// Represents the reusable attributes shared by presets, manifest defaults, and work items.
/// </summary>
/// <remarks>
/// A <see cref="Preset"/> is a template with a <c>name</c>; a <see cref="WorkItem"/> is a template
/// with an <c>id</c>. The manifest <c>defaults</c> block uses the bare template.
/// </remarks>
public record WorkItemTemplate
{
    /// <summary>
    /// Gets the names of the presets this template inherits from, in declaration order.
    /// </summary>
    public IReadOnlyList<string> Presets { get; init; } = [];

    /// <summary>
    /// Gets the Azure DevOps work item type, for example <c>Feature</c> or <c>Task</c>.
    /// </summary>
    public string? Type { get; init; }

    /// <summary>
    /// Gets the work item title.
    /// </summary>
    public string? Title { get; init; }

    /// <summary>
    /// Gets the inline Markdown description.
    /// </summary>
    public string? Description { get; init; }

    /// <summary>
    /// Gets the path to a Markdown file that contains the description.
    /// </summary>
    public string? DescriptionFile { get; init; }

    /// <summary>
    /// Gets the HTML rendering profile.
    /// </summary>
    public string? HtmlProfile { get; init; }

    /// <summary>
    /// Gets the attachments declared by the template, in declaration order.
    /// </summary>
    public IReadOnlyList<WorkItemAttachment> Attachments { get; init; } = [];

    /// <summary>
    /// Gets the field values declared by the template, keyed by reference name or alias.
    /// </summary>
    public IReadOnlyDictionary<string, FieldValue> Fields { get; init; }
        = FrozenDictionary<string, FieldValue>.Empty;

    /// <summary>
    /// Gets the links declared by the template, keyed by link type alias or reference name.
    /// </summary>
    public IReadOnlyDictionary<string, LinkValue> Links { get; init; }
        = FrozenDictionary<string, LinkValue>.Empty;

    /// <summary>
    /// Gets the short field aliases, mapping an alias to a TFS field reference name.
    /// </summary>
    public IReadOnlyDictionary<string, string> FieldAliases { get; init; }
        = FrozenDictionary<string, string>.Empty;

    /// <summary>
    /// Gets the short link aliases, mapping an alias to a TFS relation reference name.
    /// </summary>
    public IReadOnlyDictionary<string, string> LinkAliases { get; init; }
        = FrozenDictionary<string, string>.Empty;

    /// <summary>
    /// Gets the local composition policy for Collection fields and multi-target link types.
    /// </summary>
    public InheritPolicy Inherit { get; init; } = new();

    /// <summary>
    /// Gets the server synchronization policy for Collection fields and multi-target link types.
    /// </summary>
    public ReconcilePolicy Reconcile { get; init; } = new();

    /// <summary>
    /// Gets a value indicating whether the template declares a description, either inline or from a file.
    /// </summary>
    public bool HasDescription => Description is not null || DescriptionFile is not null;

    /// <summary>
    /// Gets a value indicating whether the template declares both an inline description and a description file.
    /// </summary>
    public bool HasConflictingDescriptionSources => Description is not null && DescriptionFile is not null;
}
