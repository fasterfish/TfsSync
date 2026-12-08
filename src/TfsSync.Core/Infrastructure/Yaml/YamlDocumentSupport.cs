using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using YamlDotNet.Core;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace TfsSync.Core.Infrastructure.Yaml;

/// <summary>
/// Shared YAML parsing and normalization helpers used by the manifest and preset loaders.
/// </summary>
internal static class YamlDocumentSupport
{
    /// <summary>
    /// Creates the deserializer used for manifest and preset documents.
    /// </summary>
    /// <returns>A deserializer with camel-case names and duplicate-key detection.</returns>
    public static IDeserializer CreateDeserializer()
    {
        return new DeserializerBuilder()
            .WithNamingConvention(CamelCaseNamingConvention.Instance)
            .WithDuplicateKeyChecking()
            .WithTypeConverter(new WorkItemIdYamlConverter())
            .WithTypeConverter(new WorkItemLinksYamlConverter())
            .Build();
    }

    /// <summary>
    /// Creates the lightweight deserializer used to index the preset names declared by a file.
    /// </summary>
    /// <returns>A deserializer that reads only <c>name</c> and ignores the rest of the document.</returns>
    public static IDeserializer CreatePresetNameDeserializer()
    {
        return new DeserializerBuilder()
            .WithNamingConvention(CamelCaseNamingConvention.Instance)
            .WithDuplicateKeyChecking()
            .IgnoreUnmatchedProperties()
            .Build();
    }

    /// <summary>
    /// Creates the validation issue reported for an unparsable YAML document.
    /// </summary>
    /// <param name="sourcePath">The source path, or <see langword="null"/> for in-memory YAML.</param>
    /// <param name="exception">The YamlDotNet parse failure.</param>
    /// <returns>An error issue with code <see cref="ValidationCodes.InvalidYaml"/>.</returns>
    public static ValidationIssue CreateParseIssue(string? sourcePath, YamlException exception)
    {
        return new ValidationIssue
        {
            Severity = ValidationSeverity.Error,
            Code = ValidationCodes.InvalidYaml,
            Message = exception.Message,
            Location = FormatLocation(sourcePath, exception.Start.Line),
        };
    }

    /// <summary>
    /// Creates a schema validation error issue.
    /// </summary>
    /// <param name="code">The stable validation code.</param>
    /// <param name="message">The human-readable failure description.</param>
    /// <param name="location">The YAML location that caused the issue.</param>
    /// <returns>An error issue carrying the supplied values.</returns>
    public static ValidationIssue CreateSchemaIssue(string code, string message, string? location)
    {
        return new ValidationIssue
        {
            Severity = ValidationSeverity.Error,
            Code = code,
            Message = message,
            Location = location,
        };
    }

