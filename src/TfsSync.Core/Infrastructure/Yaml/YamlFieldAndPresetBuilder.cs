using System.Collections;
using System.Diagnostics.CodeAnalysis;

namespace TfsSync.Core.Infrastructure.Yaml;

/// <summary>
/// Builds immutable preset, field, and alias collections from raw YAML values.
/// </summary>
internal static class YamlFieldAndPresetBuilder
{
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
            issues.Add(YamlDocumentSupport.CreateSchemaIssue(
                ValidationCodes.InvalidSchema,
                "'presets' must be a preset name or a sequence of preset names.",
                location));
            presets = [];
            return false;
        }

        foreach (object? item in sequence)
        {
            if (!YamlDocumentSupport.TryConvertScalar(item, out string name))
            {
                issues.Add(YamlDocumentSupport.CreateSchemaIssue(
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
                    issues.Add(YamlDocumentSupport.CreateSchemaIssue(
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
                issues.Add(YamlDocumentSupport.CreateSchemaIssue(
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
                if (!YamlDocumentSupport.TryConvertScalar(item, out string tag))
                {
                    issues.Add(YamlDocumentSupport.CreateSchemaIssue(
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

        if (!YamlDocumentSupport.TryConvertScalar(raw, out string text))
        {
            issues.Add(YamlDocumentSupport.CreateSchemaIssue(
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
                    issues.Add(YamlDocumentSupport.CreateSchemaIssue(
                        ValidationCodes.InvalidSchema,
                        $"{label} names must not be empty.",
                        location));
                    aliases = FrozenDictionary<string, string>.Empty;
                    return false;
                }

                if (!YamlDocumentSupport.TryConvertScalar(pair.Value, out string target) || target.Trim().Length == 0)
                {
                    issues.Add(YamlDocumentSupport.CreateSchemaIssue(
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
            issues.Add(YamlDocumentSupport.CreateSchemaIssue(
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
