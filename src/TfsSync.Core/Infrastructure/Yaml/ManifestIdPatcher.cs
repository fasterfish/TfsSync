using System.Globalization;
using System.Text;

namespace TfsSync.Core.Infrastructure.Yaml;

/// <summary>
/// Replaces created local work item identifiers with their assigned TFS identifiers while preserving
/// the original manifest text.
/// </summary>
/// <remarks>
/// The patcher edits the raw YAML line by line instead of re-serializing the document, so comments,
/// blank lines, quoting, key order, and <c>\r\n</c> or <c>\n</c> line endings stay intact. A local
/// <c>id:</c> value is rewritten in place; an item without an <c>id:</c> receives one only when the
/// anonymous reference (<c>item[0]</c>, <c>item[1]</c>, ...) was created. Matching local id
/// references inside every <c>links:</c> block are rewritten to the created integer ids.
/// </remarks>
public static class ManifestIdPatcher
{
    /// <summary>
    /// Replaces local <c>id:</c> values with created work item identifiers.
    /// </summary>
    /// <param name="yaml">The raw manifest YAML text.</param>
    /// <param name="createdIds">
    /// Created work item identifiers keyed by local id (case-insensitive) or by the anonymous
    /// <c>item[index]</c> reference.
    /// </param>
    /// <returns>The patched YAML text, or the original text when no item matched.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="yaml"/> or <paramref name="createdIds"/> is <see langword="null"/>.
    /// </exception>
    public static string Patch(string yaml, IReadOnlyDictionary<string, int> createdIds)
    {
        ArgumentNullException.ThrowIfNull(yaml);
        ArgumentNullException.ThrowIfNull(createdIds);

        if (createdIds.Count == 0 || yaml.Length == 0)
        {
            return yaml;
        }

        List<string> texts = [];
        List<string> endings = [];
        SplitLines(yaml, texts, endings);

        int itemsIndex = FindItemsLine(texts);
        if (itemsIndex < 0)
        {
            return yaml;
        }

        int itemsIndent = CountIndent(texts[itemsIndex]);
        int itemIndent = FindItemIndent(texts, itemsIndex, itemsIndent);
        if (itemIndent < 0)
        {
            return yaml;
        }

        int itemsBlockEnd = FindItemsBlockEnd(texts, itemsIndex, itemsIndent);
        List<(int Index, string Text)> insertions = [];
        int ordinal = 0;

        for (int index = itemsIndex + 1; index < itemsBlockEnd;)
        {
            if (!IsItemStart(texts[index], itemIndent))
            {
                index++;
                continue;
            }

            int blockEnd = FindBlockEnd(texts, index + 1, itemIndent);
            PatchItem(texts, index, blockEnd, itemIndent, ordinal, createdIds, insertions);
            ordinal++;
            index = blockEnd;
        }

        RewriteLinkReferences(texts, createdIds);

        if (insertions.Count > 0)
        {
            string newline = DetectNewLine(endings);
            foreach ((int insertionIndex, string insertionText) in insertions
                .OrderByDescending(static insertion => insertion.Index))
            {
                string ending = endings[insertionIndex];
                if (ending.Length == 0)
                {
                    endings[insertionIndex] = newline;
                    texts.Insert(insertionIndex + 1, insertionText);
                    endings.Insert(insertionIndex + 1, string.Empty);
                }
                else
                {
                    texts.Insert(insertionIndex + 1, insertionText);
                    endings.Insert(insertionIndex + 1, ending);
                }
            }
        }

        StringBuilder builder = new StringBuilder(yaml.Length + (insertions.Count * 16));
        for (int index = 0; index < texts.Count; index++)
        {
            builder.Append(texts[index]).Append(endings[index]);
        }

        return builder.ToString();
    }

    private static void PatchItem(
        List<string> texts,
        int itemStart,
        int blockEnd,
        int itemIndent,
        int ordinal,
        IReadOnlyDictionary<string, int> createdIds,
        List<(int Index, string Text)> insertions)
    {
        int contentIndent = FindContentIndent(texts, itemStart, blockEnd, itemIndent);

        if (TryReadInlineProperty(texts[itemStart], itemIndent, "id:", out int inlineValueStart, out int inlineValueEnd, out string inlineValue))
        {
            if (TryResolveCreatedId(inlineValue, createdIds, out int inlineId))
            {
                texts[itemStart] = ReplaceRange(texts[itemStart], inlineValueStart, inlineValueEnd, inlineId);
            }

            return;
        }

        int idLine = FindPropertyLine(texts, itemStart + 1, blockEnd, contentIndent, "id:");
        if (idLine >= 0)
        {
            if (TryReadProperty(texts[idLine], contentIndent, "id:", out int valueStart, out int valueEnd, out string value)
                && TryResolveCreatedId(value, createdIds, out int id))
            {
                texts[idLine] = ReplaceRange(texts[idLine], valueStart, valueEnd, id);
            }

            return;
        }

        string anonymousReference = string.Create(
            CultureInfo.InvariantCulture,
            $"item[{ordinal}]");
        if (createdIds.TryGetValue(anonymousReference, out int createdId))
        {
            insertions.Add((
                itemStart,
                string.Concat(
                    new string(' ', contentIndent),
                    "id: ",
                    createdId.ToString(CultureInfo.InvariantCulture))));
        }
    }

