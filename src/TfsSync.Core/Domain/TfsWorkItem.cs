namespace TfsSync.Core.Domain;

/// <summary>
/// Defines the well-known Azure DevOps work item field and relation reference names used by TfsSync.
/// </summary>
public static class WorkItemFields
{
    /// <summary>
    /// The reference name of the title field.
    /// </summary>
    public const string Title = "System.Title";

    /// <summary>
    /// The reference name of the HTML description field.
    /// </summary>
    public const string Description = "System.Description";

    /// <summary>
    /// The reference name of the tags field.
    /// </summary>
    public const string Tags = "System.Tags";

    /// <summary>
    /// The relation reference name of the parent link (child to parent hierarchy).
    /// </summary>
    public const string ParentRelation = "System.LinkTypes.Hierarchy-Reverse";
}

/// <summary>
/// Represents a relation value attached to a work item through a JSON Patch operation.
/// </summary>
public sealed record WorkItemRelationReference
{
    /// <summary>
    /// Gets the relation reference name, for example <c>System.LinkTypes.Hierarchy-Reverse</c>.
    /// </summary>
    public required string Rel { get; init; }

    /// <summary>
    /// Gets the absolute URL of the related work item.
    /// </summary>
    public required Uri Url { get; init; }

    /// <summary>
    /// Gets the optional relation comment sent to TFS.
    /// </summary>
    public string? Comment { get; init; }
}

/// <summary>
/// Represents a relation returned by the Azure DevOps work item API.
/// </summary>
public sealed record TfsWorkItemRelation
{
    /// <summary>
    /// Gets the zero-based index of the relation in the work item's <c>relations</c> array.
    /// </summary>
    public int Index { get; init; }

    /// <summary>
    /// Gets the canonical relation reference name, for example <c>System.LinkTypes.Hierarchy-Reverse</c>.
    /// </summary>
    public required string Rel { get; init; }

    /// <summary>
    /// Gets the absolute URL of the related work item, when the API returned one.
    /// </summary>
    public Uri? Url { get; init; }

    /// <summary>
    /// Gets the target work item identifier parsed from <see cref="Url"/>, when the URL identifies a work item.
    /// </summary>
    public int? TargetId { get; init; }

    /// <summary>
    /// Gets the relation attributes reported by the API, converted to strings.
    /// </summary>
    public IReadOnlyDictionary<string, string> Attributes { get; init; } = FrozenDictionary<string, string>.Empty;
}

/// <summary>
/// Represents a work item returned by the Azure DevOps work item API.
/// </summary>
public sealed record TfsWorkItem
{
    /// <summary>
    /// Gets the numeric work item identifier.
    /// </summary>
    public required int Id { get; init; }

    /// <summary>
    /// Gets the revision number of the work item.
    /// </summary>
    public int Rev { get; init; }

    /// <summary>
    /// Gets the absolute URL of the work item, when the API returned one.
    /// </summary>
    public Uri? Url { get; init; }

    /// <summary>
    /// Gets the field values keyed by field reference name; comparisons are case-insensitive.
    /// </summary>
    public IReadOnlyDictionary<string, string> Fields { get; init; } = FrozenDictionary<string, string>.Empty;

    /// <summary>
    /// Gets the relations reported by the API.
    /// </summary>
    public IReadOnlyList<TfsWorkItemRelation> Relations { get; init; } = [];
}
