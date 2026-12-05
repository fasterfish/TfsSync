using System.Globalization;
using System.Text;

namespace TfsSync.Core.Infrastructure.Yaml;

/// <summary>
/// Inserts created work item identifiers into a manifest while preserving the original text.
/// </summary>
/// <remarks>
/// The patcher edits the raw YAML line by line instead of re-serializing the document, so comments,
/// blank lines, quoting, key order, and <c>\r\n</c> or <c>\n</c> line endings stay intact.
/// </remarks>
public static class ManifestIdPatcher
{
    /// <summary>
    /// Inserts an <c>id:</c> line after the <c>key:</c> line of every matching item that does not
    /// already declare an <c>id</c>.
    /// </summary>
    /// <param name="yaml">The raw manifest YAML text.</param>
    /// <param name="createdIds">Created work item identifiers keyed by manifest item key (case-insensitive).</param>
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
        string newline = DetectNewLine(endings);
        List<(int Index, string Text)> insertions = [];

        for (int index = itemsIndex + 1; index < itemsBlockEnd; index++)
        {
            if (!TryReadItemStart(texts[index], itemIndent, out int dashIndent, out string? key))
            {
                continue;
            }

            int blockEnd = FindBlockEnd(texts, index + 1, dashIndent);
            int keyIndex = index;
            int keyIndent = dashIndent + 2;

            if (key is null)
            {
                if (!TryFindKeyLine(
                    texts,
                    index + 1,
                    blockEnd,
                    dashIndent,
                    out int foundIndex,
                    out string foundKey,
                    out int foundIndent))
                {
                    continue;
                }

                keyIndex = foundIndex;
                keyIndent = foundIndent;
                key = foundKey;
            }

            if (!createdIds.TryGetValue(key, out int createdId)
                || HasIdLine(texts, index, blockEnd, keyIndent))
            {
                continue;
            }

            insertions.Add((
                keyIndex,
                string.Concat(
                    new string(' ', keyIndent),
                    "id: ",
                    createdId.ToString(CultureInfo.InvariantCulture))));
        }

        if (insertions.Count == 0)
        {
            return yaml;
        }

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

        StringBuilder builder = new StringBuilder(yaml.Length + (insertions.Count * 16));
        for (int index = 0; index < texts.Count; index++)
        {
            builder.Append(texts[index]).Append(endings[index]);
        }

        return builder.ToString();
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

    private static bool TryReadItemStart(
        string text,
        int itemIndent,
        out int dashIndent,
        out string? inlineKey)
    {
        inlineKey = null;
        int indent = CountIndent(text);
        if (indent != itemIndent || indent >= text.Length || text[indent] != '-')
        {
            dashIndent = -1;
            return false;
        }

        dashIndent = indent;
        string remainder = text[(indent + 1)..].TrimStart();
        if (remainder.Length == 0 || remainder[0] == '#')
        {
            return true;
        }

        if (!TryReadInlineKey(remainder, out string key))
        {
            return false;
        }

        inlineKey = key;
        return true;
    }

    private static bool TryReadInlineKey(string text, out string key)
    {
        key = string.Empty;
        if (!text.StartsWith("key:", StringComparison.Ordinal))
        {
            return false;
        }

        return TryNormalizeKeyValue(text["key:".Length..], out key);
    }

    private static bool TryFindKeyLine(
        List<string> texts,
        int start,
        int blockEnd,
        int dashIndent,
        out int keyIndex,
        out string key,
        out int keyIndent)
    {
        keyIndex = -1;
        key = string.Empty;
        keyIndent = 0;

        for (int index = start; index < blockEnd; index++)
        {
            string text = texts[index];
            int indent = CountIndent(text);
            if (indent <= dashIndent)
            {
                continue;
            }

            string trimmed = text[indent..];
            if (!trimmed.StartsWith("key:", StringComparison.Ordinal)
                || !TryNormalizeKeyValue(trimmed["key:".Length..], out string candidate))
            {
                continue;
            }

            keyIndex = index;
            key = candidate;
            keyIndent = indent;
            return true;
        }

        return false;
    }

    private static bool TryNormalizeKeyValue(string raw, out string key)
    {
        key = string.Empty;
        string value = raw.Trim();
        if (value.Length == 0)
        {
            return false;
        }

        char quote = value[0];
        if (quote is '\'' or '"')
        {
            int closing = value.IndexOf(quote, 1);
            if (closing < 0)
            {
                return false;
            }

            key = value[1..closing].Trim();
            return key.Length > 0;
        }

        int comment = value.IndexOf(" #", StringComparison.Ordinal);
        if (comment >= 0)
        {
            value = value[..comment];
        }

        key = value.Trim();
        return key.Length > 0;
    }

    private static bool HasIdLine(List<string> texts, int start, int blockEnd, int keyIndent)
    {
        for (int index = start; index < blockEnd; index++)
        {
            string text = texts[index];
            int indent = CountIndent(text);
            if (indent != keyIndent)
            {
                continue;
            }

            if (text[indent..].StartsWith("id:", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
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

    private static int FindBlockEnd(List<string> texts, int start, int dashIndent)
    {
        for (int index = start; index < texts.Count; index++)
        {
            string text = texts[index];
            if (string.IsNullOrWhiteSpace(text))
            {
                continue;
            }

            if (CountIndent(text) <= dashIndent)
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
}
