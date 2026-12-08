using System.Globalization;
using TfsSync.Core.Application.Api;

namespace TfsSync.Core.Application.Sync;

/// <summary>
/// Computes the client-side field and relation differences between a desired work item and the
/// current server state.
/// </summary>
internal static class WorkItemDiffer
{
    /// <summary>
    /// Represents the relations that a single link type or the scalar parent link must remove and add.
    /// </summary>
    /// <param name="RemoveIndexes">The zero-based server indices to remove.</param>
    /// <param name="AddTargets">The target work item identifiers to add.</param>
    public sealed record RelationDiff(IReadOnlyList<int> RemoveIndexes, IReadOnlyList<int> AddTargets)
    {
        /// <summary>
        /// Gets an empty difference.
        /// </summary>
        public static RelationDiff Empty { get; } = new([], []);

        /// <summary>
        /// Gets a value indicating whether no relation changes are required.
        /// </summary>
        public bool IsEmpty => RemoveIndexes.Count == 0 && AddTargets.Count == 0;
    }

    /// <summary>
    /// Builds the <c>System.Tags</c> operation required to reconcile the desired tags.
    /// </summary>
    /// <param name="desiredTags">The resolved desired tags.</param>
    /// <param name="declared">Whether the manifest declared <c>System.Tags</c>.</param>
    /// <param name="mode">The reconciliation policy.</param>
    /// <param name="currentFields">The current server fields.</param>
    /// <returns>The operation to apply, or <see langword="null"/> when the tags are unmanaged or already match.</returns>
    public static WorkItemPatchOperation? BuildTagsOperation(
        IReadOnlyList<string> desiredTags,
        bool declared,
        ReconcileMode mode,
        IReadOnlyDictionary<string, string> currentFields)
    {
        ArgumentNullException.ThrowIfNull(desiredTags);
        ArgumentNullException.ThrowIfNull(currentFields);

        if (!declared)
        {
            return null;
        }

        List<string> desired = Normalize(desiredTags);
        List<string> current = Normalize(SplitTags(
            currentFields.TryGetValue(WorkItemFields.Tags, out string? currentValue) ? currentValue : null));
        HashSet<string> currentSet = new(current, StringComparer.OrdinalIgnoreCase);

        if (mode == ReconcileMode.Replace)
        {
            if (desired.Count == 0)
            {
                return currentSet.Count == 0
                    ? null
                    : WorkItemPatchOperation.AddField(WorkItemFields.Tags, string.Empty);
            }

            return currentSet.SetEquals(desired)
                ? null
                : WorkItemPatchOperation.AddField(WorkItemFields.Tags, string.Join("; ", desired));
        }

        if (desired.Count == 0 || desired.TrueForAll(currentSet.Contains))
        {
            return null;
        }

        List<string> union = new(current.Count + desired.Count);
        union.AddRange(current);
        foreach (string tag in desired)
        {
            if (currentSet.Add(tag))
            {
                union.Add(tag);
            }
        }

        return WorkItemPatchOperation.AddField(WorkItemFields.Tags, string.Join("; ", union));
    }

    /// <summary>
    /// Computes the parent hierarchy changes for a managed <c>links.parent</c> declaration.
    /// </summary>
    /// <param name="desiredParentId">The desired parent identifier, or <see langword="null"/> to detach.</param>
    /// <param name="existing">The current server work item.</param>
    /// <returns>The relations to remove and the parent to add.</returns>
    public static RelationDiff DiffParent(int? desiredParentId, TfsWorkItem existing)
    {
        ArgumentNullException.ThrowIfNull(existing);

        List<int> remove = [];
        bool matched = false;
        for (int index = 0; index < existing.Relations.Count; index++)
        {
            TfsWorkItemRelation relation = existing.Relations[index];
            if (!IsParentRelation(relation))
            {
                continue;
            }

            int? targetId = GetTargetId(relation);
            if (desiredParentId is int desired && !matched && targetId == desired)
            {
                matched = true;
                continue;
            }

            remove.Add(index);
        }

        List<int> add = desiredParentId is int parentId && !matched ? [parentId] : [];
        return new RelationDiff(remove, add);
    }

