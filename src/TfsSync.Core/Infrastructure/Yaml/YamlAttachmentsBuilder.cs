using System.Collections;
using System.Diagnostics.CodeAnalysis;

namespace TfsSync.Core.Infrastructure.Yaml;

/// <summary>
/// Builds immutable attachment declarations from raw YAML values.
/// </summary>
internal static class YamlAttachmentsBuilder
{
    private static readonly string[] AllowedKeys = ["path", "name", "comment"];

    /// <summary>
    /// Normalizes the <c>attachments</c> value into a list of attachment declarations.
    /// </summary>
    /// <param name="raw">The raw YAML value, or <see langword="null"/> when the key is omitted.</param>
    /// <param name="location">The issue location for schema errors.</param>
    /// <param name="issues">The issue list that receives schema errors.</param>
    /// <param name="attachments">The normalized attachments when the method succeeds.</param>
    /// <returns><see langword="true"/> when the value is valid; otherwise <see langword="false"/>.</returns>
    public static bool TryBuildAttachments(
        object? raw,
        string location,
        List<ValidationIssue> issues,
        out IReadOnlyList<WorkItemAttachment> attachments)
    {
        List<WorkItemAttachment> result = [];
        if (raw is null)
        {
            attachments = result;
            return true;
        }

        if (raw is not IEnumerable sequence || raw is string || raw is IDictionary)
        {
            issues.Add(YamlDocumentSupport.CreateSchemaIssue(
                ValidationCodes.InvalidSchema,
                "'attachments' must be a sequence of file paths or attachment mappings.",
                location));
            attachments = [];
            return false;
        }

        int index = 0;
        foreach (object? item in sequence)
        {
            if (!TryBuildAttachment(item, $"{location}[{index}]", issues, out WorkItemAttachment? attachment))
            {
                attachments = [];
                return false;
            }

            result.Add(attachment);
            index++;
        }

        attachments = result;
        return true;
    }

    private static bool TryBuildAttachment(
        object? item,
        string location,
        List<ValidationIssue> issues,
        [NotNullWhen(true)] out WorkItemAttachment? attachment)
    {
        if (YamlDocumentSupport.TryConvertScalar(item, out string scalar))
        {
            string path = scalar.Trim();
            if (path.Length == 0)
            {
                issues.Add(YamlDocumentSupport.CreateSchemaIssue(
                    ValidationCodes.InvalidSchema,
                    "Attachment paths must not be empty.",
                    location));
                attachment = null;
                return false;
            }

            attachment = new WorkItemAttachment { Path = path };
            return true;
        }

        if (item is not IDictionary mapping)
        {
            issues.Add(YamlDocumentSupport.CreateSchemaIssue(
                ValidationCodes.InvalidSchema,
                "An attachment must be a file path or a mapping with a 'path' key.",
                location));
            attachment = null;
            return false;
        }

        string? pathValue = null;
        string? name = null;
        string? comment = null;
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (DictionaryEntry entry in mapping)
        {
            if (!YamlDocumentSupport.TryConvertScalar(entry.Key, out string rawKey))
            {
                issues.Add(YamlDocumentSupport.CreateSchemaIssue(
                    ValidationCodes.InvalidSchema,
                    "Attachment property names must be strings.",
                    location));
                attachment = null;
                return false;
            }

            string key = rawKey.Trim();
            if (!AllowedKeys.Contains(key, StringComparer.OrdinalIgnoreCase) || !seen.Add(key))
            {
                issues.Add(YamlDocumentSupport.CreateSchemaIssue(
                    ValidationCodes.InvalidSchema,
                    $"Attachment property '{key}' is not supported; use 'path', 'name', or 'comment'.",
                    $"{location}.{key}"));
                attachment = null;
                return false;
            }

            if (!YamlDocumentSupport.TryConvertScalar(entry.Value, out string value))
            {
                issues.Add(YamlDocumentSupport.CreateSchemaIssue(
                    ValidationCodes.InvalidSchema,
                    $"Attachment property '{key}' must have a scalar value.",
                    $"{location}.{key}"));
                attachment = null;
                return false;
            }

            switch (key.ToLowerInvariant())
            {
                case "path":
                    pathValue = value.Trim();
                    break;
                case "name":
                    name = value.Trim();
                    break;
                default:
                    comment = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
                    break;
            }
        }

        if (string.IsNullOrEmpty(pathValue))
        {
            issues.Add(YamlDocumentSupport.CreateSchemaIssue(
                ValidationCodes.InvalidSchema,
                "An attachment mapping must declare a non-empty 'path'.",
                $"{location}.path"));
            attachment = null;
            return false;
        }

        if (name is not null && (name.Length == 0 || name.Contains('/') || name.Contains('\\')))
        {
            issues.Add(YamlDocumentSupport.CreateSchemaIssue(
                ValidationCodes.InvalidSchema,
                "Attachment 'name' must be a simple file name without directory separators.",
                $"{location}.name"));
            attachment = null;
            return false;
        }

        attachment = new WorkItemAttachment
        {
            Path = pathValue,
            Name = name,
            Comment = comment,
        };
        return true;
    }
}
