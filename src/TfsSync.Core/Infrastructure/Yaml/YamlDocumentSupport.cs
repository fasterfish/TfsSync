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
            return TryAddPresets(scalar, location, issues, result, seen, out presets);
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

            if (!TryAddPresets(name, location, issues, result, seen, out presets))
            {
                return false;
            }
        }

        presets = result;
        return true;
    }

    /// <summary>
    /// Normalizes a <c>tags</c> value into a trimmed, case-insensitively de-duplicated list.
    /// </summary>
    /// <param name="raw">The raw YAML value (scalar or sequence).</param>
    /// <param name="location">The issue location for schema errors.</param>
    /// <param name="issues">The issue list that receives schema errors.</param>
    /// <param name="tags">The normalized tags when the method succeeds.</param>
    /// <returns><see langword="true"/> when the value is valid; otherwise <see langword="false"/>.</returns>
    public static bool TryNormalizeTags(
        object? raw,
        string location,
        List<ValidationIssue> issues,
        out IReadOnlyList<string> tags)
    {
        List<string> result = [];
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (raw is null)
        {
            tags = result;
            return true;
        }

        if (raw is string scalar)
        {
            return TryAddTag(scalar, location, issues, result, seen, out tags);
        }

        if (raw is not IEnumerable sequence)
        {
            issues.Add(CreateSchemaIssue(
                ValidationCodes.InvalidSchema,
                "'tags' must be a string or a sequence of strings.",
                location));
            tags = [];
            return false;
        }

        foreach (object? item in sequence)
        {
            if (!TryConvertScalar(item, out string tag))
            {
                issues.Add(CreateSchemaIssue(
                    ValidationCodes.InvalidSchema,
                    "'tags' entries must be strings.",
                    location));
                tags = [];
                return false;
            }

            if (!TryAddTag(tag, location, issues, result, seen, out tags))
            {
                return false;
            }
        }

        tags = result;
        return true;
    }

    /// <summary>
    /// Builds the immutable field dictionary from raw YAML field values.
    /// </summary>
    /// <param name="raw">The raw field mapping, or <see langword="null"/>.</param>
    /// <param name="location">The issue location for schema errors.</param>
    /// <param name="issues">The issue list that receives schema errors.</param>
    /// <param name="fields">The normalized fields when the method succeeds.</param>
    /// <returns><see langword="true"/> when every field has a valid scalar value; otherwise <see langword="false"/>.</returns>
    public static bool TryBuildFields(
        Dictionary<string, object?>? raw,
        string location,
        List<ValidationIssue> issues,
        out FrozenDictionary<string, string> fields)
    {
        Dictionary<string, string> result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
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
                    fields = FrozenDictionary<string, string>.Empty;
                    return false;
                }

                if (!TryConvertScalar(pair.Value, out string value))
                {
                    issues.Add(CreateSchemaIssue(
                        ValidationCodes.InvalidSchema,
                        $"Field '{key}' must have a scalar value.",
                        $"{location}.{key}"));
                    fields = FrozenDictionary<string, string>.Empty;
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
    /// Builds the normalized preset body shared by preset files, inline presets, and manifest defaults.
    /// </summary>
    /// <param name="model">The raw preset-shaped YAML model.</param>
    /// <param name="location">The parent location used as the prefix for issue locations, or <see langword="null"/>.</param>
    /// <param name="issues">The issue list that receives schema errors.</param>
    /// <param name="body">The normalized body when the method succeeds.</param>
    /// <returns><see langword="true"/> when every preset-body value is valid; otherwise <see langword="false"/>.</returns>
    public static bool TryBuildPresetBody(
        IPresetBodyYaml model,
        string? location,
        List<ValidationIssue> issues,
        [NotNullWhen(true)] out PresetBody? body)
    {
        int issuesBefore = issues.Count;

        TryNormalizePresets(model.Presets, Child(location, "presets"), issues, out IReadOnlyList<string> presets);
        TryNormalizeTags(model.Tags, Child(location, "tags"), issues, out IReadOnlyList<string> tags);
        TryBuildFields(model.Fields, Child(location, "fields"), issues, out FrozenDictionary<string, string> fields);
        TryBuildFieldAliases(model.FieldAliases, Child(location, "fieldAliases"), issues, out FrozenDictionary<string, string> fieldAliases);
        TryBuildLinkAliases(model.LinkAliases, Child(location, "linkAliases"), issues, out FrozenDictionary<string, string> linkAliases);

        if (issues.Count > issuesBefore)
        {
            body = null;
            return false;
        }

        body = new PresetBody
        {
            Presets = presets,
            Type = NormalizeOptionalText(model.Type),
            HtmlProfile = NormalizeOptionalText(model.HtmlProfile),
            Fields = fields,
            FieldAliases = fieldAliases,
            LinkAliases = linkAliases,
            Tags = tags,
        };

        return true;
    }

    /// <summary>
    /// Builds the immutable link dictionary from raw YAML link values.
    /// </summary>
    /// <param name="raw">The raw <c>links</c> mapping, or <see langword="null"/>.</param>
    /// <param name="location">The issue location for schema errors.</param>
    /// <param name="issues">The issue list that receives schema errors.</param>
    /// <param name="links">The normalized links when the method succeeds.</param>
    /// <returns><see langword="true"/> when every link has a non-empty type and scalar targets; otherwise <see langword="false"/>.</returns>
    public static bool TryBuildLinks(
        WorkItemLinksYaml? raw,
        string location,
        List<ValidationIssue> issues,
        out FrozenDictionary<string, IReadOnlyList<WorkItemLinkTarget>> links)
    {
        Dictionary<string, IReadOnlyList<WorkItemLinkTarget>> result = new(StringComparer.OrdinalIgnoreCase);
        if (raw is not null)
        {
            foreach (KeyValuePair<string, List<WorkItemLinkTargetYaml>> pair in raw)
            {
                string relationType = pair.Key.Trim();
                if (relationType.Length == 0)
                {
                    issues.Add(CreateSchemaIssue(
                        ValidationCodes.InvalidSchema,
                        "Link type names must not be empty.",
                        location));
                    links = FrozenDictionary<string, IReadOnlyList<WorkItemLinkTarget>>.Empty;
                    return false;
                }

                List<WorkItemLinkTarget> targets = new(pair.Value.Count);
                foreach (WorkItemLinkTargetYaml target in pair.Value)
                {
                    if (target.IsInvalid)
                    {
                        issues.Add(CreateSchemaIssue(
                            ValidationCodes.InvalidSchema,
                            $"Link '{relationType}' targets must be non-empty scalar work item ids or keys, or sequences of them.",
                            $"{location}.{relationType}"));
                        links = FrozenDictionary<string, IReadOnlyList<WorkItemLinkTarget>>.Empty;
                        return false;
                    }

                    targets.Add(new WorkItemLinkTarget { Key = target.Key, Id = target.Id });
                }

                result[relationType] = targets;
            }
        }

        links = result.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
        return true;
    }

    private static string Child(string? location, string key) =>
        string.IsNullOrEmpty(location) ? key : $"{location}.{key}";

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

    /// <summary>
    /// Formats a YAML line number with its optional source path.
    /// </summary>
    /// <param name="sourcePath">The source path, or <see langword="null"/>.</param>
    /// <param name="line">The one-based line number.</param>
    /// <returns>The formatted location.</returns>
    public static string FormatLocation(string? sourcePath, long line) => string.IsNullOrEmpty(sourcePath) ? $"line {line}" : $"{sourcePath}:{line}";

    private static bool TryAddPresets(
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

    private static bool TryAddTag(
        string tag,
        string location,
        List<ValidationIssue> issues,
        List<string> result,
        HashSet<string> seen,
        out IReadOnlyList<string> tags)
    {
        string normalized = tag.Trim();
        if (normalized.Length == 0)
        {
            issues.Add(CreateSchemaIssue(
                ValidationCodes.InvalidSchema,
                "'tags' entries must not be empty.",
                location));
            tags = [];
            return false;
        }

        if (seen.Add(normalized))
        {
            result.Add(normalized);
        }

        tags = result;
        return true;
    }
}
