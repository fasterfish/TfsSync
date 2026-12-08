namespace TfsSync.Core.Application;

/// <summary>
/// Merges, resolves, and validates manifest and preset work item link aliases.
/// </summary>
internal static class LinkAliasSupport
{
    /// <summary>
    /// The canonical key used for the scalar hierarchy link inside a <c>links</c> dictionary.
    /// </summary>
    public const string ParentKey = "parent";

    private static readonly FrozenDictionary<string, string> BuiltIns =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["predecessor"] = "System.LinkTypes.Dependency-Reverse",
            ["successor"] = "System.LinkTypes.Dependency-Forward",
            ["related"] = "System.LinkTypes.Related",
            ["child"] = "System.LinkTypes.Hierarchy-Forward",
            ["duplicate"] = "System.LinkTypes.Duplicate-Forward",
            ["duplicateOf"] = "System.LinkTypes.Duplicate-Reverse",
            ["testedBy"] = "Microsoft.VSTS.Common.TestedBy-Forward",
            ["tests"] = "Microsoft.VSTS.Common.TestedBy-Reverse",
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
    /// Gets a value indicating whether <paramref name="value"/> identifies the scalar parent link.
    /// </summary>
    /// <param name="value">The link alias or reference name to inspect.</param>
    /// <returns><see langword="true"/> for <c>parent</c> and the hierarchy-reverse reference name.</returns>
    public static bool IsReserved(string value)
    {
        string trimmed = value.Trim();
        return string.Equals(trimmed, ParentKey, StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, WorkItemFields.ParentRelation, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Resolves a link type alias or reference name to its canonical TFS relation reference name.
    /// </summary>
    /// <param name="linkType">The alias or reference name declared in a <c>links</c> block.</param>
    /// <param name="aliases">The effective alias map for the item.</param>
    /// <returns>
    /// The mapped relation reference name, the trimmed declaration when it already contains a dot, or
    /// <see langword="null"/> when the value cannot be resolved.
    /// </returns>
    public static string? Resolve(string linkType, IReadOnlyDictionary<string, string> aliases)
    {
        string trimmed = linkType.Trim();
        if (aliases.TryGetValue(trimmed, out string? relationType))
        {
            return relationType;
        }

        return trimmed.Contains('.') ? trimmed : null;
    }

    /// <summary>
    /// Resolves a link type declaration to the canonical key used while merging.
    /// </summary>
    /// <param name="linkType">The alias or reference name declared in a <c>links</c> block.</param>
    /// <param name="aliases">The effective alias map for the item.</param>
    /// <returns>
    /// <see cref="ParentKey"/> for the reserved hierarchy link, the mapped relation reference name,
    /// the trimmed declaration when it already contains a dot, or <see langword="null"/>.
    /// </returns>
    public static string? ResolveCanonical(string linkType, IReadOnlyDictionary<string, string> aliases)
    {
        if (IsReserved(linkType))
        {
            return ParentKey;
        }

        return Resolve(linkType, aliases);
    }

    /// <summary>
    /// Rewrites policy link keys so aliases resolve to canonical link types.
    /// </summary>
    /// <typeparam name="TMode">The policy value type.</typeparam>
    /// <param name="policies">The raw policy entries.</param>
    /// <param name="aliases">The effective alias map for the declaring template.</param>
    /// <returns>The policy entries keyed by canonical link type.</returns>
    public static FrozenDictionary<string, TMode> NormalizePolicyLinks<TMode>(
        IReadOnlyDictionary<string, TMode> policies,
        IReadOnlyDictionary<string, string> aliases)
    {
        Dictionary<string, TMode> normalized = new Dictionary<string, TMode>(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, TMode> pair in policies)
        {
            string key = pair.Key.Trim();
            if (string.Equals(key, InheritPolicy.DefaultLinkKey, StringComparison.OrdinalIgnoreCase)
                || string.Equals(key, ReconcilePolicy.DefaultLinkKey, StringComparison.OrdinalIgnoreCase))
            {
                normalized[InheritPolicy.DefaultLinkKey] = pair.Value;
                continue;
            }

            normalized[ResolveCanonical(key, aliases) ?? key] = pair.Value;
        }

        return normalized.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Reports aliases that use the reserved parent link type as their name or target.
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
            string alias = pair.Key.Trim();
            string target = pair.Value.Trim();
            string? reserved = null;
            if (IsReserved(alias))
            {
                reserved = alias;
            }
            else if (IsReserved(target))
            {
                reserved = target;
            }

            if (reserved is null)
            {
                continue;
            }

            issues.Add(new ValidationIssue
            {
                Severity = ValidationSeverity.Error,
                Code = ValidationCodes.InvalidSchema,
                Message = $"Link alias '{alias}' maps to the reserved hierarchy link type '{reserved}'; declare parent links with links.parent instead.",
                Location = $"{location}.linkAliases.{alias}",
            });
        }
    }

    /// <summary>
    /// Reports a <c>links</c> block that declares both an alias and the alias target reference name.
    /// </summary>
    /// <param name="location">The issue location prefix.</param>
    /// <param name="linkTypes">The link type keys declared in one block.</param>
    /// <param name="aliases">The effective alias map for the block.</param>
    /// <param name="issues">The issue list that receives validation errors.</param>
    public static void ReportCollisions(
        string location,
        IEnumerable<string> linkTypes,
        IReadOnlyDictionary<string, string> aliases,
        List<ValidationIssue> issues)
    {
        HashSet<string> declared = new HashSet<string>(
            linkTypes.Select(static linkType => linkType.Trim()),
            StringComparer.OrdinalIgnoreCase);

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
                    Code = ValidationCodes.LinkAliasCollision,
                    Message = $"Links declare both alias '{alias}' and its target reference name '{target}'; use one of them.",
                    Location = $"{location}.links",
                });
            }
        }
    }
}
