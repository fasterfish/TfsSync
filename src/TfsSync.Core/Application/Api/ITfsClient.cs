namespace TfsSync.Core.Application.Api;

/// <summary>
/// Defines the work item operations TfsSync needs from TFS / Azure DevOps Server and Azure DevOps Services.
/// </summary>
public interface ITfsClient
{
    /// <summary>
    /// Gets a work item including its relations.
    /// </summary>
    /// <param name="id">The numeric work item identifier.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>The work item returned by the server.</returns>
    Task<TfsWorkItem> GetWorkItemAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates a work item in <paramref name="project"/>.
    /// </summary>
    /// <param name="project">The Azure DevOps project name or identifier.</param>
    /// <param name="workItemType">The work item type, for example <c>Feature</c> or <c>User Story</c>.</param>
    /// <param name="operations">The JSON Patch operations applied to the new item.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>The created work item.</returns>
    Task<TfsWorkItem> CreateWorkItemAsync(
        string project,
        string workItemType,
        IReadOnlyList<WorkItemPatchOperation> operations,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates an existing work item.
    /// </summary>
    /// <param name="id">The numeric work item identifier.</param>
    /// <param name="operations">The JSON Patch operations applied to the item.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>The updated work item.</returns>
    Task<TfsWorkItem> UpdateWorkItemAsync(
        int id,
        IReadOnlyList<WorkItemPatchOperation> operations,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the reference names of the fields that the server marks read-only for a work item type.
    /// </summary>
    /// <param name="project">The Azure DevOps project name or identifier.</param>
    /// <param name="workItemType">The work item type, for example <c>Feature</c> or <c>User Story</c>.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>The read-only field reference names, compared case-insensitively.</returns>
    Task<IReadOnlySet<string>> GetReadOnlyFieldReferencesAsync(
        string project,
        string workItemType,
        CancellationToken cancellationToken = default);
}
