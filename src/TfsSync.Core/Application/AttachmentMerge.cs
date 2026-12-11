namespace TfsSync.Core.Application;

/// <summary>
/// Merges attachment declarations across preset, defaults, and item layers.
/// </summary>
internal static class AttachmentMerge
{
    /// <summary>
    /// Merges <paramref name="layers"/> in declaration order, keeping later declarations for the
    /// same path and effective file name while preserving the initial position.
    /// </summary>
    /// <param name="layers">The attachment layers, earliest first.</param>
    /// <returns>The merged attachment declarations.</returns>
    public static IReadOnlyList<WorkItemAttachment> Merge(
        IEnumerable<IReadOnlyList<WorkItemAttachment>> layers)
    {
        ArgumentNullException.ThrowIfNull(layers);

        List<WorkItemAttachment> result = [];
        Dictionary<(string Path, string FileName), int> positions = new(new AttachmentKeyComparer());
        foreach (IReadOnlyList<WorkItemAttachment> layer in layers)
        {
            foreach (WorkItemAttachment attachment in layer)
            {
                (string Path, string FileName) key = (attachment.Path.Trim(), attachment.EffectiveFileName.Trim());
                if (positions.TryGetValue(key, out int position))
                {
                    result[position] = attachment;
                }
                else
                {
                    positions[key] = result.Count;
                    result.Add(attachment);
                }
            }
        }

        return result;
    }

    private sealed class AttachmentKeyComparer : IEqualityComparer<(string Path, string FileName)>
    {
        public bool Equals((string Path, string FileName) x, (string Path, string FileName) y) =>
            string.Equals(x.Path, y.Path, StringComparison.OrdinalIgnoreCase)
            && string.Equals(x.FileName, y.FileName, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((string Path, string FileName) obj) =>
            HashCode.Combine(
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Path),
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.FileName));
    }
}
