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
/// The request payload for the <c>workitemsbatch</c> endpoint.
/// </summary>
internal sealed record TfsWorkItemsBatchRequest(
    IReadOnlyList<int> Ids,
    [property: JsonPropertyName("$expand")] string Expand = "relations");

/// <summary>
/// The shape of a <c>workitemsbatch</c> response returned by the Azure DevOps REST API.
/// </summary>
internal sealed record TfsWorkItemsBatchResponse(int Count, List<TfsWorkItemResponse>? Value);

/// <summary>
/// The request payload for the <c>wiql</c> endpoint.
/// </summary>
internal sealed record TfsWiqlRequest(string Query);

/// <summary>
/// The shape of one work item reference in a WIQL response.
/// </summary>
internal sealed record TfsWiqlWorkItemReference(int Id);

/// <summary>
/// The shape of one work item relation in a WIQL response.
/// </summary>
internal sealed record TfsWiqlRelationReference(
    TfsWiqlWorkItemReference? Source,
    TfsWiqlWorkItemReference? Target);

/// <summary>
/// The shape of a <c>wiql</c> response returned by the Azure DevOps REST API.
/// </summary>
internal sealed record TfsWiqlResponse(
    List<TfsWiqlWorkItemReference>? WorkItems,
    List<TfsWiqlRelationReference>? WorkItemRelations);

/// <summary>
/// The shape of an attachment upload response returned by the Azure DevOps REST API.
/// </summary>
internal sealed record TfsAttachmentResponse(Guid Id, string? Url);

/// <summary>
/// Source-generated JSON metadata for TFS request and response payloads.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(TfsWorkItemResponse))]
[JsonSerializable(typeof(TfsErrorResponse))]
[JsonSerializable(typeof(TfsWorkItemFieldsResponse))]
[JsonSerializable(typeof(TfsWorkItemsBatchRequest))]
[JsonSerializable(typeof(TfsWorkItemsBatchResponse))]
[JsonSerializable(typeof(TfsWiqlRequest))]
[JsonSerializable(typeof(TfsWiqlResponse))]
[JsonSerializable(typeof(TfsAttachmentResponse))]
[JsonSerializable(typeof(List<TfsSync.Core.Domain.WorkItemPatchOperation>))]
internal sealed partial class TfsJsonContext : JsonSerializerContext;
