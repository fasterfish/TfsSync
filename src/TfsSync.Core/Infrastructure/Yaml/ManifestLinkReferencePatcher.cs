using System.Globalization;
using System.Text;

namespace TfsSync.Core.Infrastructure.Yaml;

/// <summary>
/// Rewrites local work item identifier references inside <c>links:</c> blocks without re-serializing
/// the manifest.
/// </summary>
/// <remarks>
/// Only values that can carry a local id are touched: scalars, flow sequences, and flow mappings
/// (<c>{ target, comment }</c>). Comments, quoting, whitespace, and line endings stay exactly as
/// written. Separator detection walks each flow value once, so wide flow collections stay linear.
/// </remarks>
internal static class ManifestLinkReferencePatcher
{
    internal static void RewriteLinkReferences(
        List<string> texts,
        IReadOnlyDictionary<string, int> createdIds)
    {
        int index = 0;
        while (index < texts.Count)
        {
            if (!TryReadLinksKey(texts[index], out int keyIndent, out bool isFlow))
            {
                index++;
                continue;
            }

            if (isFlow)
            {
                texts[index] = RewriteLinkLine(texts[index], createdIds);
                index++;
                continue;
            }

            int blockEnd = FindLinksBlockEnd(texts, index, keyIndent);
            for (int line = index + 1; line < blockEnd; line++)
            {
                texts[line] = RewriteLinkLine(texts[line], createdIds);
            }

            index = blockEnd;
        }
    }

    private static bool TryReadLinksKey(string text, out int keyIndent, out bool isFlow)
    {
        keyIndent = ManifestIdPatcher.CountIndent(text);
        isFlow = false;

        int position = keyIndent;
        if (position < text.Length && text[position] == '-')
        {
            position++;
            while (position < text.Length && text[position] == ' ')
            {
                position++;
            }
        }

        if (!text.AsSpan(position).StartsWith("links:", StringComparison.Ordinal))
        {
            return false;
        }

        string remainder = text[(position + "links:".Length)..].TrimStart();
        if (remainder.Length == 0 || remainder[0] == '#')
        {
            return true;
        }

        isFlow = remainder[0] is '{' or '[';
        return isFlow;
    }

    private static int FindLinksBlockEnd(List<string> texts, int linksIndex, int keyIndent)
    {
        for (int index = linksIndex + 1; index < texts.Count; index++)
        {
            string text = texts[index];
            if (string.IsNullOrWhiteSpace(text))
            {
                continue;
            }

            int indent = ManifestIdPatcher.CountIndent(text);
            if (indent < text.Length && text[indent] == '#')
            {
                continue;
            }

            if (indent <= keyIndent)
            {
                return index;
            }
        }

        return texts.Count;
    }

    private static string RewriteLinkLine(string text, IReadOnlyDictionary<string, int> createdIds)
    {
        int position = ManifestIdPatcher.CountIndent(text);
        if (position < text.Length && text[position] == '-')
        {
            position++;
            while (position < text.Length && text[position] == ' ')
            {
                position++;
            }
        }

        if (position >= text.Length || text[position] == '#')
        {
            return text;
        }

        string remainder = text[position..];
        if (remainder.StartsWith('{'))
        {
            return RewriteValueRegion(text, position, remainder, createdIds);
        }

        int colon = FindKeyColon(remainder);
        if (colon < 0)
        {
            return RewriteValueRegion(text, position, remainder, createdIds);
        }

        string key = remainder[..colon].Trim();
        if (string.Equals(key, "comment", StringComparison.OrdinalIgnoreCase))
        {
            return text;
        }

        return RewriteValueRegion(text, position + colon + 1, remainder[(colon + 1)..], createdIds);
    }

    private static string RewriteValueRegion(
        string text,
        int regionStart,
        string region,
        IReadOnlyDictionary<string, int> createdIds)
    {
        (string code, string comment) = SplitComment(region);
        string rewritten = RewriteTargetRegion(code, createdIds);
        return comment.Length == 0
            ? string.Concat(text.AsSpan(0, regionStart), rewritten)
            : string.Concat(text.AsSpan(0, regionStart), rewritten, comment);
    }

