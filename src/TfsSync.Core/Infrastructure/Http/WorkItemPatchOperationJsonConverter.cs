using System.Text.Json;
using System.Text.Json.Serialization;
using TfsSync.Core.Domain;

namespace TfsSync.Core.Infrastructure.Http;

/// <summary>
/// Serializes <see cref="WorkItemPatchOperation"/> instances into the JSON Patch shape expected by TFS.
/// </summary>
internal sealed class WorkItemPatchOperationJsonConverter : JsonConverter<WorkItemPatchOperation>
{
    public override WorkItemPatchOperation Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        throw new NotSupportedException("Work item patch operations are write-only.");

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
                writer.WriteEndObject();
                break;
            default:
                throw new InvalidOperationException(
                    $"Work item patch values of type '{value.GetType().FullName}' are not supported.");
        }
    }
}
