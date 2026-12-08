namespace TfsSync.Core.Domain;

/// <summary>
/// Represents a work item declared in a manifest before preset resolution.
/// </summary>
public sealed record WorkItem : WorkItemTemplate
{
    /// <summary>
    /// Gets the unified identifier of the item.
    /// </summary>
    /// <remarks>
    /// A positive <see cref="WorkItemId.TfsId"/> selects <c>UPDATE</c>; a non-numeric
    /// <see cref="WorkItemId.LocalId"/> selects <c>CREATE</c> and makes the item targetable; an
    /// absent identifier selects an anonymous <c>CREATE</c> that cannot be targeted.
    /// </remarks>
    public WorkItemId Id { get; init; } = WorkItemId.None;
}