    private static string RewriteTargetRegion(string region, IReadOnlyDictionary<string, int> createdIds)
    {
        int start = 0;
        while (start < region.Length && char.IsWhiteSpace(region[start]))
        {
            start++;
        }

        int end = region.Length;
        while (end > start && char.IsWhiteSpace(region[end - 1]))
        {
            end--;
        }

        if (start >= end)
        {
            return region;
        }

        string core = region[start..end];
        string rewritten = RewriteTargetCore(core, createdIds);
        return ReferenceEquals(rewritten, core)
            ? region
            : string.Concat(region.AsSpan(0, start), rewritten, region.AsSpan(end));
    }

    private static string RewriteTargetCore(string core, IReadOnlyDictionary<string, int> createdIds)
    {
        if (core.Length == 0)
        {
            return core;
        }

        return core[0] switch
        {
            '[' => RewriteFlowSequence(core, createdIds),
            '{' => RewriteFlowMapping(core, createdIds),
            _ => RewriteScalar(core, createdIds),
        };
    }

    private static string RewriteScalar(string core, IReadOnlyDictionary<string, int> createdIds)
    {
        string trimmed = core.Trim();
        if (trimmed.Length == 0)
        {
            return core;
        }

        char quote = trimmed[0];
        if ((quote is '"' or '\'')
            && trimmed.Length >= 2
            && trimmed[^1] == quote)
        {
            string inner = trimmed[1..^1].Trim();
            return createdIds.TryGetValue(inner, out int quotedId)
                ? quotedId.ToString(CultureInfo.InvariantCulture)
                : core;
        }

        return createdIds.TryGetValue(trimmed, out int id)
            ? id.ToString(CultureInfo.InvariantCulture)
            : core;
    }

    private static string RewriteFlowSequence(string core, IReadOnlyDictionary<string, int> createdIds)
    {
        int close = FindClosingDelimiter(core, '[', ']');
        if (close < 0)
        {
            return core;
        }

        StringBuilder builder = new(core.Length);
        builder.Append(core[0]);
        int elementStart = 1;
        foreach (int separator in FindTopLevelCommas(core, close))
        {
            builder.Append(RewriteTargetRegion(core[elementStart..separator], createdIds));
            builder.Append(core[separator]);
            elementStart = separator + 1;
        }

        builder.Append(RewriteTargetRegion(core[elementStart..close], createdIds));
        builder.Append(core[close]);
        builder.Append(core.AsSpan(close + 1));
        return builder.ToString();
    }

    private static string RewriteFlowMapping(string core, IReadOnlyDictionary<string, int> createdIds)
    {
        int close = FindClosingDelimiter(core, '{', '}');
        if (close < 0)
        {
            return core;
        }

        StringBuilder builder = new(core.Length);
        builder.Append(core[0]);
        int entryStart = 1;
        foreach (int separator in FindTopLevelCommas(core, close))
        {
            builder.Append(RewriteFlowMappingEntry(core[entryStart..separator], createdIds));
            builder.Append(core[separator]);
            entryStart = separator + 1;
        }

        builder.Append(RewriteFlowMappingEntry(core[entryStart..close], createdIds));
        builder.Append(core[close]);
        builder.Append(core.AsSpan(close + 1));
        return builder.ToString();
    }

    private static string RewriteFlowMappingEntry(string entry, IReadOnlyDictionary<string, int> createdIds)
    {
        int colon = FindFlowKeyColon(entry);
        if (colon < 0)
        {
            return entry;
        }

        string key = entry[..colon].Trim();
        if (string.Equals(key, "comment", StringComparison.OrdinalIgnoreCase))
        {
            return entry;
        }

        string rewritten = RewriteTargetRegion(entry[(colon + 1)..], createdIds);
        return string.Concat(entry.AsSpan(0, colon + 1), rewritten);
    }

