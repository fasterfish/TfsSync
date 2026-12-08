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
        Build(spec, descriptionHtml);

    /// <summary>
    /// Builds the operations that update an existing work item.
    /// </summary>
    /// <param name="spec">The resolved work item settings.</param>
    /// <param name="descriptionHtml">The canonicalized HTML description, or <see langword="null"/> to omit it.</param>
    /// <returns>An ordered list of upsert <c>add</c> operations.</returns>
    /// <remarks>
    /// TFS treats <c>add</c> as an upsert: it overwrites existing fields and creates unset ones, whereas
    /// <c>replace</c> fails with HTTP 400 when the field has no value yet.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="spec"/> is <see langword="null"/>.</exception>
    public static IReadOnlyList<WorkItemPatchOperation> BuildUpdate(WorkItemSpec spec, string? descriptionHtml) =>
        Build(spec, descriptionHtml);

    /// <summary>
    /// Builds the operation that links a child work item to its parent.
    /// </summary>
    /// <param name="parentId">The numeric identifier of the parent work item.</param>
    /// <param name="baseUrl">The collection base URL.</param>
    /// <returns>An <c>add</c> operation targeting <c>/relations/-</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="baseUrl"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="parentId"/> is zero or negative.</exception>
    public static WorkItemPatchOperation BuildParentLink(int parentId, Uri baseUrl) =>
        BuildRelationLink(WorkItemFields.ParentRelation, parentId, baseUrl);

    /// <summary>
    /// Builds the operation that links a work item to another work item through a relation.
    /// </summary>
    /// <param name="relationType">The TFS relation reference name, for example <c>System.LinkTypes.Related</c>.</param>
    /// <param name="targetId">The numeric identifier of the target work item.</param>
    /// <param name="baseUrl">The collection base URL.</param>
    /// <param name="comment">An optional TFS relation comment.</param>
    /// <returns>An <c>add</c> operation targeting <c>/relations/-</c>.</returns>
    /// <exception cref="ArgumentException"><paramref name="relationType"/> is empty or whitespace.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="baseUrl"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="targetId"/> is zero or negative.</exception>
    public static WorkItemPatchOperation BuildRelationLink(
        string relationType,
        int targetId,
        Uri baseUrl,
        string? comment = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(relationType);
        ArgumentNullException.ThrowIfNull(baseUrl);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(targetId);

        Uri normalizedBase = baseUrl.AbsoluteUri.EndsWith('/')
            ? baseUrl
            : new Uri(baseUrl.AbsoluteUri + "/", UriKind.Absolute);

        return WorkItemPatchOperation.AddRelation(new WorkItemRelationReference
        {
            Rel = relationType.Trim(),
            Url = new Uri(normalizedBase, $"_apis/wit/workItems/{targetId}"),
            Comment = string.IsNullOrWhiteSpace(comment) ? null : comment,
        });
    }

    private static List<WorkItemPatchOperation> Build(WorkItemSpec spec, string? descriptionHtml)
    {
        ArgumentNullException.ThrowIfNull(spec);

        List<WorkItemPatchOperation> operations = new List<WorkItemPatchOperation>(capacity: 4 + spec.Fields.Count);
        Dictionary<string, int> fieldIndexes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        if (!string.IsNullOrWhiteSpace(spec.Title))
        {
            AddField(WorkItemFields.Title, spec.Title);
        }

        if (descriptionHtml is not null)
        {
            AddField(WorkItemFields.Description, descriptionHtml);
        }

        string? tags = JoinTags(spec.Tags);
        if (tags is not null)
        {
            AddField(WorkItemFields.Tags, tags);
        }

        foreach ((string field, string value) in spec.Fields.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
        {
            if (!ReservedFields.Contains(field))
            {
                AddField(field, value);
            }
        }

        return operations;

        // TFS rejects a payload that updates one field more than once (VS403691), so the same
        // /fields/<ReferenceName> path is always collapsed to its last value.
        void AddField(string fieldName, string value)
        {
            WorkItemPatchOperation operation = WorkItemPatchOperation.AddField(fieldName, value);
            if (fieldIndexes.TryGetValue(operation.Path, out int index))
            {
                operations[index] = operation;
                return;
            }

            fieldIndexes[operation.Path] = operations.Count;
            operations.Add(operation);
        }
    }

    private static string? JoinTags(IReadOnlyList<string> tags)
    {
        List<string> unique = new List<string>(tags.Count);
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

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
