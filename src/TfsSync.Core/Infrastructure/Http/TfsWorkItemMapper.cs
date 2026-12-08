using System.Globalization;
using System.Text.Json;

namespace TfsSync.Core.Infrastructure.Http;

/// <summary>
/// Maps API response DTOs to immutable domain records.
/// </summary>
internal static class TfsWorkItemMapper
{
    /// <summary>
    /// Maps a deserialized API response to the immutable <see cref="TfsWorkItem"/> model.
    /// </summary>
    /// <param name="response">The API response payload.</param>
    /// <returns>The mapped work item.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="response"/> is <see langword="null"/>.</exception>
    public static TfsWorkItem Map(TfsWorkItemResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);

        return new TfsWorkItem
        {
            Id = response.Id,
            Rev = response.Rev,
            Url = ToUri(response.Url),
            Fields = ToValues(response.Fields),
            Relations = response.Relations is null
                ? []
                : [.. response.Relations.Select((relation, index) => MapRelation(relation, index))],
        };
    }

    private static TfsWorkItemRelation MapRelation(TfsRelationResponse relation, int index) =>
        new()
        {
            Index = index,
            Rel = relation.Rel?.Trim() ?? string.Empty,
            Url = ToUri(relation.Url),
            TargetId = ParseTargetId(relation.Url),
            Attributes = ToValues(relation.Attributes),
        };

    private static int? ParseTargetId(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri))
        {
            return null;
        }

        string path = uri.AbsolutePath.TrimEnd('/');
        int separator = path.LastIndexOf('/');
        return separator >= 0
            && int.TryParse(path.AsSpan(separator + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int targetId)
                ? targetId
                : null;
    }

    private static FrozenDictionary<string, string> ToValues(Dictionary<string, JsonElement>? values)
    {
        if (values is null || values.Count == 0)
        {
            return FrozenDictionary<string, string>.Empty;
        }

        Dictionary<string, string> result = new Dictionary<string, string>(values.Count, StringComparer.OrdinalIgnoreCase);
        foreach ((string key, JsonElement value) in values)
        {
            result[key] = ToText(value);
        }

        return result.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    private static string ToText(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString() ?? string.Empty,
        JsonValueKind.Null or JsonValueKind.Undefined => string.Empty,
        JsonValueKind.Object => ToObjectText(value),
        _ => value.GetRawText(),
    };

    // Identity fields such as System.AssignedTo and arbitrary user fields arrive as objects; render
    // them as "DisplayName <uniqueName>" so client-side diffing sees one canonical identity format.
    private static string ToObjectText(JsonElement value)
    {
        string? displayName = ReadStringProperty(value, "displayName");
        string? uniqueName = ReadStringProperty(value, "uniqueName");

        if (string.IsNullOrEmpty(displayName))
        {
            return string.IsNullOrEmpty(uniqueName) ? value.GetRawText() : uniqueName;
        }

        return string.IsNullOrEmpty(uniqueName) ? displayName : $"{displayName} <{uniqueName}>";
    }

    private static string? ReadStringProperty(JsonElement value, string propertyName) =>
        value.TryGetProperty(propertyName, out JsonElement property)
        && property.ValueKind == JsonValueKind.String
            ? property.GetString()
            : null;

    private static Uri? ToUri(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out Uri? uri) ? uri : null;
}