    /// <summary>
    /// Trims optional text and maps blank input to <see langword="null"/>.
    /// </summary>
    /// <param name="value">The raw value.</param>
    /// <returns>The trimmed value, or <see langword="null"/> when it is blank.</returns>
    public static string? NormalizeOptionalText(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>
    /// Keeps description text verbatim (including indentation) but maps blank input to <see langword="null"/>.
    /// </summary>
    /// <param name="value">The raw description.</param>
    /// <returns>The original text, or <see langword="null"/> when it is blank.</returns>
    public static string? NormalizeDescription(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    /// <summary>
    /// Combines a source path with a document-relative location for validation messages.
    /// </summary>
    /// <param name="sourcePath">The source path, or <see langword="null"/>.</param>
    /// <param name="path">The document-relative location.</param>
    /// <returns>The combined location.</returns>
    public static string CombineLocation(string? sourcePath, string path) => sourcePath is null ? path : $"{sourcePath}:{path}";

    /// <summary>
    /// Converts a YAML scalar to its invariant string form.
    /// </summary>
    /// <param name="value">The raw scalar value.</param>
    /// <param name="text">The converted text when the method succeeds.</param>
    /// <returns><see langword="true"/> for scalar values; otherwise <see langword="false"/>.</returns>
    public static bool TryConvertScalar(object? value, out string text)
    {
        switch (value)
        {
            case null:
                text = string.Empty;
                return false;
            case string stringValue:
                text = stringValue;
                return true;
            case bool boolValue:
                text = boolValue ? "true" : "false";
                return true;
            case IFormattable formattable:
                text = formattable.ToString(null, CultureInfo.InvariantCulture) ?? string.Empty;
                return true;
            default:
                text = string.Empty;
                return false;
        }
    }

    /// <summary>
    /// Normalizes the <c>presets</c> value into a de-duplicated list of preset names.
    /// </summary>
    /// <param name="raw">The raw YAML value (scalar or sequence).</param>
    /// <param name="location">The issue location for schema errors.</param>
    /// <param name="issues">The issue list that receives schema errors.</param>
    /// <param name="presets">The normalized preset names when the method succeeds.</param>
    /// <returns><see langword="true"/> when the value is valid; otherwise <see langword="false"/>.</returns>
    public static bool TryNormalizePresets(
        object? raw,
        string location,
        List<ValidationIssue> issues,
        out IReadOnlyList<string> presets)
    {
        List<string> result = [];
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (raw is null)
        {
            presets = result;
            return true;
        }

        if (raw is string scalar)
        {
            return TryAddPreset(scalar, location, issues, result, seen, out presets);
        }

        if (raw is not IEnumerable sequence)
        {
            issues.Add(CreateSchemaIssue(
                ValidationCodes.InvalidSchema,
                "'presets' must be a preset name or a sequence of preset names.",
                location));
            presets = [];
            return false;
        }

        foreach (object? item in sequence)
        {
            if (!TryConvertScalar(item, out string name))
            {
                issues.Add(CreateSchemaIssue(
                    ValidationCodes.InvalidSchema,
                    "'presets' entries must be strings.",
                    location));
                presets = [];
                return false;
            }

            if (!TryAddPreset(name, location, issues, result, seen, out presets))
            {
                return false;
            }
        }

        presets = result;
        return true;
    }

    /// <summary>
    /// Builds the immutable field dictionary from raw YAML field values.
    /// </summary>
    /// <param name="raw">The raw field mapping, or <see langword="null"/>.</param>
    /// <param name="location">The issue location for schema errors.</param>
    /// <param name="issues">The issue list that receives schema errors.</param>
    /// <param name="fields">The normalized fields when the method succeeds.</param>
    /// <returns><see langword="true"/> when every field has a valid value; otherwise <see langword="false"/>.</returns>
    public static bool TryBuildFields(
        Dictionary<string, object?>? raw,
        string location,
        List<ValidationIssue> issues,
        out FrozenDictionary<string, FieldValue> fields)
    {
        Dictionary<string, FieldValue> result = new Dictionary<string, FieldValue>(StringComparer.OrdinalIgnoreCase);
        if (raw is not null)
        {
            foreach (KeyValuePair<string, object?> pair in raw)
            {
                string key = pair.Key.Trim();
                if (key.Length == 0)
                {
                    issues.Add(CreateSchemaIssue(
                        ValidationCodes.InvalidSchema,
                        "Field names must not be empty.",
                        location));
                    fields = FrozenDictionary<string, FieldValue>.Empty;
                    return false;
                }

                if (!TryBuildFieldValue(key, pair.Value, $"{location}.{key}", issues, out FieldValue? value))
                {
                    fields = FrozenDictionary<string, FieldValue>.Empty;
                    return false;
                }

                result[key] = value;
            }
        }

        fields = result.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
        return true;
    }

    /// <summary>
    /// Builds the immutable alias dictionary from raw YAML alias values.
    /// </summary>
    /// <param name="raw">The raw alias mapping, or <see langword="null"/>.</param>
    /// <param name="location">The issue location for schema errors.</param>
    /// <param name="issues">The issue list that receives schema errors.</param>
    /// <param name="aliases">The normalized aliases when the method succeeds.</param>
    /// <returns><see langword="true"/> when every alias has a non-empty key and target; otherwise <see langword="false"/>.</returns>
    public static bool TryBuildFieldAliases(
        Dictionary<string, object?>? raw,
        string location,
        List<ValidationIssue> issues,
        out FrozenDictionary<string, string> aliases) =>
        TryBuildAliases(raw, location, issues, "Field alias", "field", out aliases);

    /// <summary>
    /// Builds the immutable link alias dictionary from raw YAML alias values.
    /// </summary>
    /// <param name="raw">The raw alias mapping, or <see langword="null"/>.</param>
    /// <param name="location">The issue location for schema errors.</param>
    /// <param name="issues">The issue list that receives schema errors.</param>
    /// <param name="aliases">The normalized link aliases when the method succeeds.</param>
    /// <returns><see langword="true"/> when every alias has a non-empty key and target; otherwise <see langword="false"/>.</returns>
    public static bool TryBuildLinkAliases(
        Dictionary<string, object?>? raw,
        string location,
        List<ValidationIssue> issues,
        out FrozenDictionary<string, string> aliases) =>
        TryBuildAliases(raw, location, issues, "Link alias", "link type", out aliases);

    /// <summary>
    /// Builds the normalized template body shared by preset files, inline presets, manifest defaults, and work items.
    /// </summary>
    /// <param name="model">The raw template-shaped YAML model.</param>
    /// <param name="location">The parent location used as the prefix for issue locations, or <see langword="null"/>.</param>
    /// <param name="issues">The issue list that receives schema errors.</param>
    /// <param name="body">The normalized body when the method succeeds.</param>
    /// <returns><see langword="true"/> when every template value is valid; otherwise <see langword="false"/>.</returns>
    public static bool TryBuildTemplateBody(
        WorkItemTemplateYaml model,
        string? location,
        List<ValidationIssue> issues,
        [NotNullWhen(true)] out TemplateBody? body)
    {
        int issuesBefore = issues.Count;

        ReportLegacyTemplateProperties(model, location, issues);
        TryNormalizePresets(model.Presets, Child(location, "presets"), issues, out IReadOnlyList<string> presets);
        TryBuildFields(model.Fields, Child(location, "fields"), issues, out FrozenDictionary<string, FieldValue> fields);
        TryBuildLinks(model.Links, Child(location, "links"), issues, out FrozenDictionary<string, LinkValue> links);
        TryBuildFieldAliases(model.FieldAliases, Child(location, "fieldAliases"), issues, out FrozenDictionary<string, string> fieldAliases);
        TryBuildLinkAliases(model.LinkAliases, Child(location, "linkAliases"), issues, out FrozenDictionary<string, string> linkAliases);
        TryBuildInheritPolicy(model.Inherit, Child(location, "inherit"), issues, out InheritPolicy inherit);
        TryBuildReconcilePolicy(model.Reconcile, Child(location, "reconcile"), issues, out ReconcilePolicy reconcile);
        if (issues.Count > issuesBefore)
        {
            body = null;
            return false;
        }

        body = new TemplateBody
        {
            Presets = presets,
            Type = NormalizeOptionalText(model.Type),
            Title = NormalizeOptionalText(model.Title),
            Description = NormalizeDescription(model.Description),
            DescriptionFile = NormalizeOptionalText(model.DescriptionFile),
            HtmlProfile = NormalizeOptionalText(model.HtmlProfile),
            Fields = fields,
            Links = links,
            FieldAliases = fieldAliases,
            LinkAliases = linkAliases,
            Inherit = inherit,
            Reconcile = reconcile,
        };

        return true;
    }

    /// <summary>
    /// Reports removed v0.7 template properties with a clear v0.8 replacement.
    /// </summary>
    /// <param name="model">The raw template-shaped YAML model.</param>
    /// <param name="location">The parent location used as the prefix for issue locations, or <see langword="null"/>.</param>
    /// <param name="issues">The issue list that receives schema errors.</param>
    public static void ReportLegacyTemplateProperties(
        WorkItemTemplateYaml model,
        string? location,
        List<ValidationIssue> issues)
    {
        Report(model.TagsDeclared, "tags", "declare 'System.Tags' (or the 'Tags' alias) under 'fields'", location, issues);
        Report(model.AssignedToDeclared, "assignedTo", "declare 'System.AssignedTo' under 'fields'", location, issues);
        Report(model.AreaPathDeclared, "areaPath", "declare 'System.AreaPath' under 'fields'", location, issues);
        Report(model.IterationPathDeclared, "iterationPath", "declare 'System.IterationPath' under 'fields'", location, issues);
        Report(model.StateDeclared, "state", "declare 'System.State' under 'fields'", location, issues);
        Report(model.DescriptionMarkdownDeclared, "descriptionMarkdown", "rename it to 'description'", location, issues);
    }

    /// <summary>
    /// Reports removed v0.7 work item properties with a clear v0.8 replacement.
    /// </summary>
    /// <param name="model">The raw work item YAML model.</param>
    /// <param name="location">The parent location used as the prefix for issue locations, or <see langword="null"/>.</param>
    /// <param name="issues">The issue list that receives schema errors.</param>
    public static void ReportLegacyWorkItemProperties(
        WorkItemYaml model,
        string? location,
        List<ValidationIssue> issues)
    {
        Report(model.KeyDeclared, "key", "use 'id' for both local ids and TFS ids", location, issues);
        Report(model.ParentDeclared, "parent", "declare 'links.parent'", location, issues);
        Report(model.ParentIdDeclared, "parentId", "declare 'links.parent'", location, issues);
        Report(model.InlineDeclared, "inline", "declare named presets under 'inlinePresets' and reference them from 'presets'", location, issues);
    }

    /// <summary>
    /// Builds the immutable link dictionary from raw YAML link values.
    /// </summary>
    /// <param name="raw">The raw <c>links</c> mapping, or <see langword="null"/>.</param>
    /// <param name="location">The issue location for schema errors.</param>
    /// <param name="issues">The issue list that receives schema errors.</param>
    /// <param name="links">The normalized links when the method succeeds.</param>
    /// <returns><see langword="true"/> when every link is valid; otherwise <see langword="false"/>.</returns>
    public static bool TryBuildLinks(
        WorkItemLinksYaml? raw,
        string location,
        List<ValidationIssue> issues,
        out FrozenDictionary<string, LinkValue> links)
    {
        Dictionary<string, LinkValue> result = new(StringComparer.OrdinalIgnoreCase);
        if (raw is not null)
        {
            foreach (KeyValuePair<string, LinkValueYaml> pair in raw)
            {
                string linkType = pair.Key.Trim();
                if (linkType.Length == 0)
                {
                    issues.Add(CreateSchemaIssue(
                        ValidationCodes.InvalidSchema,
                        "Link type names must not be empty.",
                        location));
                    links = FrozenDictionary<string, LinkValue>.Empty;
                    return false;
                }

                bool isParent = string.Equals(linkType, "parent", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(linkType, WorkItemFields.ParentRelation, StringComparison.OrdinalIgnoreCase);

                if (pair.Value.IsInvalid)
                {
                    issues.Add(CreateSchemaIssue(
                        ValidationCodes.InvalidSchema,
                        $"Link '{linkType}' targets must be non-empty scalar work item ids or local ids, sequences of them, or '{{ target, comment }}' mappings.",
                        $"{location}.{linkType}"));
                    links = FrozenDictionary<string, LinkValue>.Empty;
                    return false;
                }

                if (isParent && pair.Value.IsSequence)
                {
                    issues.Add(CreateSchemaIssue(
                        ValidationCodes.ParentLinkSequence,
                        "links.parent accepts a single work item id, local id, or null; a sequence is not allowed.",
                        $"{location}.{linkType}"));
                    links = FrozenDictionary<string, LinkValue>.Empty;
                    return false;
                }

                if (pair.Value.IsSequence)
                {
                    List<LinkTarget> targets = new(pair.Value.Targets.Count);
                    foreach (LinkTargetYaml target in pair.Value.Targets)
                    {
                        if (target.Id is null && target.LocalId is null)
                        {
                            issues.Add(CreateSchemaIssue(
                                ValidationCodes.InvalidSchema,
                                $"Link '{linkType}' targets must declare a work item id or local id.",
                                $"{location}.{linkType}"));
                            links = FrozenDictionary<string, LinkValue>.Empty;
                            return false;
                        }

                        targets.Add(new LinkTarget
                        {
                            Id = target.Id,
                            LocalId = target.LocalId,
                            Comment = target.Comment,
                        });
                    }

                    result[linkType] = LinkValue.FromSequence(targets);
                    continue;
                }

                if (pair.Value.Target is null)
                {
                    if (!isParent)
                    {
                        issues.Add(CreateSchemaIssue(
                            ValidationCodes.InvalidSchema,
                            $"Link '{linkType}' must declare targets; only links.parent accepts null.",
                            $"{location}.{linkType}"));
                        links = FrozenDictionary<string, LinkValue>.Empty;
                        return false;
                    }

                    result[linkType] = LinkValue.ExplicitNull();
                    continue;
                }

                result[linkType] = LinkValue.FromScalar(new LinkTarget
                {
                    Id = pair.Value.Target.Id,
                    LocalId = pair.Value.Target.LocalId,
                    Comment = pair.Value.Target.Comment,
                });
            }
        }

        links = result.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
        return true;
    }

    private static bool TryBuildFieldValue(
        string key,
        object? raw,
        string location,
        List<ValidationIssue> issues,
        [NotNullWhen(true)] out FieldValue? value)
    {
        bool isTags = string.Equals(key, "Tags", StringComparison.OrdinalIgnoreCase)
            || string.Equals(key, WorkItemFields.Tags, StringComparison.OrdinalIgnoreCase);

        if (raw is not null and not string && raw is IEnumerable sequence)
        {
            if (!isTags)
            {
                issues.Add(CreateSchemaIssue(
                    ValidationCodes.InvalidSchema,
                    $"Field '{key}' must have a scalar value; only System.Tags accepts a list.",
                    location));
                value = null;
                return false;
            }

            List<string> tags = [];
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (object? item in sequence)
            {
                if (!TryConvertScalar(item, out string tag))
                {
                    issues.Add(CreateSchemaIssue(
                        ValidationCodes.InvalidSchema,
                        $"System.Tags entries must be strings.",
                        location));
                    value = null;
                    return false;
                }

                AddTags(tag, tags, seen);
            }

            value = FieldValue.FromList(tags);
            return true;
        }

        if (!TryConvertScalar(raw, out string text))
        {
            issues.Add(CreateSchemaIssue(
                ValidationCodes.InvalidSchema,
                $"Field '{key}' must have a scalar value.",
                location));
            value = null;
            return false;
        }

        if (isTags)
        {
            List<string> tags = [];
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            AddTags(text, tags, seen);
            value = FieldValue.FromList(tags);
            return true;
        }

        value = FieldValue.FromScalar(text);
        return true;
    }

    private static void AddTags(string raw, List<string> tags, HashSet<string> seen)
    {
        foreach (string part in raw.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (seen.Add(part))
            {
                tags.Add(part);
            }
        }
    }

    private static string Child(string? location, string key) =>
        string.IsNullOrEmpty(location) ? key : $"{location}.{key}";

    private static void Report(
        bool declared,
        string property,
        string replacement,
        string? location,
        List<ValidationIssue> issues)
    {
        if (!declared)
        {
            return;
        }

        issues.Add(CreateSchemaIssue(
            ValidationCodes.InvalidSchema,
            $"'{property}' was removed in manifest v0.8; {replacement}.",
            Child(location, property)));
    }

    private static bool TryBuildAliases(
        Dictionary<string, object?>? raw,
        string location,
        List<ValidationIssue> issues,
        string label,
        string targetLabel,
        out FrozenDictionary<string, string> aliases)
    {
        Dictionary<string, string> result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (raw is not null)
        {
            foreach (KeyValuePair<string, object?> pair in raw)
            {
                if (string.IsNullOrWhiteSpace(pair.Key))
                {
                    issues.Add(CreateSchemaIssue(
                        ValidationCodes.InvalidSchema,
                        $"{label} names must not be empty.",
                        location));
                    aliases = FrozenDictionary<string, string>.Empty;
                    return false;
                }

                if (!TryConvertScalar(pair.Value, out string target) || target.Trim().Length == 0)
                {
                    issues.Add(CreateSchemaIssue(
                        ValidationCodes.InvalidSchema,
                        $"{label} '{pair.Key.Trim()}' must target a non-empty scalar {targetLabel} reference name.",
                        $"{location}.{pair.Key.Trim()}"));
                    aliases = FrozenDictionary<string, string>.Empty;
                    return false;
                }

                result[pair.Key.Trim()] = target.Trim();
            }
        }

        aliases = result.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
        return true;
    }

    private static void TryBuildInheritPolicy(
        PolicyYaml? raw,
        string location,
        List<ValidationIssue> issues,
        out InheritPolicy policy)
    {
        if (raw is null)
        {
            policy = new InheritPolicy();
            return;
        }

        if (!TryBuildPolicyMap(raw, location, issues, out FrozenDictionary<string, InheritMode> fields, out FrozenDictionary<string, InheritMode> links))
        {
            policy = new InheritPolicy();
            return;
        }

        policy = new InheritPolicy { Fields = fields, Links = links };
    }

    private static void TryBuildReconcilePolicy(
        PolicyYaml? raw,
        string location,
        List<ValidationIssue> issues,
        out ReconcilePolicy policy)
    {
        if (raw is null)
        {
            policy = new ReconcilePolicy();
            return;
        }

        if (!TryBuildPolicyMap(raw, location, issues, out FrozenDictionary<string, ReconcileMode> fields, out FrozenDictionary<string, ReconcileMode> links))
        {
            policy = new ReconcilePolicy();
            return;
        }

        policy = new ReconcilePolicy { Fields = fields, Links = links };
    }

    private static bool TryBuildPolicyMap<TMode>(
        PolicyYaml raw,
        string location,
        List<ValidationIssue> issues,
        out FrozenDictionary<string, TMode> fields,
        out FrozenDictionary<string, TMode> links)
        where TMode : struct, Enum
    {
        if (!TryBuildPolicyEntries(raw.Fields, $"{location}.fields", issues, out fields)
            || !TryBuildPolicyEntries(raw.Links, $"{location}.links", issues, out links))
        {
            fields = FrozenDictionary<string, TMode>.Empty;
            links = FrozenDictionary<string, TMode>.Empty;
            return false;
        }

        return true;
    }

    private static bool TryBuildPolicyEntries<TMode>(
        Dictionary<string, object?>? raw,
        string location,
        List<ValidationIssue> issues,
        out FrozenDictionary<string, TMode> entries)
        where TMode : struct, Enum
    {
        Dictionary<string, TMode> result = new Dictionary<string, TMode>(StringComparer.OrdinalIgnoreCase);
        if (raw is not null)
        {
            foreach (KeyValuePair<string, object?> pair in raw)
            {
                string key = pair.Key.Trim();
                if (key.Length == 0)
                {
                    issues.Add(CreateSchemaIssue(
                        ValidationCodes.InvalidSchema,
                        "Policy keys must not be empty.",
                        location));
                    entries = FrozenDictionary<string, TMode>.Empty;
                    return false;
                }

                if (!TryConvertScalar(pair.Value, out string text)
                    || !Enum.TryParse(text.Trim(), ignoreCase: true, out TMode mode)
                    || !Enum.IsDefined(mode))
                {
                    issues.Add(CreateSchemaIssue(
                        ValidationCodes.InvalidSchema,
                        $"Policy '{key}' must be one of: {string.Join(", ", Enum.GetNames<TMode>())}.",
                        $"{location}.{key}"));
                    entries = FrozenDictionary<string, TMode>.Empty;
                    return false;
                }

                result[key] = mode;
            }
        }

        entries = result.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
        return true;
    }

    /// <summary>
    /// Formats a YAML line number with its optional source path.
    /// </summary>
    /// <param name="sourcePath">The source path, or <see langword="null"/>.</param>
    /// <param name="line">The one-based line number.</param>
    /// <returns>The formatted location.</returns>
    public static string FormatLocation(string? sourcePath, long line) => string.IsNullOrEmpty(sourcePath) ? $"line {line}" : $"{sourcePath}:{line}";

    private static bool TryAddPreset(
        string name,
        string location,
        List<ValidationIssue> issues,
        List<string> result,
        HashSet<string> seen,
        out IReadOnlyList<string> presets)
    {
        string normalized = name.Trim();
        if (normalized.Length == 0)
        {
            issues.Add(CreateSchemaIssue(
                ValidationCodes.InvalidSchema,
                "'presets' entries must not be empty.",
                location));
            presets = [];
            return false;
        }

        if (seen.Add(normalized))
        {
            result.Add(normalized);
        }

        presets = result;
        return true;
    }
}
