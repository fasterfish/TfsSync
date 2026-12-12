using System.Text;
using TfsSync.Core.Application.Html;

namespace TfsSync.Core.Infrastructure.Yaml;

/// <summary>
/// Exports fetched work items as <c>version: "1"</c> manifest documents that can be edited and re-applied.
/// </summary>
public static partial class WorkItemManifestExporter
{
    private const string TeamProjectField = "System.TeamProject";
    private const string WorkItemTypeField = "System.WorkItemType";

    /// <summary>
    /// Serializes <paramref name="workItem"/> into a single-item <c>version: "1"</c> manifest.
    /// </summary>
    /// <param name="workItem">The work item returned by the server.</param>
    /// <param name="fields">
    /// The already-filtered fields to write under <c>fields</c>; when omitted, every field of the work item is used.
    /// </param>
    /// <param name="markdownConverter">
    /// The optional converter that turns the raw HTML description into Markdown; when supplied the
    /// description is exported as Markdown and <c>htmlProfile</c> is omitted.
    /// </param>
    /// <param name="asTemplate">
    /// A value indicating whether the item is exported as a reusable template: the numeric id becomes a
    /// deterministic local id, internal link targets become local ids, and <c>writeBack: false</c> is emitted.
    /// </param>
    /// <returns>A YAML document ending with a newline.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="workItem"/> is <see langword="null"/>.</exception>
    public static string Export(
        TfsWorkItem workItem,
        IReadOnlyDictionary<string, string>? fields = null,
        IHtmlToMarkdownConverter? markdownConverter = null,
        bool asTemplate = false)
    {
        ArgumentNullException.ThrowIfNull(workItem);

        IReadOnlyDictionary<string, string> source = fields ?? workItem.Fields;
        IReadOnlyDictionary<int, string>? localIds = asTemplate
            ? ManifestTemplateSupport.BuildLocalIds([workItem])
            : null;
        StringBuilder builder = new StringBuilder();
        builder.AppendLine("version: \"1\"");
        if (asTemplate)
        {
            builder.AppendLine("writeBack: false");
        }

        AppendProject(builder, GetField(workItem.Fields, TeamProjectField));
        builder.AppendLine("items:");
        AppendItem(builder, workItem, FilterEditableFields(source), [], markdownConverter, localIds);
        return builder.ToString();
    }

    /// <summary>
    /// Serializes multiple work items into a single <c>version: "1"</c> manifest with parent-first ordering and
    /// optional <c>defaults:</c> deduplication of shared editable fields.
    /// </summary>
    /// <param name="workItems">The work items returned by the server, in discovery order.</param>
    /// <param name="fieldSelector">
    /// The optional selector that resolves the already-filtered fields for one work item; when omitted,
    /// <see cref="TfsWorkItem.Fields"/> is used.
    /// </param>
    /// <param name="markdownConverter">
    /// The optional converter that turns the raw HTML descriptions into Markdown; when supplied the
    /// descriptions are exported as Markdown and <c>htmlProfile</c> is omitted.
    /// </param>
    /// <param name="extractDefaults">
    /// A value indicating whether editable fields shared by every item are factored into
    /// <c>defaults.fields</c>; <see langword="false"/> keeps every field on each item.
    /// </param>
    /// <param name="asTemplate">
    /// A value indicating whether the items are exported as reusable templates: numeric ids become
    /// deterministic local ids, internal link targets become local ids, and <c>writeBack: false</c> is emitted.
    /// </param>
    /// <returns>A YAML document ending with a newline.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="workItems"/> is <see langword="null"/>.</exception>
    public static string ExportMany(
        IReadOnlyList<TfsWorkItem> workItems,
        Func<TfsWorkItem, IReadOnlyDictionary<string, string>>? fieldSelector = null,
        IHtmlToMarkdownConverter? markdownConverter = null,
        bool extractDefaults = true,
        bool asTemplate = false)
    {
        ArgumentNullException.ThrowIfNull(workItems);

        if (workItems.Count == 0)
        {
            return asTemplate ? "version: \"1\"\nwriteBack: false\nitems: []\n" : "version: \"1\"\nitems: []\n";
        }

        if (workItems.Count == 1)
        {
            TfsWorkItem single = workItems[0];
            return Export(single, fieldSelector?.Invoke(single), markdownConverter, asTemplate);
        }

        List<TfsWorkItem> ordered = OrderParentFirst(workItems);
        IReadOnlyDictionary<int, string>? localIds = asTemplate
            ? ManifestTemplateSupport.BuildLocalIds(ordered)
            : null;
        List<Dictionary<string, string>> editable = new List<Dictionary<string, string>>(ordered.Count);
        foreach (TfsWorkItem item in ordered)
        {
            editable.Add(FilterEditableFields(fieldSelector?.Invoke(item) ?? item.Fields));
        }

        List<SharedField> shared = extractDefaults ? FindSharedFields(editable) : [];

        StringBuilder builder = new StringBuilder();
        builder.AppendLine("version: \"1\"");
        if (asTemplate)
        {
            builder.AppendLine("writeBack: false");
        }

        AppendProject(builder, FindSharedProject(ordered));
        AppendDefaults(builder, shared);
        builder.AppendLine("items:");
        for (int index = 0; index < ordered.Count; index++)
        {
            AppendItem(builder, ordered[index], editable[index], shared, markdownConverter, localIds);
        }

        return builder.ToString();
    }

