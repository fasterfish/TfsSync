using System.Collections.Frozen;
using TfsSync.Core.Domain;

namespace TfsSync.Core.Application.Api;

/// <summary>
/// Builds the JSON Patch operations that create or update a work item from a resolved <see cref="WorkItemSpec"/>.
/// </summary>
public static class WorkItemPatchBuilder
{
    private static readonly FrozenSet<string> ReservedFields =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            WorkItemFields.Title,
            WorkItemFields.Description,
            WorkItemFields.Tags,
        }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Builds the operations that create a work item.
    /// </summary>
    /// <param name="spec">The resolved work item settings.</param>
    /// <param name="descriptionHtml">The canonicalized HTML description, or <see langword="null"/> to omit it.</param>
    /// <returns>An ordered list of <c>add</c> operations.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="spec"/> is <see langword="null"/>.</exception>
    public static IReadOnlyList<WorkItemPatchOperation> BuildCreate(WorkItemSpec spec, string? descriptionHtml) =>
        Build(spec, descriptionHtml, PatchOperationKind.Add);

    /// <summary>
    /// Builds the operations that update an existing work item.
    /// </summary>
    /// <param name="spec">The resolved work item settings.</param>
    /// <param name="descriptionHtml">The canonicalized HTML description, or <see langword="null"/> to omit it.</param>
    /// <returns>An ordered list of <c>replace</c> operations.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="spec"/> is <see langword="null"/>.</exception>
    public static IReadOnlyList<WorkItemPatchOperation> BuildUpdate(WorkItemSpec spec, string? descriptionHtml) =>
        Build(spec, descriptionHtml, PatchOperationKind.Replace);

    /// <summary>
    /// Builds the operation that links a child work item to its parent.
    /// </summary>
    /// <param name="parentId">The numeric identifier of the parent work item.</param>
    /// <param name="baseUrl">The collection base URL.</param>
    /// <returns>An <c>add</c> operation targeting <c>/relations/-</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="baseUrl"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="parentId"/> is zero or negative.</exception>
    public static WorkItemPatchOperation BuildParentLink(int parentId, Uri baseUrl)
    {
        ArgumentNullException.ThrowIfNull(baseUrl);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(parentId);

        Uri normalizedBase = baseUrl.AbsoluteUri.EndsWith('/')
            ? baseUrl
            : new Uri(baseUrl.AbsoluteUri + "/", UriKind.Absolute);

        return WorkItemPatchOperation.AddRelation(new WorkItemRelationReference
        {
            Rel = WorkItemFields.ParentRelation,
            Url = new Uri(normalizedBase, $"_apis/wit/workItems/{parentId}"),
        });
    }

    private static List<WorkItemPatchOperation> Build(
        WorkItemSpec spec,
        string? descriptionHtml,
        PatchOperationKind fieldKind)
    {
        ArgumentNullException.ThrowIfNull(spec);

        var operations = new List<WorkItemPatchOperation>(capacity: 4 + spec.Fields.Count);

        if (!string.IsNullOrWhiteSpace(spec.Title))
        {
            operations.Add(CreateFieldOperation(fieldKind, WorkItemFields.Title, spec.Title));
        }

        if (descriptionHtml is not null)
        {
            operations.Add(CreateFieldOperation(fieldKind, WorkItemFields.Description, descriptionHtml));
        }

        string? tags = JoinTags(spec.Tags);
        if (tags is not null)
        {
            operations.Add(CreateFieldOperation(fieldKind, WorkItemFields.Tags, tags));
        }

        foreach ((string field, string value) in spec.Fields.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
        {
            if (!ReservedFields.Contains(field))
            {
                operations.Add(CreateFieldOperation(fieldKind, field, value));
            }
        }

        return operations;
    }

    private static WorkItemPatchOperation CreateFieldOperation(
        PatchOperationKind fieldKind,
        string field,
        string value) =>
        fieldKind == PatchOperationKind.Add
            ? WorkItemPatchOperation.AddField(field, value)
            : WorkItemPatchOperation.ReplaceField(field, value);

    private static string? JoinTags(IReadOnlyList<string> tags)
    {
        var unique = new List<string>(tags.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (string tag in tags)
        {
            if (string.IsNullOrWhiteSpace(tag))
            {
                continue;
            }

            string trimmed = tag.Trim();
            if (seen.Add(trimmed))
            {
                unique.Add(trimmed);
            }
        }

        return unique.Count == 0 ? null : string.Join("; ", unique);
    }
}
