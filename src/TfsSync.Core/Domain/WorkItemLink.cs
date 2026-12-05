namespace TfsSync.Core.Domain;

/// <summary>
/// Represents a link target declared in a manifest before presets and item keys are resolved.
/// </summary>
/// <remarks>
/// <see cref="Key"/> and <see cref="Id"/> are mutually exclusive: a key references another item in the
/// same manifest, while an identifier references an existing external work item.
/// </remarks>
public sealed record WorkItemLinkTarget
{
    /// <summary>
    /// Gets the manifest key of the target item, or <see langword="null"/> when <see cref="Id"/> is used.
    /// </summary>
    public string? Key { get; init; }

    /// <summary>
    /// Gets the identifier of an external target work item, or <see langword="null"/> when <see cref="Key"/> is used.
    /// </summary>
    public int? Id { get; init; }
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
    /// Gets the manifest key of the target item, or <see langword="null"/> when <see cref="TargetId"/> is used.
    /// </summary>
    public string? TargetKey { get; init; }

    /// <summary>
    /// Gets the identifier of the external target work item, or <see langword="null"/> when <see cref="TargetKey"/> is used.
    /// </summary>
    public int? TargetId { get; init; }
}
