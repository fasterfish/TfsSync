namespace TfsSync.Core.Application;

/// <summary>
/// Selects the work item fields that <c>inspect</c> displays or exports.
/// </summary>
/// <remarks>
/// By default, well-known system, audit, and read-only fields are hidden so an exported manifest only
/// contains editable values. An explicit <c>--fields</c> selector replaces that default filter; a
/// server read-only lookup can still remove fields when it is requested.
/// </remarks>
public static class WorkItemFieldSelector
{
    private static readonly FrozenSet<string> DefaultExcludedPatterns = new[]
    {
        "System.Id",
        "System.Rev",
        "System.Watermark",
        "System.CreatedDate",
        "System.CreatedBy",
        "System.ChangedDate",
        "System.ChangedBy",
        "System.AuthorizedDate",
        "System.RevisedDate",
        "System.PersonId",
        "System.CommentCount",
        "System.TeamProject",
        "System.WorkItemType",
        "System.Title",
        "System.Description",
        "System.BoardColumn*",
        "Microsoft.VSTS.Common.StateChangeDate",
        "Microsoft.VSTS.Common.Activated*",
        "Microsoft.VSTS.Common.Closed*",
        "Microsoft.VSTS.Common.Resolved*",
        "WEF_*",
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets the field reference names and trailing-wildcard masks hidden by default.
    /// </summary>
    public static IReadOnlyCollection<string> DefaultExcludedFieldPatterns => DefaultExcludedPatterns;

    /// <summary>
    /// Filters the supplied fields using the requested selectors and exclusion rules.
    /// </summary>
    /// <param name="fields">The field values keyed by reference name.</param>
    /// <param name="selectors">
    /// An optional comma-separated list of exact reference names or trailing-wildcard prefix masks such as
    /// <c>Custom.*</c>. When at least one selector is present, only matching fields are returned.
    /// </param>
    /// <param name="includeSystemFields">
    /// <see langword="true"/> to keep the well-known system and audit fields that are hidden by default.
    /// </param>
    /// <param name="serverReadOnlyFields">
    /// Optional server-reported read-only reference names to remove regardless of the other options.
    /// </param>
    /// <returns>The selected fields keyed by reference name using case-insensitive comparison.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="fields"/> is <see langword="null"/>.</exception>
    public static IReadOnlyDictionary<string, string> Select(
        IReadOnlyDictionary<string, string> fields,
        string? selectors = null,
        bool includeSystemFields = false,
        IReadOnlySet<string>? serverReadOnlyFields = null)
    {
        ArgumentNullException.ThrowIfNull(fields);

        string[] parsedSelectors = ParseSelectors(selectors);
        Dictionary<string, string> selected = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, string> pair in fields)
        {
            if (parsedSelectors.Length > 0)
            {
                if (!MatchesAny(pair.Key, parsedSelectors))
                {
                    continue;
                }
            }
            else if (!includeSystemFields && MatchesAny(pair.Key, DefaultExcludedPatterns))
            {
                continue;
            }

            if (serverReadOnlyFields is not null && ContainsIgnoreCase(serverReadOnlyFields, pair.Key))
            {
                continue;
            }

            selected[pair.Key] = pair.Value;
        }

        return selected.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    private static string[] ParseSelectors(string? selectors) =>
        string.IsNullOrWhiteSpace(selectors)
            ? []
            : selectors.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    private static bool MatchesAny(string fieldName, IEnumerable<string> patterns)
    {
        foreach (string pattern in patterns)
        {
            if (Matches(fieldName, pattern))
            {
                return true;
            }
        }

        return false;
    }

    private static bool Matches(string fieldName, string pattern)
    {
        if (pattern.EndsWith('*'))
        {
            string prefix = pattern[..^1];
            return fieldName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }

        return string.Equals(fieldName, pattern, StringComparison.OrdinalIgnoreCase);
    }

    private static bool ContainsIgnoreCase(IEnumerable<string> values, string value)
    {
        foreach (string candidate in values)
        {
            if (string.Equals(candidate, value, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
