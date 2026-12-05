namespace TfsSync.Core.Application;

/// <summary>
/// Implements the deterministic merge rules shared by presets and manifest items.
/// </summary>
internal static class ValueMerger
{
    /// <summary>
    /// Merges field layers in order. Keys compare case-insensitively, the first-seen spelling
    /// wins, and later layers win on value.
    /// </summary>
    public static FrozenDictionary<string, string> MergeFields(
        IEnumerable<IReadOnlyDictionary<string, string>> layers)
    {
        Dictionary<string, string> merged = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (IReadOnlyDictionary<string, string> layer in layers)
        {
            foreach (KeyValuePair<string, string> pair in layer)
            {
                merged[pair.Key] = pair.Value;
            }
        }

        return merged.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Merges tag layers in order, deduplicating case-insensitively and keeping first-seen casing.
    /// </summary>
    public static IReadOnlyList<string> MergeTags(IEnumerable<IReadOnlyList<string>> layers)
    {
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        List<string> merged = new List<string>();
        foreach (IReadOnlyList<string> layer in layers)
        {
            foreach (string tag in layer)
            {
                if (seen.Add(tag))
                {
                    merged.Add(tag);
                }
            }
        }

        return merged;
    }
}
