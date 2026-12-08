namespace TfsSync.Core.Domain;

/// <summary>
/// Identifies whether a link declaration is a scalar such as <c>parent</c> or a collection.
/// </summary>
public enum LinkValueKind
{
    /// <summary>
    /// The declaration is a single target, and may be an explicit <see langword="null"/>.
    /// </summary>
    Scalar = 0,

    /// <summary>
    /// The declaration is a sequence of targets, and may be an explicit empty list.
    /// </summary>
    Sequence = 1,
}

/// <summary>
/// Represents one declared link value before target ids and local ids are resolved.
/// </summary>
public sealed record LinkValue
{
    /// <summary>
    /// Gets the declaration shape.
    /// </summary>
    public LinkValueKind Kind { get; init; }

    /// <summary>
    /// Gets the scalar target for <see cref="LinkValueKind.Scalar"/> declarations.
    /// </summary>
    /// <remarks>
    /// <see langword="null"/> means the key was declared with an explicit <c>null</c>, which clears
    /// an inherited scalar link such as <c>parent</c>.
    /// </remarks>
    public LinkTarget? Target { get; init; }

    /// <summary>
    /// Gets the targets for <see cref="LinkValueKind.Sequence"/> declarations.
    /// </summary>
    public IReadOnlyList<LinkTarget> Targets { get; init; } = [];

    /// <summary>
    /// Gets a value indicating whether the declaration is an explicit scalar <c>null</c>.
    /// </summary>
    public bool IsNull => Kind == LinkValueKind.Scalar && Target is null;

    /// <summary>
    /// Creates an explicit scalar <c>null</c> declaration.
    /// </summary>
    /// <returns>A scalar declaration without a target.</returns>
    public static LinkValue ExplicitNull() => new() { Kind = LinkValueKind.Scalar };

    /// <summary>
    /// Creates a scalar declaration.
    /// </summary>
    /// <param name="target">The scalar target.</param>
    /// <returns>A scalar <see cref="LinkValue"/>.</returns>
    public static LinkValue FromScalar(LinkTarget target) => new()
    {
        Kind = LinkValueKind.Scalar,
        Target = target,
    };

    /// <summary>
    /// Creates a sequence declaration.
    /// </summary>
    /// <param name="targets">The declared targets; an empty list clears an inherited collection.</param>
    /// <returns>A sequence <see cref="LinkValue"/>.</returns>
    public static LinkValue FromSequence(IReadOnlyList<LinkTarget> targets) => new()
    {
        Kind = LinkValueKind.Sequence,
        Targets = targets,
    };

    /// <summary>
    /// Returns the declared targets; an explicit scalar <c>null</c> has no targets.
    /// </summary>
    /// <returns>The declared targets.</returns>
    public IReadOnlyList<LinkTarget> ToTargets()
    {
        if (Kind == LinkValueKind.Sequence)
        {
            return Targets;
        }

        return Target is null ? [] : [Target];
    }
}
