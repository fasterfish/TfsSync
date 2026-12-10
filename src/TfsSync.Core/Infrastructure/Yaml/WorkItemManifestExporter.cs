using System.Globalization;
using System.Text;
using TfsSync.Core.Application;
using TfsSync.Core.Application.Html;

namespace TfsSync.Core.Infrastructure.Yaml;

/// <summary>
/// Exports a single fetched work item as a v0.8 manifest document that can be edited and re-applied.
/// </summary>
public static class WorkItemManifestExporter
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
    /// <returns>A YAML document ending with a newline.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="workItem"/> is <see langword="null"/>.</exception>
    public static string Export(
        TfsWorkItem workItem,
        IReadOnlyDictionary<string, string>? fields = null,
        IHtmlToMarkdownConverter? markdownConverter = null)
    {
        ArgumentNullException.ThrowIfNull(workItem);

        IReadOnlyDictionary<string, string> source = fields ?? workItem.Fields;
        StringBuilder builder = new StringBuilder();
        builder.AppendLine("version: \"1\"");
        AppendProject(builder, GetField(workItem.Fields, "System.TeamProject"));
        builder.AppendLine("items:");
        builder.Append("  - id: ").AppendLine(workItem.Id.ToString(CultureInfo.InvariantCulture));
        AppendOptionalScalar(builder, "    type: ", GetField(workItem.Fields, "System.WorkItemType"));
        AppendOptionalScalar(builder, "    title: ", GetField(workItem.Fields, WorkItemFields.Title));
        AppendDescription(builder, GetField(workItem.Fields, WorkItemFields.Description), markdownConverter);
        AppendFields(builder, source);
        AppendLinks(builder, workItem.Relations);
        return builder.ToString();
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

    private static void AppendFields(StringBuilder builder, IReadOnlyDictionary<string, string> fields)
    {
        List<KeyValuePair<string, string>> editable = fields
            .Where(static pair => !IsStructuralField(pair.Key))
            .OrderBy(static pair => pair.Key, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (editable.Count == 0)
        {
            return;
        }

        builder.AppendLine("    fields:");
        foreach ((string name, string value) in editable)
        {
            if (string.Equals(name, WorkItemFields.Tags, StringComparison.OrdinalIgnoreCase))
            {
                AppendTags(builder, name, value);
                continue;
            }

            builder.Append("      ").Append(Quote(name)).Append(": ").AppendLine(Quote(value));
        }
    }

    private static bool IsStructuralField(string name) =>
        string.Equals(name, WorkItemFields.Title, StringComparison.OrdinalIgnoreCase)
        || string.Equals(name, WorkItemFields.Description, StringComparison.OrdinalIgnoreCase)
        || string.Equals(name, "System.WorkItemType", StringComparison.OrdinalIgnoreCase);

    private static void AppendTags(StringBuilder builder, string name, string value)
    {
        List<string> tags = value
            .Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (tags.Count == 0)
        {
            builder.Append("      ").Append(Quote(name)).AppendLine(": []");
            return;
        }

        builder.Append("      ").Append(Quote(name)).AppendLine(":");
        foreach (string tag in tags)
        {
            builder.Append("        - ").AppendLine(Quote(tag));
        }
    }

    private static void AppendLinks(StringBuilder builder, IReadOnlyList<TfsWorkItemRelation> relations)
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
                .AppendLine(parent.ToString(CultureInfo.InvariantCulture));
        }

        foreach (string alias in groupOrder)
        {
            builder.Append("      ").Append(Quote(alias)).AppendLine(":");
            foreach (ExportedLinkTarget target in groups[alias])
            {
                builder.Append("        - target: ").AppendLine(target.Id.ToString(CultureInfo.InvariantCulture));
                if (target.Comment is { } comment)
                {
                    builder.Append("          comment: ").AppendLine(Quote(comment));
                }
            }
        }
    }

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

    private sealed record ExportedLinkTarget
    {
        public required int Id { get; init; }

        public string? Comment { get; init; }
    }
}
