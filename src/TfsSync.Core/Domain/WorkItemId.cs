namespace TfsSync.Core.Domain;

/// <summary>
/// Represents a work item or template identifier.
/// </summary>
/// <remarks>
/// The manifest surface distinguishes an unquoted positive integer (an existing TFS work item),
/// a non-numeric string (a local manifest reference), and an omitted value (an anonymous item).
/// A quoted numeric string is represented as a local id so validation can reject it as ambiguous.
/// </remarks>
public sealed record WorkItemId
{
    /// <summary>
    /// Gets an absent identifier, which creates an anonymous work item.
    /// </summary>
    public static WorkItemId None { get; } = new();

    /// <summary>
    /// Gets the positive TFS work item identifier, when the item is updated.
    /// </summary>
    public int? TfsId { get; init; }

    /// <summary>
    /// Gets the non-numeric local manifest identifier, when the item is created and targetable.
    /// </summary>
    public string? LocalId { get; init; }

    /// <summary>
    /// Gets a value indicating whether an identifier was declared.
    /// </summary>
    public bool IsPresent => TfsId is not null || LocalId is not null;

    /// <summary>
    /// Creates an identifier that references an existing TFS work item.
    /// </summary>
    /// <param name="id">The positive TFS work item identifier.</param>
    /// <returns>A <see cref="WorkItemId"/> carrying <paramref name="id"/>.</returns>
    public static WorkItemId FromTfsId(int id) => new() { TfsId = id };

    /// <summary>
    /// Creates a local manifest identifier.
    /// </summary>
    /// <param name="id">The non-empty local identifier.</param>
    /// <returns>A <see cref="WorkItemId"/> carrying <paramref name="id"/>.</returns>
    public static WorkItemId FromLocalId(string id) => new() { LocalId = id };
}
