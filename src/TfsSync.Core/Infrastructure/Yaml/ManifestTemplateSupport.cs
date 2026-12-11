using System.Globalization;
using System.Text;

namespace TfsSync.Core.Infrastructure.Yaml;

/// <summary>
/// Builds deterministic local ids so pulled work items can be exported as reusable templates.
/// </summary>
internal static class ManifestTemplateSupport
{
    private const int MaxLength = 48;
    private const string WorkItemTypeField = "System.WorkItemType";
    private const string FallbackPrefix = "item";

    /// <summary>
    /// Maps every work item identifier to a readable, unique, non-numeric local id.
    /// </summary>
    /// <param name="workItems">The work items in export order.</param>
    /// <returns>A map from TFS identifier to local id; collisions gain a deterministic <c>-2</c>, <c>-3</c> suffix.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="workItems"/> is <see langword="null"/>.</exception>
    public static IReadOnlyDictionary<int, string> BuildLocalIds(IReadOnlyList<TfsWorkItem> workItems)
    {
        ArgumentNullException.ThrowIfNull(workItems);

        Dictionary<int, string> ids = new(workItems.Count);
        HashSet<string> used = new(StringComparer.OrdinalIgnoreCase);
        foreach (TfsWorkItem workItem in workItems)
        {
            if (ids.ContainsKey(workItem.Id))
            {
                continue;
            }

            string slug = BuildSlug(workItem);
            string candidate = slug;
            int suffix = 2;
            while (!used.Add(candidate))
            {
                candidate = AppendSuffix(slug, suffix);
                suffix++;
            }

            ids[workItem.Id] = candidate;
        }

        return ids;
    }

    private static string BuildSlug(TfsWorkItem workItem)
    {
        string prefix = Slug(GetField(workItem, WorkItemTypeField));
        if (prefix.Length == 0 || !char.IsAsciiLetter(prefix[0]))
        {
            prefix = FallbackPrefix;
        }

        string title = Slug(GetField(workItem, WorkItemFields.Title));
        return Truncate(title.Length == 0 ? prefix : $"{prefix}-{title}");
    }

    private static string Truncate(string value) =>
        value.Length <= MaxLength ? value : value[..MaxLength].TrimEnd('-');

    private static string AppendSuffix(string slug, int suffix)
    {
        string suffixText = $"-{suffix.ToString(CultureInfo.InvariantCulture)}";
        int available = Math.Max(1, MaxLength - suffixText.Length);
        string stem = slug.Length > available ? slug[..available] : slug;
        return stem.TrimEnd('-') + suffixText;
    }

    private static string Slug(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        StringBuilder builder = new(value.Length);
        bool separator = false;
        foreach (char character in value)
        {
            char lower = char.ToLowerInvariant(character);
            if (char.IsAsciiLetterOrDigit(lower))
            {
                if (separator && builder.Length > 0)
                {
                    builder.Append('-');
                }

                separator = false;
                builder.Append(lower);
            }
            else
            {
                separator = true;
            }
        }

        return builder.ToString();
    }

    private static string? GetField(TfsWorkItem workItem, string name) =>
        workItem.Fields.TryGetValue(name, out string? value) ? value : null;
}
