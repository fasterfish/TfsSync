using System.Globalization;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;
using YamlDotNet.Serialization;

namespace TfsSync.Core.Infrastructure.Yaml;

/// <summary>
/// Reads a unified <c>id</c> value while preserving the distinction between an unquoted integer
/// and a quoted or non-numeric string.
/// </summary>
internal sealed class WorkItemIdYamlConverter : IYamlTypeConverter
{
    /// <inheritdoc />
    public bool Accepts(Type type) => type == typeof(WorkItemIdYaml);

    /// <inheritdoc />
    public object? ReadYaml(IParser parser, Type type, ObjectDeserializer rootDeserializer)
    {
        if (!parser.TryConsume<Scalar>(out Scalar? scalar))
        {
            parser.SkipThisAndNestedEvents();
            return new WorkItemIdYaml { IsInvalid = true };
        }

        if (scalar.Style == ScalarStyle.Plain
            && (scalar.Value.Length == 0
                || string.Equals(scalar.Value, "null", StringComparison.OrdinalIgnoreCase)
                || string.Equals(scalar.Value, "~", StringComparison.Ordinal)))
        {
            return new WorkItemIdYaml();
        }

        string value = scalar.Value.Trim();
        if (value.Length == 0)
        {
            return new WorkItemIdYaml { IsInvalid = true };
        }

        if (scalar.Style == ScalarStyle.Plain && IsIntegerLiteral(value))
        {
            return int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int id)
                ? new WorkItemIdYaml { TfsId = id }
                : new WorkItemIdYaml { IsInvalid = true };
        }

        return new WorkItemIdYaml { LocalId = value };
    }

    private static bool IsIntegerLiteral(string value)
    {
        int start = value.Length > 0 && value[0] is '+' or '-' ? 1 : 0;
        if (start >= value.Length)
        {
            return false;
        }

        for (int index = start; index < value.Length; index++)
        {
            if (!char.IsAsciiDigit(value[index]))
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc />
    public void WriteYaml(IEmitter emitter, object? value, Type type, ObjectSerializer serializer) =>
        throw new NotSupportedException("Work item ids are deserialized only.");
}
