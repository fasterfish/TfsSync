using System.Globalization;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;
using YamlDotNet.Serialization;

namespace TfsSync.Core.Infrastructure.Yaml;

/// <summary>
/// Reads a <c>links</c> mapping where each value is a scalar or a sequence of scalars.
/// </summary>
/// <remarks>
/// A plain scalar that parses as an integer is treated as an external work item identifier; every other
/// scalar, including a quoted integer, is treated as a manifest item key.
/// </remarks>
internal sealed class WorkItemLinksYamlConverter : IYamlTypeConverter
{
    /// <inheritdoc />
    public bool Accepts(Type type) => type == typeof(WorkItemLinksYaml);

    /// <inheritdoc />
    public object? ReadYaml(IParser parser, Type type, ObjectDeserializer rootDeserializer)
    {
        WorkItemLinksYaml links = new();
        parser.Consume<MappingStart>();
        while (!parser.TryConsume<MappingEnd>(out _))
        {
            Scalar key = parser.Consume<Scalar>();
            List<WorkItemLinkTargetYaml> targets = [];
            if (parser.TryConsume<SequenceStart>(out _))
            {
                while (!parser.TryConsume<SequenceEnd>(out _))
                {
                    targets.Add(ReadTarget(parser));
                }
            }
            else
            {
                targets.Add(ReadTarget(parser));
            }

            links[key.Value.Trim()] = targets;
        }

        return links;
    }

    /// <inheritdoc />
    public void WriteYaml(IEmitter emitter, object? value, Type type, ObjectSerializer serializer) =>
        throw new NotSupportedException("Work item links are deserialized only.");

    private static WorkItemLinkTargetYaml ReadTarget(IParser parser)
    {
        if (parser.Current is Scalar scalar)
        {
            parser.MoveNext();
            return ParseTarget(scalar);
        }

        parser.SkipThisAndNestedEvents();
        return new WorkItemLinkTargetYaml { IsInvalid = true };
    }

    private static WorkItemLinkTargetYaml ParseTarget(Scalar scalar)
    {
        string value = scalar.Value.Trim();
        if (value.Length == 0)
        {
            return new WorkItemLinkTargetYaml { IsInvalid = true };
        }

        if (scalar.Style == ScalarStyle.Plain
            && int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int id))
        {
            return new WorkItemLinkTargetYaml { Id = id };
        }

        return new WorkItemLinkTargetYaml { Key = value };
    }
}
