namespace TfsSync.Core.Infrastructure.Markdown;

/// <summary>
/// Final line-level cleanup of rendered Markdown, fence-aware and idempotent.
/// </summary>
internal static class HtmlMarkdownPostProcessor
{
    internal static string Process(string markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return string.Empty;
        }

        List<string> lines = [];
        bool inFence = false;
        int fenceLength = 0;
        foreach (string raw in markdown.Split('\n'))
        {
            string trimmedStart = raw.TrimStart();
            if (inFence)
            {
                lines.Add(raw);
                if (TryReadFence(trimmedStart, out int closing)
                    && closing >= fenceLength
                    && trimmedStart[closing..].Trim().Length == 0)
                {
                    inFence = false;
                }

                continue;
            }

            if (TryReadFence(trimmedStart, out int opening))
            {
                inFence = true;
                fenceLength = opening;
                lines.Add(raw.TrimEnd());
                continue;
            }

            string line = raw.TrimEnd();
            if (line.Length == 0 && (lines.Count == 0 || lines[^1].Length == 0))
            {
                continue;
            }

            lines.Add(line);
        }

        while (lines.Count > 0 && lines[^1].Length == 0)
        {
            lines.RemoveAt(lines.Count - 1);
        }

        return string.Join('\n', lines);
    }

    private static bool TryReadFence(string line, out int length)
    {
        int count = 0;
        while (count < line.Length && line[count] == '`')
        {
            count++;
        }

        length = count;
        return count >= 3;
    }
}
