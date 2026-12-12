using System.Globalization;
using System.Text;
using TfsSync.Core.Application;
using TfsSync.Core.Application.Html;

namespace TfsSync.Core.Infrastructure.Yaml;

public static partial class WorkItemManifestExporter
{
    private const string HierarchyForwardRelation = "System.LinkTypes.Hierarchy-Forward";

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

            builder.Append("    ").Append(YamlScalarQuoter.Quote(field.Name)).Append(": ").AppendLine(YamlScalarQuoter.Quote(field.Value ?? string.Empty));
        }
    }

    private static void AppendOptionalScalar(StringBuilder builder, string prefix, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            builder.Append(prefix).AppendLine(YamlScalarQuoter.Quote(value));
        }
    }

    private static void AppendProject(StringBuilder builder, string? project)
    {
        if (string.IsNullOrWhiteSpace(project))
        {
            return;
        }

        builder.AppendLine("tfs:");
        builder.Append("  project: ").AppendLine(YamlScalarQuoter.Quote(project));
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

            builder.Append(valuePrefix).Append(YamlScalarQuoter.Quote(name)).Append(": ").AppendLine(YamlScalarQuoter.Quote(value));
        }
    }

    private static void AppendTags(StringBuilder builder, string name, IReadOnlyList<string> tags, int indent)
    {
        string keyPrefix = new string(' ', indent + 2);
        string itemPrefix = new string(' ', indent + 4);
        if (tags.Count == 0)
        {
            builder.Append(keyPrefix).Append(YamlScalarQuoter.Quote(name)).AppendLine(": []");
            return;
        }

        builder.Append(keyPrefix).Append(YamlScalarQuoter.Quote(name)).AppendLine(":");
        foreach (string tag in tags)
        {
            builder.Append(itemPrefix).Append("- ").AppendLine(YamlScalarQuoter.Quote(tag));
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
            builder.Append("      ").Append(YamlScalarQuoter.Quote(alias)).AppendLine(":");
            foreach (ExportedLinkTarget target in groups[alias])
            {
                builder.Append("        - target: ").AppendLine(FormatTarget(target.Id, localIds));
                if (target.Comment is { } comment)
                {
                    builder.Append("          comment: ").AppendLine(YamlScalarQuoter.Quote(comment));
                }
            }
        }
    }

    private static string FormatTarget(int id, IReadOnlyDictionary<int, string>? localIds) =>
        localIds is not null && localIds.TryGetValue(id, out string? localId)
            ? YamlScalarQuoter.Quote(localId)
            : id.ToString(CultureInfo.InvariantCulture);

    private sealed record ExportedLinkTarget
    {
        public required int Id { get; init; }

        public string? Comment { get; init; }
    }
}
