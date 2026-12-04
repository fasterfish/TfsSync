using System.Text.Json;
using System.Text.Json.Serialization;

namespace TfsSync.Core.Infrastructure.Http;

/// <summary>
/// The shape of a work item returned by the Azure DevOps REST API.
/// </summary>
internal sealed record TfsWorkItemResponse
{
    public int Id { get; init; }

    public int Rev { get; init; }

    public string? Url { get; init; }

    public Dictionary<string, JsonElement>? Fields { get; init; }

    public List<TfsRelationResponse>? Relations { get; init; }
}

/// <summary>
/// The shape of a work item relation returned by the Azure DevOps REST API.
/// </summary>
internal sealed record TfsRelationResponse
{
    public string? Rel { get; init; }

    public string? Url { get; init; }

    public Dictionary<string, JsonElement>? Attributes { get; init; }
}

/// <summary>
/// The shape of an error payload returned by the Azure DevOps REST API.
/// </summary>
internal sealed record TfsErrorResponse
{
    public string? Message { get; init; }

    public int ErrorCode { get; init; }
}

/// <summary>
/// Source-generated JSON metadata for TFS request and response payloads.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(TfsWorkItemResponse))]
[JsonSerializable(typeof(TfsErrorResponse))]
[JsonSerializable(typeof(List<TfsSync.Core.Domain.WorkItemPatchOperation>))]
internal sealed partial class TfsJsonContext : JsonSerializerContext
{
}