    private static void RewriteLinkReferences(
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
        keyIndent = CountIndent(text);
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

            int indent = CountIndent(text);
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
        int position = CountIndent(text);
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
        for (int index = 1; index < close; index++)
        {
            if (!IsTopLevelSeparator(core, index, ','))
            {
                continue;
            }

            builder.Append(RewriteTargetRegion(core[elementStart..index], createdIds));
            builder.Append(core[index]);
            elementStart = index + 1;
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
        for (int index = 1; index < close; index++)
        {
            if (!IsTopLevelSeparator(core, index, ','))
            {
                continue;
            }

            builder.Append(RewriteFlowMappingEntry(core[entryStart..index], createdIds));
            builder.Append(core[index]);
            entryStart = index + 1;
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

    private static bool IsTopLevelSeparator(string text, int index, char separator)
    {
        if (text[index] != separator)
        {
            return false;
        }

        int depth = 0;
        bool inSingle = false;
        bool inDouble = false;
        for (int cursor = 0; cursor < index; cursor++)
        {
            char current = text[cursor];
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
                if (current == '"' && !IsEscaped(text, cursor))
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
            else if (current is '[' or '{')
            {
                depth++;
            }
            else if (current is ']' or '}')
            {
                depth--;
            }
        }

        return depth == 1 && !inSingle && !inDouble;
    }

    private static bool TryResolveCreatedId(
        string rawValue,
        IReadOnlyDictionary<string, int> createdIds,
        out int id)
    {
        id = 0;
        string value = rawValue.Trim();
        if (value.Length == 0 || IsNumeric(value))
        {
            return false;
        }

        return createdIds.TryGetValue(value, out id);
    }

    private static string ReplaceRange(string text, int start, int end, int id) =>
        string.Concat(
            text.AsSpan(0, start),
            id.ToString(CultureInfo.InvariantCulture),
            text.AsSpan(end));

    private static bool TryReadInlineProperty(
        string text,
        int itemIndent,
        string property,
        out int valueStart,
        out int valueEnd,
        out string value)
    {
        valueStart = 0;
        valueEnd = 0;
        value = string.Empty;

        int dash = itemIndent;
        if (dash >= text.Length || text[dash] != '-')
        {
            return false;
        }

        int start = dash + 1;
        while (start < text.Length && text[start] == ' ')
        {
            start++;
        }

        return start < text.Length
            && text[start] != '#'
            && TryReadProperty(text, start, property, out valueStart, out valueEnd, out value);
    }

    private static int FindPropertyLine(
        List<string> texts,
        int start,
        int blockEnd,
        int contentIndent,
        string property)
    {
        for (int index = start; index < blockEnd; index++)
        {
            string text = texts[index];
            if (string.IsNullOrWhiteSpace(text))
            {
                continue;
            }

            int indent = CountIndent(text);
            if (indent < text.Length && text[indent] == '#')
            {
                continue;
            }

            if (indent < contentIndent)
            {
                return -1;
            }

            if (indent == contentIndent && text.AsSpan(indent).StartsWith(property, StringComparison.Ordinal))
            {
                return index;
            }
        }

        return -1;
    }

    private static int FindContentIndent(List<string> texts, int itemStart, int blockEnd, int itemIndent)
    {
        for (int index = itemStart; index < blockEnd; index++)
        {
            string text = texts[index];
            int start = index == itemStart ? itemIndent + 1 : 0;
            while (start < text.Length && text[start] == ' ')
            {
                start++;
            }

            if (start >= text.Length || text[start] == '#')
            {
                continue;
            }

            if (index == itemStart)
            {
                if (text[start - 1] == '-')
                {
                    // The dash occupies its own line; the first following property defines the indent.
                    continue;
                }

                // The first property is declared inline after the dash.
                return start;
            }

            return CountIndent(text);
        }

        return itemIndent + 2;
    }

    private static bool TryReadProperty(
        string text,
        int propertyStart,
        string property,
        out int valueStart,
        out int valueEnd,
        out string value)
    {
        valueStart = 0;
        valueEnd = 0;
        value = string.Empty;

        if (!text.AsSpan(propertyStart).StartsWith(property, StringComparison.Ordinal))
        {
            return false;
        }

        int start = propertyStart + property.Length;
        while (start < text.Length && text[start] == ' ')
        {
            start++;
        }

        if (start >= text.Length)
        {
            return false;
        }

        valueStart = start;
        if (text[start] is '\'' or '"')
        {
            char quote = text[start];
            int closing = text.IndexOf(quote, start + 1);
            if (closing < 0)
            {
                return false;
            }

            value = text[(start + 1)..closing];
            valueEnd = closing + 1;
            return true;
        }

        int end = start;
        while (end < text.Length)
        {
            if (text[end] == '#' && end > start && char.IsWhiteSpace(text[end - 1]))
            {
                break;
            }

            end++;
        }

        valueEnd = end;
        value = text[start..end].Trim();
        return true;
    }

    private static void SplitLines(string yaml, List<string> texts, List<string> endings)
    {
        int start = 0;
        for (int index = 0; index < yaml.Length; index++)
        {
            if (yaml[index] != '\n')
            {
                continue;
            }

            int textEnd = index;
            string ending = "\n";
            if (textEnd > start && yaml[textEnd - 1] == '\r')
            {
                textEnd--;
                ending = "\r\n";
            }

            texts.Add(yaml[start..textEnd]);
            endings.Add(ending);
            start = index + 1;
        }

        if (start < yaml.Length)
        {
            texts.Add(yaml[start..]);
            endings.Add(string.Empty);
        }
    }

    private static string DetectNewLine(List<string> endings) =>
        endings.FirstOrDefault(ending => ending.Length > 0) ?? "\n";

    private static int FindItemsLine(List<string> texts)
    {
        for (int index = 0; index < texts.Count; index++)
        {
            string text = texts[index];
            int indent = CountIndent(text);
            string trimmed = text[indent..];
            if (!trimmed.StartsWith("items:", StringComparison.Ordinal))
            {
                continue;
            }

            string remainder = trimmed["items:".Length..].Trim();
            if (remainder.Length == 0 || remainder[0] == '#')
            {
                return index;
            }
        }

        return -1;
    }

    private static int FindItemIndent(List<string> texts, int itemsIndex, int itemsIndent)
    {
        for (int index = itemsIndex + 1; index < texts.Count; index++)
        {
            string text = texts[index];
            if (string.IsNullOrWhiteSpace(text))
            {
                continue;
            }

            int indent = CountIndent(text);
            if (indent < text.Length && text[indent] == '#')
            {
                continue;
            }

            if (indent < itemsIndent)
            {
                return -1;
            }

            if (indent < text.Length && text[indent] == '-')
            {
                return indent;
            }

            if (indent == itemsIndent)
            {
                return -1;
            }
        }

        return -1;
    }

    private static bool IsItemStart(string text, int itemIndent)
    {
        int indent = CountIndent(text);
        return indent == itemIndent
            && indent < text.Length
            && text[indent] == '-';
    }

    private static int FindItemsBlockEnd(List<string> texts, int itemsIndex, int itemsIndent)
    {
        for (int index = itemsIndex + 1; index < texts.Count; index++)
        {
            string text = texts[index];
            if (string.IsNullOrWhiteSpace(text))
            {
                continue;
            }

            int indent = CountIndent(text);
            if (indent < text.Length && text[indent] == '#')
            {
                continue;
            }

            if (indent <= itemsIndent)
            {
                return index;
            }
        }

        return texts.Count;
    }

    private static int FindBlockEnd(List<string> texts, int start, int itemIndent)
    {
        for (int index = start; index < texts.Count; index++)
        {
            string text = texts[index];
            if (string.IsNullOrWhiteSpace(text))
            {
                continue;
            }

            if (CountIndent(text) <= itemIndent)
            {
                return index;
            }
        }

        return texts.Count;
    }

    private static int CountIndent(string text)
    {
        int indent = 0;
        while (indent < text.Length && text[indent] == ' ')
        {
            indent++;
        }

        return indent;
    }

    private static bool IsNumeric(string value)
    {
        foreach (char character in value)
        {
            if (!char.IsAsciiDigit(character))
            {
                return false;
            }
        }

        return value.Length > 0;
    }
}
