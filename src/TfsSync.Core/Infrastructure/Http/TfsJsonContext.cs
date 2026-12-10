using System.Text.Json;
using System.Text.Json.Serialization;

namespace TfsSync.Core.Infrastructure.Http;

/// <summary>
/// The shape of a work item returned by the Azure DevOps REST API.
/// </summary>
internal sealed record TfsWorkItemResponse(
    int Id,
    int Rev,
    string? Url,
    Dictionary<string, JsonElement>? Fields,
    List<TfsRelationResponse>? Relations);

/// <summary>
/// The shape of a work item relation returned by the Azure DevOps REST API.
/// </summary>
internal sealed record TfsRelationResponse(string? Rel, string? Url, Dictionary<string, JsonElement>? Attributes);

/// <summary>
/// The shape of an error payload returned by the Azure DevOps REST API.
/// </summary>
internal sealed record TfsErrorResponse(string? Message, int ErrorCode);

/// <summary>
/// The shape of one work item field returned by the Azure DevOps REST API.
/// </summary>
internal sealed record TfsWorkItemFieldResponse(string? ReferenceName, bool ReadOnly);

/// <summary>
/// The shape of a work item field collection returned by the Azure DevOps REST API.
/// </summary>
internal sealed record TfsWorkItemFieldsResponse(int Count, List<TfsWorkItemFieldResponse>? Value);

/// <summary>
/// Source-generated JSON metadata for TFS request and response payloads.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(TfsWorkItemResponse))]
[JsonSerializable(typeof(TfsErrorResponse))]
[JsonSerializable(typeof(TfsWorkItemFieldsResponse))]
[JsonSerializable(typeof(List<TfsSync.Core.Domain.WorkItemPatchOperation>))]
internal sealed partial class TfsJsonContext : JsonSerializerContext;
