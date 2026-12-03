using System.Collections;
using System.Collections.Frozen;
using System.Globalization;
using TfsSync.Core.Domain;
using YamlDotNet.Core;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace TfsSync.Core.Infrastructure.Yaml;

internal static class YamlDocumentSupport
{
    public static IDeserializer CreateDeserializer()
    {
        return new DeserializerBuilder()
            .WithNamingConvention(CamelCaseNamingConvention.Instance)
            .WithDuplicateKeyChecking()
            .Build();
    }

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

    public static string? NormalizeOptionalText(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    public static string? NormalizeDescription(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    public static string CombineLocation(string? sourcePath, string path)
    {
        return sourcePath is null ? path : $"{sourcePath}:{path}";
    }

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

    public static bool TryNormalizeExtends(
        object? raw,
        string location,
        List<ValidationIssue> issues,
        out IReadOnlyList<string> extends)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (raw is null)
        {
            extends = result;
            return true;
        }

        if (raw is string scalar)
        {
            return TryAddExtends(scalar, location, issues, result, seen, out extends);
        }

        if (raw is not IEnumerable sequence)
        {
            issues.Add(CreateSchemaIssue(
                ValidationCodes.InvalidSchema,
                "'extends' must be a preset name or a sequence of preset names.",
                location));
            extends = [];
            return false;
        }

        foreach (object? item in sequence)
        {
            if (!TryConvertScalar(item, out string name))
            {
                issues.Add(CreateSchemaIssue(
                    ValidationCodes.InvalidSchema,
                    "'extends' entries must be strings.",
                    location));
                extends = [];
                return false;
            }

            if (!TryAddExtends(name, location, issues, result, seen, out extends))
            {
                return false;
            }
        }

        extends = result;
        return true;
    }

    public static bool TryNormalizeTags(
        object? raw,
        string location,
        List<ValidationIssue> issues,
        out IReadOnlyList<string> tags)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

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

    public static bool TryBuildFields(
        Dictionary<string, object?>? raw,
        string location,
        List<ValidationIssue> issues,
        out FrozenDictionary<string, string> fields)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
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

    public static string FormatLocation(string? sourcePath, long line)
    {
        return string.IsNullOrEmpty(sourcePath) ? $"line {line}" : $"{sourcePath}:{line}";
    }

    private static bool TryAddExtends(
        string name,
        string location,
        List<ValidationIssue> issues,
        List<string> result,
        HashSet<string> seen,
        out IReadOnlyList<string> extends)
    {
        string normalized = name.Trim();
        if (normalized.Length == 0)
        {
            issues.Add(CreateSchemaIssue(
                ValidationCodes.InvalidSchema,
                "'extends' entries must not be empty.",
                location));
            extends = [];
            return false;
        }

        if (seen.Add(normalized))
        {
            result.Add(normalized);
        }

        extends = result;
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