    private static Dictionary<string, string> FilterEditableFields(IReadOnlyDictionary<string, string> fields)
    {
        Dictionary<string, string> editable = new Dictionary<string, string>(fields.Count, StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, string> pair in fields)
        {
            if (!IsStructuralField(pair.Key))
            {
                editable[pair.Key] = pair.Value;
            }
        }

        return editable;
    }

    private static List<TfsWorkItem> OrderParentFirst(IReadOnlyList<TfsWorkItem> workItems)
    {
        Dictionary<int, int> indexById = new Dictionary<int, int>(workItems.Count);
        for (int index = 0; index < workItems.Count; index++)
        {
            indexById.TryAdd(workItems[index].Id, index);
        }

        List<TfsWorkItem> ordered = new List<TfsWorkItem>(workItems.Count);
        HashSet<int> emitted = [];
        while (ordered.Count < workItems.Count)
        {
            bool progressed = false;
            for (int index = 0; index < workItems.Count; index++)
            {
                if (emitted.Contains(index) || HasPendingParent(index))
                {
                    continue;
                }

                emitted.Add(index);
                ordered.Add(workItems[index]);
                progressed = true;
            }

            if (progressed)
            {
                continue;
            }

            // Every remaining item waits on a parent inside a cycle; emit them in input order so
            // the manifest stays deterministic instead of looping forever.
            for (int index = 0; index < workItems.Count; index++)
            {
                if (emitted.Add(index))
                {
                    ordered.Add(workItems[index]);
                }
            }
        }

        return ordered;

        bool HasPendingParent(int index)
        {
            return FindParentId(workItems[index]) is { } parentId
                && indexById.TryGetValue(parentId, out int parentIndex)
                && parentIndex != index
                && !emitted.Contains(parentIndex);
        }
    }

    private static int? FindParentId(TfsWorkItem workItem)
    {
        foreach (TfsWorkItemRelation relation in workItem.Relations)
        {
            if (string.Equals(relation.Rel, WorkItemFields.ParentRelation, StringComparison.OrdinalIgnoreCase)
                && relation.TargetId is { } targetId
                && targetId > 0)
            {
                return targetId;
            }
        }

        return null;
    }

    private static string? FindSharedProject(IReadOnlyList<TfsWorkItem> workItems)
    {
        string? project = null;
        foreach (TfsWorkItem workItem in workItems)
        {
            string? value = GetField(workItem.Fields, TeamProjectField);
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            string trimmed = value.Trim();
            if (project is null)
            {
                project = trimmed;
            }
            else if (!string.Equals(project, trimmed, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
        }

        return project;
    }

    private static List<SharedField> FindSharedFields(List<Dictionary<string, string>> items)
    {
        List<SharedField> shared = [];
        if (items.Count < 2)
        {
            return shared;
        }

        IReadOnlyDictionary<string, string> first = items[0];
        foreach (KeyValuePair<string, string> pair in first)
        {
            if (string.Equals(pair.Key, WorkItemFields.Tags, StringComparison.OrdinalIgnoreCase))
            {
                if (TryGetSharedTags(items, out List<string> tags))
                {
                    shared.Add(new SharedField { Name = pair.Key, Tags = tags });
                }

                continue;
            }

            bool identical = true;
            foreach (Dictionary<string, string> item in items)
            {
                if (!item.TryGetValue(pair.Key, out string? value)
                    || !string.Equals(value, pair.Value, StringComparison.Ordinal))
                {
                    identical = false;
                    break;
                }
            }

            if (identical)
            {
                shared.Add(new SharedField { Name = pair.Key, Value = pair.Value });
            }
        }

        shared.Sort(static (left, right) => StringComparer.OrdinalIgnoreCase.Compare(left.Name, right.Name));
        return shared;
    }

    private static bool TryGetSharedTags(
        List<Dictionary<string, string>> items,
        out List<string> tags)
    {
        tags = [];
        HashSet<string>? reference = null;
        foreach (Dictionary<string, string> item in items)
        {
            if (!item.TryGetValue(WorkItemFields.Tags, out string? value))
            {
                return false;
            }

            List<string> parsed = SplitTags(value);
            if (parsed.Count == 0)
            {
                return false;
            }

            HashSet<string> set = new HashSet<string>(parsed, StringComparer.OrdinalIgnoreCase);
            if (reference is null)
            {
                reference = set;
                tags = parsed;
            }
            else if (!reference.SetEquals(set))
            {
                return false;
            }
        }

        return reference is not null;
    }

    private static List<string> SplitTags(string value) =>
        value
            .Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    private static string? GetField(IReadOnlyDictionary<string, string> fields, string name) =>
        fields.TryGetValue(name, out string? value) ? value : null;

    private static bool IsStructuralField(string name) =>
        string.Equals(name, WorkItemFields.Title, StringComparison.OrdinalIgnoreCase)
        || string.Equals(name, WorkItemFields.Description, StringComparison.OrdinalIgnoreCase)
        || string.Equals(name, WorkItemTypeField, StringComparison.OrdinalIgnoreCase);

    private sealed record SharedField
    {
        public required string Name { get; init; }

        public string? Value { get; init; }

        public IReadOnlyList<string>? Tags { get; init; }
    }
}
