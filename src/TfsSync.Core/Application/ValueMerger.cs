namespace TfsSync.Core.Application;

/// <summary>
/// Implements the deterministic merge rules shared by presets and manifest items.
/// </summary>
internal static class ValueMerger
{
    /// <summary>
    /// Merges field layers in order. Keys compare case-insensitively, the first-seen spelling wins,
    /// and later layers win on value. A bare short name such as <c>Discipline</c> is treated as the
    /// same field as the matching dotted reference name (<c>Microsoft.VSTS.Common.Discipline</c>),
    /// keeping the qualified reference name so a single field can never move twice in one payload.
    /// </summary>
    public static FrozenDictionary<string, string> MergeFields(
        IEnumerable<IReadOnlyDictionary<string, string>> layers)
    {
        Dictionary<string, string> merged = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (IReadOnlyDictionary<string, string> layer in layers)
        {
            foreach (KeyValuePair<string, string> pair in layer)
            {
                if (!merged.ContainsKey(pair.Key)
                    && FindShortNameTarget(merged.Keys, pair.Key) is { } equivalent)
                {
                    string qualified = pair.Key.Contains('.') ? pair.Key : equivalent;
                    merged.Remove(equivalent);
                    merged[qualified] = pair.Value;
                    continue;
                }

                merged[pair.Key] = pair.Value;
            }
        }

        return merged.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Finds the already merged key that names the same field as a bare short name, returning
    /// <see langword="null"/> when no key matches or more than one key matches ambiguously.
    /// </summary>
    private static string? FindShortNameTarget(IEnumerable<string> existingKeys, string candidate)
    {
        string? target = null;
        foreach (string existing in existingKeys)
        {
            if (!IsShortNameEquivalent(existing, candidate))
            {
                continue;
            }

            if (target is not null)
            {
                return null;
            }

            target = existing;
        }

        return target;
    }

    private static bool IsShortNameEquivalent(string existing, string candidate)
    {
        if (candidate.IndexOf('.') < 0)
        {
            return IsLeafOf(candidate, existing);
        }

        return existing.IndexOf('.') < 0 && IsLeafOf(existing, candidate);
    }

    private static bool IsLeafOf(string shortName, string referenceName) =>
        referenceName.Length > shortName.Length + 1
            && referenceName[^(shortName.Length + 1)] == '.'
            && referenceName.EndsWith(shortName, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Merges tag layers in order, deduplicating case-insensitively and keeping first-seen casing.
    /// </summary>
    public static IReadOnlyList<string> MergeTags(IEnumerable<IReadOnlyList<string>> layers)
    {
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        List<string> merged = [];
        foreach (IReadOnlyList<string> layer in layers)
        {
            merged.AddRange(layer.Where(seen.Add));
        }

        return merged;
    }
}
