using System.Globalization;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;
using YamlDotNet.Serialization;

namespace TfsSync.Core.Infrastructure.Yaml;

/// <summary>
/// Reads a <c>links</c> mapping whose values are scalars, sequences, or <c>{ target, comment }</c> mappings.
/// </summary>
/// <remarks>
/// A plain scalar that parses as an integer is treated as an external work item identifier; every other
/// scalar, including a quoted integer, is treated as a local manifest id.
/// </remarks>
internal sealed class WorkItemLinksYamlConverter : IYamlTypeConverter
{
    /// <inheritdoc />
    public bool Accepts(Type type) => type == typeof(WorkItemLinksYaml);

    /// <inheritdoc />
    public object? ReadYaml(IParser parser, Type type, ObjectDeserializer rootDeserializer)
    {
        // `links:` may be omitted, empty, or explicitly null; all mean "no links".
        if (parser.TryConsume<Scalar>(out Scalar? empty))
        {
            if (empty.Style == ScalarStyle.Plain
                && (empty.Value.Length == 0
                    || string.Equals(empty.Value, "null", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(empty.Value, "~", StringComparison.Ordinal)))
            {
                return new WorkItemLinksYaml();
            }

            throw new YamlException(
                empty.Start,
                empty.End,
                "'links' must be a mapping of link types to targets.");
        }

        WorkItemLinksYaml links = new();
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        parser.Consume<MappingStart>();
        while (!parser.TryConsume<MappingEnd>(out _))
        {
            Scalar key = parser.Consume<Scalar>();
            string trimmedKey = key.Value.Trim();
            if (!seen.Add(trimmedKey))
            {
                throw new YamlException(
                    key.Start,
                    key.End,
                    $"Duplicate key '{trimmedKey}' in links.");
            }

            bool isParent = string.Equals(trimmedKey, "parent", StringComparison.OrdinalIgnoreCase)
                || string.Equals(trimmedKey, "System.LinkTypes.Hierarchy-Reverse", StringComparison.OrdinalIgnoreCase);
            links[trimmedKey] = ReadValue(parser, isParent);
        }

        return links;
    }

    /// <inheritdoc />
    public void WriteYaml(IEmitter emitter, object? value, Type type, ObjectSerializer serializer) =>
        throw new NotSupportedException("Work item links are deserialized only.");

    private static LinkValueYaml ReadValue(IParser parser, bool isParent)
    {
        if (parser.Current is Scalar scalar)
        {
            parser.MoveNext();
            if (IsNull(scalar))
            {
                return new LinkValueYaml { Target = null };
            }

            return ParseTarget(scalar) is { } target
                ? new LinkValueYaml { Target = target }
                : new LinkValueYaml { IsInvalid = true };
        }

        if (parser.Current is SequenceStart)
        {
            parser.MoveNext();
            List<LinkTargetYaml> targets = [];
            while (parser.Current is not SequenceEnd)
            {
                if (parser.Current is Scalar targetScalar)
                {
                    parser.MoveNext();
                    if (IsNull(targetScalar) || ParseTarget(targetScalar) is not { } target)
                    {
                        DrainToSequenceEnd(parser);
                        return new LinkValueYaml { IsInvalid = true };
                    }

                    targets.Add(target);
                    continue;
                }

                if (parser.Current is MappingStart)
                {
                    if (ReadMappedTarget(parser) is not { } mapped)
                    {
                        DrainToSequenceEnd(parser);
                        return new LinkValueYaml { IsInvalid = true };
                    }

                    targets.Add(mapped);
                    continue;
                }

                DrainToSequenceEnd(parser);
                return new LinkValueYaml { IsInvalid = true };
            }

            parser.MoveNext();
            return new LinkValueYaml { IsSequence = true, Targets = targets };
        }

        if (parser.Current is MappingStart)
        {
            if (isParent)
            {
                parser.SkipThisAndNestedEvents();
                return new LinkValueYaml { IsInvalid = true };
            }

            return ReadMappedTarget(parser) is { } target
                ? new LinkValueYaml { Target = target }
                : new LinkValueYaml { IsInvalid = true };
        }

        parser.SkipThisAndNestedEvents();
        return new LinkValueYaml { IsInvalid = true };
    }

    private static void DrainToSequenceEnd(IParser parser)
    {
        while (parser.Current is not SequenceEnd)
        {
            parser.SkipThisAndNestedEvents();
        }

        parser.MoveNext();
    }

    private static void DrainToMappingEnd(IParser parser)
    {
        while (parser.Current is not MappingEnd)
        {
            parser.SkipThisAndNestedEvents();
        }

        parser.MoveNext();
    }

    private static LinkTargetYaml? ReadMappedTarget(IParser parser)
    {
        parser.Consume<MappingStart>();
        LinkTargetYaml target = new();
        bool hasTarget = false;
        string? comment = null;
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        while (parser.Current is not MappingEnd)
        {
            if (parser.Current is not Scalar key)
            {
                DrainToMappingEnd(parser);
                return null;
            }

            parser.MoveNext();
            string name = key.Value.Trim();
            if (!seen.Add(name))
            {
                throw new YamlException(key.Start, key.End, $"Duplicate key '{name}' in a link target.");
            }

            if (parser.Current is not Scalar value)
            {
                DrainToMappingEnd(parser);
                return null;
            }

            parser.MoveNext();

            if (string.Equals(name, "target", StringComparison.OrdinalIgnoreCase))
            {
                if (IsNull(value) || ParseTarget(value) is not { } parsed)
                {
                    DrainToMappingEnd(parser);
                    return null;
                }

                target = parsed;
                hasTarget = true;
            }
            else if (string.Equals(name, "comment", StringComparison.OrdinalIgnoreCase))
            {
                comment = IsNull(value) ? null : value.Value.Trim();
            }
            else
            {
                DrainToMappingEnd(parser);
                return null;
            }
        }

        parser.MoveNext();
        return hasTarget ? target with { Comment = comment } : null;
    }

    private static bool IsNull(Scalar scalar) =>
        scalar.Style == ScalarStyle.Plain
        && (scalar.Value.Length == 0
            || string.Equals(scalar.Value, "null", StringComparison.OrdinalIgnoreCase)
            || string.Equals(scalar.Value, "~", StringComparison.Ordinal));

    private static LinkTargetYaml? ParseTarget(Scalar scalar)
    {
        string value = scalar.Value.Trim();
        if (value.Length == 0)
        {
            return null;
        }

        if (scalar.Style == ScalarStyle.Plain
            && int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int id))
        {
            return new LinkTargetYaml { Id = id };
        }

        return new LinkTargetYaml { LocalId = value };
    }
}
