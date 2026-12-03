using System.Text.Json;
using TfsSync.Core.Domain;

namespace TfsSync.Core.Infrastructure.Http;

/// <summary>
/// Serializes JSON Patch payloads with the source-generated metadata and the TFS-specific operation converter.
/// </summary>
internal static class TfsJsonSerializer
{
    private static readonly JsonSerializerOptions PatchOptions = new()
    {
        TypeInfoResolver = TfsJsonContext.Default,
        Converters = { new WorkItemPatchOperationJsonConverter() },
    };

    public static string SerializePatch(IReadOnlyList<WorkItemPatchOperation> operations)
    {
        ArgumentNullException.ThrowIfNull(operations);
        List<WorkItemPatchOperation> materialized = [.. operations];
        return JsonSerializer.Serialize(materialized, PatchOptions);
    }
}
