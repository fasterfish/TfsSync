using System.Globalization;
using System.Text;
using TfsSync.Core.Application;
using TfsSync.Core.Application.Html;

namespace TfsSync.Core.Infrastructure.Yaml;

/// <summary>
/// Exports fetched work items as v0.8 manifest documents that can be edited and re-applied.
/// </summary>
public static class WorkItemManifestExporter
{
    private const string HierarchyForwardRelation = "System.LinkTypes.Hierarchy-Forward";
    private const string TeamProjectField = "System.TeamProject";
    private const string WorkItemTypeField = "System.WorkItemType";

    private static readonly FrozenDictionary<string, string> BuiltInAliases =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["System.LinkTypes.Related"] = "related",
            ["System.LinkTypes.Dependency-Reverse"] = "predecessor",
            ["System.LinkTypes.Dependency-Forward"] = "successor",
            ["System.LinkTypes.Duplicate-Forward"] = "duplicate",
            ["System.LinkTypes.Duplicate-Reverse"] = "duplicateOf",
            ["Microsoft.VSTS.Common.TestedBy-Forward"] = "testedBy",
            ["Microsoft.VSTS.Common.TestedBy-Reverse"] = "tests",
        }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Serializes <paramref name="workItem"/> into a single-item v0.8 manifest.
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
    /// Serializes multiple work items into a single v0.8 manifest with parent-first ordering and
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

    private static void AppendItem(
        StringBuilder builder,
        TfsWorkItem workItem,
        IReadOnlyDictionary<string, string> editableFields,
        IReadOnlyList<SharedField> shared,
        IHtmlToMarkdownConverter? markdownConverter,
        IReadOnlyDictionary<int, string>? localIds)
    {
        builder.Append("  - id: ").AppendLine(FormatTarget(workItem.Id, localIds));
        AppendOptionalScalar(builder, "    type: ", GetField(workItem.Fields, WorkItemTypeField));
        AppendOptionalScalar(builder, "    title: ", GetField(workItem.Fields, WorkItemFields.Title));
        AppendDescription(builder, GetField(workItem.Fields, WorkItemFields.Description), markdownConverter);

        Dictionary<string, string> remaining = new Dictionary<string, string>(editableFields, StringComparer.OrdinalIgnoreCase);
        foreach (SharedField field in shared)
        {
            remaining.Remove(field.Name);
        }

        AppendFields(builder, remaining, indent: 4);
        AppendLinks(builder, workItem.Relations, localIds);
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

    private static void AppendDefaults(StringBuilder builder, List<SharedField> shared)
    {
        if (shared.Count == 0)
        {
            return;
        }

        builder.AppendLine("defaults:");
        builder.AppendLine("  fields:");
        foreach (SharedField field in shared)
        {
            if (field.Tags is { } tags)
            {
                AppendTags(builder, field.Name, tags, indent: 2);
                continue;
            }

            builder.Append("    ").Append(Quote(field.Name)).Append(": ").AppendLine(Quote(field.Value ?? string.Empty));
        }
    }

    private static string? GetField(IReadOnlyDictionary<string, string> fields, string name) =>
        fields.TryGetValue(name, out string? value) ? value : null;

    private static void AppendOptionalScalar(StringBuilder builder, string prefix, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            builder.Append(prefix).AppendLine(Quote(value));
        }
    }

    private static void AppendProject(StringBuilder builder, string? project)
    {
        if (string.IsNullOrWhiteSpace(project))
        {
            return;
        }

        builder.AppendLine("tfs:");
        builder.Append("  project: ").AppendLine(Quote(project));
    }

    private static void AppendDescription(
        StringBuilder builder,
        string? description,
        IHtmlToMarkdownConverter? markdownConverter)
    {
        if (string.IsNullOrWhiteSpace(description))
        {
            return;
        }

        if (markdownConverter is not null)
        {
            string markdown = markdownConverter.Convert(description);
            if (string.IsNullOrWhiteSpace(markdown))
            {
                return;
            }

            AppendDescriptionValue(builder, markdown);
            return;
        }

        // The server description is raw HTML; the plain profile keeps it from being wrapped again
        // in the tfs-description-content container when the manifest is rendered or applied.
        builder.AppendLine("    htmlProfile: plain");
        AppendDescriptionValue(builder, description);
    }

    private static void AppendDescriptionValue(StringBuilder builder, string value)
    {
        string normalized = value
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .TrimEnd('\n');
        string[] lines = normalized.Split('\n');

        // An explicit indentation indicator keeps leading whitespace of the first content line intact;
        // without it YAML infers a deeper indentation and strips that whitespace.
        bool startsWithIndentation = lines.FirstOrDefault(static line => line.Length > 0) is { } first
            && (first[0] == ' ' || first[0] == '\t');
        builder.AppendLine(startsWithIndentation ? "    description: |2" : "    description: |");
        foreach (string line in lines)
        {
            if (line.Length == 0)
            {
                builder.AppendLine();
            }
            else
            {
                builder.Append("      ").AppendLine(line);
            }
        }
    }

    private static void AppendFields(
        StringBuilder builder,
        IReadOnlyDictionary<string, string> fields,
        int indent)
    {
        List<KeyValuePair<string, string>> editable = fields
            .Where(static pair => !IsStructuralField(pair.Key))
            .OrderBy(static pair => pair.Key, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (editable.Count == 0)
        {
            return;
        }

        string keyPrefix = new string(' ', indent);
        string valuePrefix = new string(' ', indent + 2);
        builder.Append(keyPrefix).AppendLine("fields:");
        foreach ((string name, string value) in editable)
        {
            if (string.Equals(name, WorkItemFields.Tags, StringComparison.OrdinalIgnoreCase))
            {
                AppendTags(builder, name, SplitTags(value), indent);
                continue;
            }

            builder.Append(valuePrefix).Append(Quote(name)).Append(": ").AppendLine(Quote(value));
        }
    }

    private static bool IsStructuralField(string name) =>
        string.Equals(name, WorkItemFields.Title, StringComparison.OrdinalIgnoreCase)
        || string.Equals(name, WorkItemFields.Description, StringComparison.OrdinalIgnoreCase)
        || string.Equals(name, WorkItemTypeField, StringComparison.OrdinalIgnoreCase);

    private static void AppendTags(StringBuilder builder, string name, IReadOnlyList<string> tags, int indent)
    {
        string keyPrefix = new string(' ', indent + 2);
        string itemPrefix = new string(' ', indent + 4);
        if (tags.Count == 0)
        {
            builder.Append(keyPrefix).Append(Quote(name)).AppendLine(": []");
            return;
        }

        builder.Append(keyPrefix).Append(Quote(name)).AppendLine(":");
        foreach (string tag in tags)
        {
            builder.Append(itemPrefix).Append("- ").AppendLine(Quote(tag));
        }
    }

    private static void AppendLinks(
        StringBuilder builder,
        IReadOnlyList<TfsWorkItemRelation> relations,
        IReadOnlyDictionary<int, string>? localIds)
    {
        int? parentId = null;
        Dictionary<string, List<ExportedLinkTarget>> groups = new Dictionary<string, List<ExportedLinkTarget>>(StringComparer.OrdinalIgnoreCase);
        List<string> groupOrder = [];

        foreach (TfsWorkItemRelation relation in relations)
        {
            if (relation.TargetId is not { } targetId)
            {
                continue;
            }

            // Non-work-item relations (ArtifactLink, Hyperlink, AttachedFile) can expose a numeric
            // target parsed from the URL tail, but their relation name is not a link type a manifest
            // can declare. Skip them instead of emitting a key that fails validation.
            if (targetId <= 0
                || (!BuiltInAliases.ContainsKey(relation.Rel) && !relation.Rel.Contains('.')))
            {
                continue;
            }

            if (string.Equals(relation.Rel, WorkItemFields.ParentRelation, StringComparison.OrdinalIgnoreCase))
            {
                parentId ??= targetId;
                continue;
            }

            if (string.Equals(relation.Rel, HierarchyForwardRelation, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string alias = BuiltInAliases.TryGetValue(relation.Rel, out string? builtIn) ? builtIn : relation.Rel;
            if (string.IsNullOrWhiteSpace(alias)
                || string.Equals(alias, LinkAliasSupport.ParentKey, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string? comment = relation.Attributes.TryGetValue("comment", out string? relationComment)
                && !string.IsNullOrWhiteSpace(relationComment)
                    ? relationComment.Trim()
                    : null;

            if (!groups.TryGetValue(alias, out List<ExportedLinkTarget>? targets))
            {
                targets = [];
                groups[alias] = targets;
                groupOrder.Add(alias);
            }

            if (!targets.Any(target => target.Id == targetId
                && string.Equals(target.Comment, comment, StringComparison.Ordinal)))
            {
                targets.Add(new ExportedLinkTarget { Id = targetId, Comment = comment });
            }
        }

        if (parentId is null && groupOrder.Count == 0)
        {
            return;
        }

        builder.AppendLine("    links:");
        if (parentId is { } parent)
        {
            builder.Append("      ").Append(LinkAliasSupport.ParentKey).Append(": ")
                .AppendLine(FormatTarget(parent, localIds));
        }

        foreach (string alias in groupOrder)
        {
            builder.Append("      ").Append(Quote(alias)).AppendLine(":");
            foreach (ExportedLinkTarget target in groups[alias])
            {
                builder.Append("        - target: ").AppendLine(FormatTarget(target.Id, localIds));
                if (target.Comment is { } comment)
                {
                    builder.Append("          comment: ").AppendLine(Quote(comment));
                }
            }
        }
    }

    private static string FormatTarget(int id, IReadOnlyDictionary<int, string>? localIds) =>
        localIds is not null && localIds.TryGetValue(id, out string? localId)
            ? Quote(localId)
            : id.ToString(CultureInfo.InvariantCulture);

    private static string Quote(string value)
    {
        if (value.Length == 0)
        {
            return "\"\"";
        }

        if (IsPlainSafe(value))
        {
            return value;
        }

        if (value.Any(char.IsControl))
        {
            return DoubleQuote(value);
        }

        return $"'{value.Replace("'", "''", StringComparison.Ordinal)}'";
    }

    private static bool IsPlainSafe(string value)
    {
        if (char.IsWhiteSpace(value[0]) || char.IsWhiteSpace(value[^1]) || char.IsDigit(value[0]))
        {
            return false;
        }

        if (value[0] is '-' or '+' or '.' or '?' or ':' or ',' or '[' or ']' or '{' or '}' or '#'
            or '&' or '*' or '!' or '|' or '>' or '%' or '@' or '`' or '\'' or '"')
        {
            return false;
        }

        if (value.EndsWith(':') || value.Any(char.IsControl))
        {
            return false;
        }

        if (value.Contains(": ", StringComparison.Ordinal)
            || value.Contains(" #", StringComparison.Ordinal)
            || value.Contains('\n')
            || value.Contains('\r')
            || value.Contains('\t'))
        {
            return false;
        }

        return !value.Equals("null", StringComparison.OrdinalIgnoreCase)
            && !value.Equals("~", StringComparison.Ordinal)
            && !value.Equals("true", StringComparison.OrdinalIgnoreCase)
            && !value.Equals("false", StringComparison.OrdinalIgnoreCase)
            && !value.Equals("yes", StringComparison.OrdinalIgnoreCase)
            && !value.Equals("no", StringComparison.OrdinalIgnoreCase)
            && !value.Equals("on", StringComparison.OrdinalIgnoreCase)
            && !value.Equals("off", StringComparison.OrdinalIgnoreCase);
    }

    private static string DoubleQuote(string value)
    {
        StringBuilder builder = new StringBuilder(value.Length + 2);
        builder.Append('"');
        foreach (char character in value)
        {
            switch (character)
            {
                case '\\':
                    builder.Append("\\\\");
                    break;
                case '"':
                    builder.Append("\\\"");
                    break;
                case '\n':
                    builder.Append("\\n");
                    break;
                case '\r':
                    builder.Append("\\r");
                    break;
                case '\t':
                    builder.Append("\\t");
                    break;
                default:
                    if (char.IsControl(character))
                    {
                        builder.Append("\\u").Append(((int)character).ToString("x4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        builder.Append(character);
                    }

                    break;
            }
        }

        builder.Append('"');
        return builder.ToString();
    }

    private sealed record SharedField
    {
        public required string Name { get; init; }

        public string? Value { get; init; }

        public IReadOnlyList<string>? Tags { get; init; }
    }

    private sealed record ExportedLinkTarget
    {
        public required int Id { get; init; }

        public string? Comment { get; init; }
    }
}
