using System.Text;

namespace TfsSync.Core.Infrastructure.Markdown;

/// <summary>
/// Renders HTML tables as GFM pipe tables.
/// </summary>
internal static class HtmlMarkdownTableRenderer
{
    internal static string RenderTable(HtmlElement table)
    {
        List<List<string>> rows = [];
        CollectTableRows(table, rows);
        if (rows.Count == 0)
        {
            return string.Empty;
        }

        int columns = 0;
        foreach (List<string> row in rows)
        {
            columns = Math.Max(columns, row.Count);
        }

        if (columns == 0)
        {
            return string.Empty;
        }

        StringBuilder builder = new();
        AppendTableRow(builder, rows[0], columns);
        builder.Append('\n').Append('|');
        for (int i = 0; i < columns; i++)
        {
            builder.Append(" --- |");
        }

        for (int i = 1; i < rows.Count; i++)
        {
            builder.Append('\n');
            AppendTableRow(builder, rows[i], columns);
        }

        return builder.ToString();
    }

    private static void CollectTableRows(HtmlElement container, List<List<string>> rows)
    {
        foreach (HtmlNode child in container.Children)
        {
            if (child is not HtmlElement element)
            {
                continue;
            }

            if (HtmlTagSets.IsTag(element.TagName, "tr"))
            {
                rows.Add(ReadCells(element));
            }
            else if (!HtmlTagSets.IsTag(element.TagName, "table"))
            {
                CollectTableRows(element, rows);
            }
        }
    }

    private static List<string> ReadCells(HtmlElement row)
    {
        List<string> cells = [];
        foreach (HtmlNode child in row.Children)
        {
            if (child is HtmlElement cell && (HtmlTagSets.IsTag(cell.TagName, "th") || HtmlTagSets.IsTag(cell.TagName, "td")))
            {
                string text = HtmlMarkdownText.CollapseWhitespace(HtmlToMarkdownRenderer.RenderInlineNodes(cell.Children));
                cells.Add(text.Replace("|", "\\|", StringComparison.Ordinal));
            }
        }

        return cells;
    }

    private static void AppendTableRow(StringBuilder builder, List<string> cells, int columns)
    {
        builder.Append('|');
        for (int i = 0; i < columns; i++)
        {
            builder.Append(' ');
            if (i < cells.Count)
            {
                builder.Append(cells[i]);
            }

            builder.Append(" |");
        }
    }
}
