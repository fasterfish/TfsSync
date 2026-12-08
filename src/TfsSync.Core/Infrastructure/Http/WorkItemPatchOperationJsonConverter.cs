using System.Text.Json;
using System.Text.Json.Serialization;

namespace TfsSync.Core.Infrastructure.Http;

/// <summary>
/// Serializes <see cref="WorkItemPatchOperation"/> instances into the JSON Patch shape expected by TFS.
/// </summary>
internal sealed class WorkItemPatchOperationJsonConverter : JsonConverter<WorkItemPatchOperation>
{
    /// <summary>
    /// Rejects deserialization; patch operations are produced by the planner and written to TFS only.
    /// </summary>
    /// <param name="reader">The JSON reader.</param>
    /// <param name="typeToConvert">The target type.</param>
    /// <param name="options">The serializer options.</param>
    /// <returns>This method never returns.</returns>
    /// <exception cref="NotSupportedException">Always thrown.</exception>
    public override WorkItemPatchOperation Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        throw new NotSupportedException("Work item patch operations are write-only.");

    /// <summary>
    /// Writes a patch operation using the <c>op</c>, <c>path</c>, and <c>value</c> shape expected by TFS.
    /// </summary>
    /// <param name="writer">The JSON writer.</param>
    /// <param name="value">The operation to write.</param>
    /// <param name="options">The serializer options.</param>
    public override void Write(Utf8JsonWriter writer, WorkItemPatchOperation value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(value);

        writer.WriteStartObject();
        writer.WriteString("op", ToOperationName(value.Kind));
        writer.WriteString("path", value.Path);

        if (value.Kind != PatchOperationKind.Remove)
        {
            writer.WritePropertyName("value");
            WriteValue(writer, value.Value);
        }

        writer.WriteEndObject();
    }

    private static string ToOperationName(PatchOperationKind kind) => kind switch
    {
        PatchOperationKind.Add => "add",
        PatchOperationKind.Replace => "replace",
        PatchOperationKind.Remove => "remove",
        PatchOperationKind.Test => "test",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown patch operation kind."),
    };

    private static void WriteValue(Utf8JsonWriter writer, object? value)
    {
        switch (value)
        {
            case null:
                writer.WriteNullValue();
                break;
            case string text:
                writer.WriteStringValue(text);
                break;
            case WorkItemRelationReference relation:
                writer.WriteStartObject();
                writer.WriteString("rel", relation.Rel);
                writer.WriteString("url", relation.Url.AbsoluteUri);
                if (!string.IsNullOrEmpty(relation.Comment))
                {
                    writer.WritePropertyName("attributes");
                    writer.WriteStartObject();
                    writer.WriteString("comment", relation.Comment);
                    writer.WriteEndObject();
                }

                writer.WriteEndObject();
                break;
            default:
                throw new InvalidOperationException(
                    $"Work item patch values of type '{value.GetType().FullName}' are not supported.");
        }
    }
}