    /// <summary>
    /// Locates every comma that separates entries of the outermost flow collection. The scan tracks
    /// nesting depth and quote/escape state in one pass instead of rescanning from the start per comma.
    /// </summary>
    private static List<int> FindTopLevelCommas(string core, int close)
    {
        List<int> separators = [];
        int depth = 1;
        bool inSingle = false;
        bool inDouble = false;
        bool escaped = false;
        for (int index = 1; index < close; index++)
        {
            char current = core[index];
            if (inSingle)
            {
                if (current == '\'')
                {
                    inSingle = false;
                }

                continue;
            }

            if (inDouble)
            {
                if (escaped)
                {
                    escaped = false;
                }
                else if (current == '\\')
                {
                    escaped = true;
                }
                else if (current == '"')
                {
                    inDouble = false;
                }

                continue;
            }

            switch (current)
            {
                case '\'':
                    inSingle = true;
                    break;
                case '"':
                    inDouble = true;
                    break;
                case '[':
                case '{':
                    depth++;
                    break;
                case ']':
                case '}':
                    depth--;
                    break;
                case ',' when depth == 1:
                    separators.Add(index);
                    break;
                default:
                    break;
            }
        }

        return separators;
    }

    private static bool IsEscaped(string text, int index)
    {
        int backslashes = 0;
        for (int cursor = index - 1; cursor >= 0 && text[cursor] == '\\'; cursor--)
        {
            backslashes++;
        }

        return (backslashes & 1) == 1;
    }

    private static (string Code, string Comment) SplitComment(string value)
    {
        bool inSingle = false;
        bool inDouble = false;
        for (int index = 0; index < value.Length; index++)
        {
            char current = value[index];
            if (inSingle)
            {
                if (current == '\'')
                {
                    inSingle = false;
                }

                continue;
            }

            if (inDouble)
            {
                if (current == '"' && !IsEscaped(value, index))
                {
                    inDouble = false;
                }

                continue;
            }

            if (current == '\'')
            {
                inSingle = true;
            }
            else if (current == '"')
            {
                inDouble = true;
            }
            else if (current == '#' && (index == 0 || char.IsWhiteSpace(value[index - 1])))
            {
                return (value[..index], value[index..]);
            }
        }

        return (value, string.Empty);
    }

    private static int FindKeyColon(string text)
    {
        bool inSingle = false;
        bool inDouble = false;
        for (int index = 0; index < text.Length; index++)
        {
            char current = text[index];
            if (inSingle)
            {
                if (current == '\'')
                {
                    inSingle = false;
                }

                continue;
            }

            if (inDouble)
            {
                if (current == '"' && !IsEscaped(text, index))
                {
                    inDouble = false;
                }

                continue;
            }

            if (current == '\'')
            {
                inSingle = true;
            }
            else if (current == '"')
            {
                inDouble = true;
            }
            else if (current == '#')
            {
                return -1;
            }
            else if (current == ':' && (index + 1 == text.Length || char.IsWhiteSpace(text[index + 1])))
            {
                return index;
            }
        }

        return -1;
    }

    private static int FindFlowKeyColon(string entry)
    {
        bool inSingle = false;
        bool inDouble = false;
        for (int index = 0; index < entry.Length; index++)
        {
            char current = entry[index];
            if (inSingle)
            {
                if (current == '\'')
                {
                    inSingle = false;
                }

                continue;
            }

            if (inDouble)
            {
                if (current == '"' && !IsEscaped(entry, index))
                {
                    inDouble = false;
                }

                continue;
            }

            if (current == '\'')
            {
                inSingle = true;
            }
            else if (current == '"')
            {
                inDouble = true;
            }
            else if (current == ':')
            {
                return index;
            }
        }

        return -1;
    }

    private static int FindClosingDelimiter(string core, char open, char close)
    {
        int depth = 0;
        bool inSingle = false;
        bool inDouble = false;
        for (int index = 0; index < core.Length; index++)
        {
            char current = core[index];
            if (inSingle)
            {
                if (current == '\'')
                {
                    inSingle = false;
                }

                continue;
            }

            if (inDouble)
            {
                if (current == '"' && !IsEscaped(core, index))
                {
                    inDouble = false;
                }

                continue;
            }

            if (current == '\'')
            {
                inSingle = true;
            }
            else if (current == '"')
            {
                inDouble = true;
            }
            else if (current == open)
            {
                depth++;
            }
            else if (current == close)
            {
                depth--;
                if (depth == 0)
                {
                    return index;
                }
            }
        }

        return -1;
    }
}