    /// <summary>
    /// Computes the changes for one canonical multi-target link type under a reconciliation policy.
    /// </summary>
    /// <param name="relationType">The canonical TFS relation reference name.</param>
    /// <param name="mode">The reconciliation policy for the link type.</param>
    /// <param name="desiredTargets">The desired target identifiers.</param>
    /// <param name="existing">The current server work item.</param>
    /// <returns>The relations to remove and the targets to add.</returns>
    public static RelationDiff DiffLinkType(
        string relationType,
        ReconcileMode mode,
        IReadOnlyCollection<int> desiredTargets,
        TfsWorkItem existing)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(relationType);
        ArgumentNullException.ThrowIfNull(desiredTargets);
        ArgumentNullException.ThrowIfNull(existing);

        HashSet<int> desired = [.. desiredTargets];
        HashSet<int> current = [];
        List<int> remove = [];
        bool removeUnmatched = mode == ReconcileMode.Replace;

        for (int index = 0; index < existing.Relations.Count; index++)
        {
            TfsWorkItemRelation relation = existing.Relations[index];
            if (!string.Equals(relation.Rel, relationType, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            int? targetId = GetTargetId(relation);
            if (targetId is not int id)
            {
                if (removeUnmatched)
                {
                    remove.Add(index);
                }

                continue;
            }

            if (!current.Add(id))
            {
                if (removeUnmatched)
                {
                    remove.Add(index);
                }

                continue;
            }

            if (removeUnmatched && !desired.Contains(id))
            {
                remove.Add(index);
            }
        }

        List<int> add = [.. desired.Where(targetId => !current.Contains(targetId))];
        return new RelationDiff(remove, add);
    }

    /// <summary>
    /// Builds ordered JSON Patch relation operations.
    /// </summary>
    /// <param name="removeIndexes">The server indices to remove.</param>
    /// <param name="additions">The relation type, target identifier, and optional comment triples to add.</param>
    /// <param name="baseUrl">The collection base URL used to build relation URLs.</param>
    /// <returns>
    /// Remove operations sorted by index descending, followed by de-duplicated add operations.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="removeIndexes"/>, <paramref name="additions"/>, or <paramref name="baseUrl"/> is
    /// <see langword="null"/>.
    /// </exception>
    public static IReadOnlyList<WorkItemPatchOperation> BuildRelationOperations(
        IEnumerable<int> removeIndexes,
        IEnumerable<(string RelationType, int TargetId, string? Comment)> additions,
        Uri baseUrl)
    {
        ArgumentNullException.ThrowIfNull(removeIndexes);
        ArgumentNullException.ThrowIfNull(additions);
        ArgumentNullException.ThrowIfNull(baseUrl);

        List<WorkItemPatchOperation> operations = [];
        foreach (int index in removeIndexes.Distinct().OrderByDescending(static index => index))
        {
            operations.Add(WorkItemPatchOperation.RemoveRelation(index));
        }

        HashSet<string> added = new(StringComparer.OrdinalIgnoreCase);
        foreach ((string relationType, int targetId, string? comment) in additions)
        {
            if (added.Add($"{relationType}\u0000{targetId.ToString(CultureInfo.InvariantCulture)}"))
            {
                operations.Add(WorkItemPatchBuilder.BuildRelationLink(relationType, targetId, baseUrl, comment));
            }
        }

        return operations;
    }

    private static bool IsParentRelation(TfsWorkItemRelation relation) =>
        string.Equals(relation.Rel, WorkItemFields.ParentRelation, StringComparison.OrdinalIgnoreCase);

    private static int? GetTargetId(TfsWorkItemRelation relation)
    {
        if (relation.TargetId is { } targetId)
        {
            return targetId;
        }

        if (relation.Url is null)
        {
            return null;
        }

        string path = relation.Url.AbsolutePath.TrimEnd('/');
        int separator = path.LastIndexOf('/');
        return separator >= 0
            && int.TryParse(path.AsSpan(separator + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int parsed)
                ? parsed
                : null;
    }

    private static string[] SplitTags(string? value) =>
        value is null
            ? []
            : value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static List<string> Normalize(IEnumerable<string> values)
    {
        List<string> normalized = [];
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        foreach (string value in values)
        {
            string trimmed = value.Trim();
            if (trimmed.Length > 0 && seen.Add(trimmed))
            {
                normalized.Add(trimmed);
            }
        }

        return normalized;
    }
}
