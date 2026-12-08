namespace TfsSync.Core.Domain;

/// <summary>
/// Represents a link target declared in a manifest before local ids and external ids are resolved.
/// </summary>
/// <remarks>
/// <see cref="LocalId"/> and <see cref="Id"/> are mutually exclusive: a local id references another
/// item in the same manifest, while an identifier references an existing external work item.
/// </remarks>
public sealed record LinkTarget
{
    /// <summary>
    /// Gets the local manifest id of the target item, or <see langword="null"/> when <see cref="Id"/> is used.
    /// </summary>
    public string? LocalId { get; init; }

    /// <summary>
    /// Gets the identifier of an external target work item, or <see langword="null"/> when <see cref="LocalId"/> is used.
    /// </summary>
    public int? Id { get; init; }

    /// <summary>
    /// Gets the optional TFS relation comment attached to the link.
    /// </summary>
    public string? Comment { get; init; }

    /// <summary>
    /// Gets a value indicating whether the target declares neither a local id nor an external id.
    /// </summary>
    public bool IsEmpty => LocalId is null && Id is null;
}

/// <summary>
/// Represents a resolved arbitrary link between two work items.
/// </summary>
public sealed record WorkItemLink
{
    /// <summary>
    /// Gets the canonical TFS relation reference name, for example <c>System.LinkTypes.Related</c>.
    /// </summary>
    public required string RelationType { get; init; }

    /// <summary>
    /// Gets the local manifest id of the target item, or <see langword="null"/> when <see cref="TargetId"/> is used.
    /// </summary>
    public string? TargetLocalId { get; init; }

    /// <summary>
    /// Gets the identifier of the external target work item, or <see langword="null"/> when <see cref="TargetLocalId"/> is used.
    /// </summary>
    public int? TargetId { get; init; }

    /// <summary>
    /// Gets the optional TFS relation comment attached to the link.
    /// </summary>
    public string? Comment { get; init; }
}
