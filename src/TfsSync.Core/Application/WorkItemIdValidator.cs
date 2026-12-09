using System.Globalization;

namespace TfsSync.Core.Application;

/// <summary>
/// Validates the TFS and local identifiers declared by manifest work items.
/// </summary>
internal static class WorkItemIdValidator
{
    /// <summary>
    /// Collects and validates the identifiers declared by <paramref name="manifest"/>.
    /// </summary>
    /// <param name="manifest">The manifest whose work item ids are inspected.</param>
    /// <param name="issues">The report collecting every validation issue.</param>
    /// <returns>The canonical local ids declared by the manifest, keyed case-insensitively.</returns>
    internal static Dictionary<string, string> CollectLocalIds(
        ManifestDocument manifest,
        List<ValidationIssue> issues)
    {
        Dictionary<string, string> declared = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        HashSet<int> seenTfsIds = [];

        for (int index = 0; index < manifest.Items.Count; index++)
        {
            WorkItem item = manifest.Items[index];
            string path = $"items[{index}].id";

            if (item.Id.TfsId is { } tfsId && tfsId > 0 && !seenTfsIds.Add(tfsId))
            {
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Error,
                    Code = ValidationCodes.DuplicateWorkItemKey,
                    Message = $"Work item id '{tfsId.ToString(CultureInfo.InvariantCulture)}' is declared more than once.",
                    Location = path,
                });
            }

            if (item.Id.TfsId is <= 0)
            {
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Error,
                    Code = ValidationCodes.InvalidSchema,
                    Message = $"Work item id '{item.Id.TfsId}' must be a positive integer TFS id.",
                    Location = path,
                });
            }

            if (item.Id.LocalId is not { } localId)
            {
                continue;
            }

            string normalized = localId.Trim();
            if (normalized.Length == 0)
            {
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Error,
                    Code = ValidationCodes.InvalidSchema,
                    Message = "A local work item id must not be empty.",
                    Location = path,
                });
                continue;
            }

            if (IsNumeric(normalized))
            {
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Error,
                    Code = ValidationCodes.AmbiguousNumericId,
                    Message = $"Work item id '{localId}' is a quoted numeric string; use an unquoted integer for a TFS id or a non-numeric local id.",
                    Location = path,
                });
            }

            if (!seen.Add(normalized))
            {
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Error,
                    Code = ValidationCodes.DuplicateWorkItemKey,
                    Message = $"Work item id '{normalized}' is declared more than once.",
                    Location = path,
                });
                continue;
            }

            declared.TryAdd(normalized, normalized);
        }

        return declared;
    }

    private static bool IsNumeric(string value)
    {
        int start = value.Length > 0 && value[0] is '+' or '-' ? 1 : 0;
        if (start >= value.Length)
        {
            return false;
        }

        for (int index = start; index < value.Length; index++)
        {
            if (!char.IsAsciiDigit(value[index]))
            {
                return false;
            }
        }

        return true;
    }
}
