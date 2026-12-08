namespace TfsSync.Core.Application;

/// <summary>
/// Merges, normalizes, and validates manifest and preset field aliases.
/// </summary>
internal static class FieldAliasSupport
{
    private static readonly FrozenSet<string> ReservedFields = new[]
    {
        WorkItemFields.Title,
        WorkItemFields.Description,
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    private static readonly FrozenDictionary<string, string> BuiltIns =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Tags"] = WorkItemFields.Tags,
        }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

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
    /// Merges the built-in aliases with the supplied layers, letting later layers win.
    /// </summary>
    /// <param name="layers">The alias layers to merge above the built-ins, from lowest to highest precedence.</param>
    /// <returns>A frozen alias map containing the built-ins and the supplied layers.</returns>
    public static FrozenDictionary<string, string> MergeWithBuiltIns(
        IEnumerable<IReadOnlyDictionary<string, string>> layers) =>
        Merge([BuiltIns, .. layers]);

    /// <summary>
    /// Rewrites field keys so aliases and the short <c>Tags</c> alias resolve to their target TFS field reference names.
    /// </summary>
    /// <param name="fields">The raw field values.</param>
    /// <param name="aliases">The alias map applied to the fields.</param>
    /// <returns>The field values keyed by canonical reference names.</returns>
    public static FrozenDictionary<string, FieldValue> NormalizeFields(
        IReadOnlyDictionary<string, FieldValue> fields,
        IReadOnlyDictionary<string, string> aliases)
    {
        Dictionary<string, FieldValue> normalized = new Dictionary<string, FieldValue>(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, FieldValue> pair in fields)
        {
            normalized[ResolveKey(pair.Key, aliases)] = pair.Value;
        }

        return normalized.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Rewrites policy field keys so aliases resolve to their target TFS field reference names.
    /// </summary>
    /// <typeparam name="TMode">The policy value type.</typeparam>
    /// <param name="policies">The raw policy entries.</param>
    /// <param name="aliases">The alias map applied to the policy keys.</param>
    /// <returns>The policy entries keyed by canonical reference names.</returns>
    public static FrozenDictionary<string, TMode> NormalizePolicyFields<TMode>(
        IReadOnlyDictionary<string, TMode> policies,
        IReadOnlyDictionary<string, string> aliases)
    {
        Dictionary<string, TMode> normalized = new Dictionary<string, TMode>(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, TMode> pair in policies)
        {
            normalized[ResolveKey(pair.Key, aliases)] = pair.Value;
        }

        return normalized.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Gets a value indicating whether a canonical field name is a collection field.
    /// </summary>
    /// <param name="field">The canonical field reference name.</param>
    /// <returns><see langword="true"/> for <c>System.Tags</c>.</returns>
    public static bool IsCollectionField(string field) =>
        string.Equals(field, WorkItemFields.Tags, StringComparison.OrdinalIgnoreCase);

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
                    Message = $"Field alias '{pair.Key}' targets the reserved field '{pair.Value}'; use title or description instead.",
                    Location = $"{location}.fieldAliases.{pair.Key}",
                });
            }
        }
    }

    /// <summary>
    /// Reports a fields block that declares a field owned by a top-level attribute.
    /// </summary>
    /// <param name="location">The location of the <c>fields</c> block.</param>
    /// <param name="fields">The raw fields declared in one block.</param>
    /// <param name="issues">The issue list that receives validation errors.</param>
    public static void ReportReservedFields(
        string location,
        IReadOnlyDictionary<string, FieldValue> fields,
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
                Message = $"The field '{normalized}' conflicts with the top-level title/description attribute; "
                    + "use title or description/descriptionFile instead.",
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
        IReadOnlyDictionary<string, FieldValue> fields,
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

    private static string ResolveKey(string key, IReadOnlyDictionary<string, string> aliases)
    {
        string trimmed = key.Trim();
        return aliases.TryGetValue(trimmed, out string? target) ? target.Trim() : trimmed;
    }
}
