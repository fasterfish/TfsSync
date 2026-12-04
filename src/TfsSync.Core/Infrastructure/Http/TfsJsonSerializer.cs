using System.Text.Json;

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

    /// <summary>
    /// Serializes JSON Patch operations into the TFS request body.
    /// </summary>
    /// <param name="operations">The operations to serialize.</param>
    /// <returns>The JSON Patch array.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="operations"/> is <see langword="null"/>.</exception>
    public static string SerializePatch(IReadOnlyList<WorkItemPatchOperation> operations)
    {
        ArgumentNullException.ThrowIfNull(operations);
        List<WorkItemPatchOperation> materialized = [.. operations];
        return JsonSerializer.Serialize(materialized, PatchOptions);
    }
}
