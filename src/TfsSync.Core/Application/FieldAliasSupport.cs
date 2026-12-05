namespace TfsSync.Core.Application;

/// <summary>
/// Merges, normalizes, and validates manifest and preset field aliases.
/// </summary>
internal static class FieldAliasSupport
{
    private static readonly FrozenSet<string> ReservedFields = new[]
    {
        "System.Title",
        "System.Description",
        "System.Tags",
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Merges alias layers in order, comparing keys case-insensitively and letting later layers win.
    /// </summary>
    /// <param name="layers">The alias layers to merge, from lowest to highest precedence.</param>
    /// <returns>A frozen alias map using case-insensitive comparison.</returns>
    public static FrozenDictionary<string, string> Merge(
        IEnumerable<IReadOnlyDictionary<string, string>> layers)
    {
        Dictionary<string, string> merged = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (IReadOnlyDictionary<string, string> layer in layers)
        {
            foreach (KeyValuePair<string, string> pair in layer)
            {
                merged[pair.Key.Trim()] = pair.Value.Trim();
            }
        }

        return merged.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Rewrites field keys so aliases resolve to their target TFS field reference names.
    /// </summary>
    /// <param name="fields">The raw field values.</param>
    /// <param name="aliases">The alias map applied to the fields.</param>
    /// <returns>The field values keyed by canonical reference names.</returns>
    public static FrozenDictionary<string, string> NormalizeFields(
        IReadOnlyDictionary<string, string> fields,
        IReadOnlyDictionary<string, string> aliases)
    {
        Dictionary<string, string> normalized = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, string> pair in fields)
        {
            string key = aliases.TryGetValue(pair.Key, out string? target) ? target : pair.Key;
            normalized[key] = pair.Value;
        }

        return normalized.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Reports aliases that target a field owned by the work item top-level attributes.
    /// </summary>
    /// <param name="location">The issue location prefix.</param>
    /// <param name="aliases">The alias definitions to inspect.</param>
    /// <param name="issues">The issue list that receives validation errors.</param>
    public static void ReportReservedAliases(
        string location,
        IReadOnlyDictionary<string, string> aliases,
        List<ValidationIssue> issues)
    {
        foreach (KeyValuePair<string, string> pair in aliases)
        {
            if (ReservedFields.Contains(pair.Value.Trim()))
            {
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Error,
                    Code = ValidationCodes.ReservedFieldAlias,
                    Message = $"Field alias '{pair.Key}' targets the reserved field '{pair.Value}'; use type, title, descriptionMarkdown, or tags instead.",
                    Location = $"{location}.fieldAliases.{pair.Key}",
                });
            }
        }
    }

    /// <summary>
    /// Reports a fields block that declares a reserved top-level field.
    /// </summary>
    /// <param name="location">The location of the <c>fields</c> block.</param>
    /// <param name="fields">The raw fields declared in one block.</param>
    /// <param name="issues">The issue list that receives validation errors.</param>
    public static void ReportReservedFields(
        string location,
        IReadOnlyDictionary<string, string> fields,
        List<ValidationIssue> issues)
    {
        foreach (string field in fields.Keys)
        {
            string normalized = field.Trim();
            if (!ReservedFields.Contains(normalized))
            {
                continue;
            }

            issues.Add(new ValidationIssue
            {
                Severity = ValidationSeverity.Error,
                Code = ValidationCodes.ReservedField,
                Message = $"The reserved field '{normalized}' must not be declared in fields; "
                    + "use title, descriptionMarkdown/descriptionFile, or tags instead.",
                Location = $"{location}.{normalized}",
            });
        }
    }

    /// <summary>
    /// Reports a fields block that declares both an alias and the alias target reference name.
    /// </summary>
    /// <param name="location">The issue location prefix.</param>
    /// <param name="fields">The raw fields declared in one block.</param>
    /// <param name="aliases">The effective alias map for the block.</param>
    /// <param name="issues">The issue list that receives validation errors.</param>
    public static void ReportCollisions(
        string location,
        IReadOnlyDictionary<string, string> fields,
        IReadOnlyDictionary<string, string> aliases,
        List<ValidationIssue> issues)
    {
        HashSet<string> declared = new HashSet<string>(fields.Keys, StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, string> pair in aliases)
        {
            string alias = pair.Key.Trim();
            string target = pair.Value.Trim();
            if (string.Equals(alias, target, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (declared.Contains(alias) && declared.Contains(target))
            {
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Error,
                    Code = ValidationCodes.FieldAliasCollision,
                    Message = $"Fields declare both alias '{alias}' and its target reference name '{target}'; use one of them.",
                    Location = $"{location}.fields",
                });
            }
        }
    }
}
