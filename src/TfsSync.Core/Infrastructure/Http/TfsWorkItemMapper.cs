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
                : [.. response.Relations.Select(MapRelation)],
        };
    }

    private static TfsWorkItemRelation MapRelation(TfsRelationResponse relation) =>
        new()
        {
            Rel = relation.Rel ?? string.Empty,
            Url = ToUri(relation.Url),
            Attributes = ToValues(relation.Attributes),
        };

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
        _ => value.GetRawText(),
    };

    private static Uri? ToUri(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out Uri? uri) ? uri : null;
}
