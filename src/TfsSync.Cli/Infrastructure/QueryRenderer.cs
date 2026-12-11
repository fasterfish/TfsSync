using System.Globalization;
using System.Text.Json;

namespace TfsSync.Cli.Infrastructure;

/// <summary>
/// Renders read-only <c>query</c> results as a compact table or one JSON object.
/// </summary>
internal static class QueryRenderer
{
    /// <summary>
    /// Writes the matching work items as a table followed by a summary line.
    /// </summary>
    /// <param name="console">The target console.</param>
    /// <param name="totalCount">The total number of matching identifiers.</param>
    /// <param name="returnedCount">The number of identifiers actually fetched.</param>
    /// <param name="truncated">Whether <c>--top</c> dropped matching identifiers.</param>
    /// <param name="items">The fetched work items.</param>
    public static void WriteTable(
        IAnsiConsole console,
        int totalCount,
        int returnedCount,
        bool truncated,
        IReadOnlyList<TfsWorkItem> items)
    {
        ArgumentNullException.ThrowIfNull(console);
        ArgumentNullException.ThrowIfNull(items);

        Table table = new Table().Border(TableBorder.Rounded);
        table.AddColumn("ID");
        table.AddColumn("Type");
        table.AddColumn("State");
        table.AddColumn("Assigned To");
        table.AddColumn("Title");

        foreach (TfsWorkItem item in items)
        {
            table.AddRow(
                new Markup(Markup.Escape(item.Id.ToString(CultureInfo.InvariantCulture))),
                new Markup(Markup.Escape(ReadField(item, "System.WorkItemType"))),
                new Markup(Markup.Escape(ReadField(item, "System.State"))),
                new Markup(Markup.Escape(ReadField(item, "System.AssignedTo"))),
                new Markup(Markup.Escape(ReadField(item, "System.Title"))));
        }

        console.Write(table);
        console.MarkupLine(Markup.Escape(BuildSummary(totalCount, returnedCount, truncated)));
    }

    /// <summary>
    /// Writes the matching work items as one JSON object.
    /// </summary>
    /// <param name="console">The target console.</param>
    /// <param name="project">The project the WIQL ran against.</param>
    /// <param name="wiql">The executed WIQL text.</param>
    /// <param name="totalCount">The total number of matching identifiers.</param>
    /// <param name="returnedCount">The number of identifiers actually fetched.</param>
    /// <param name="truncated">Whether <c>--top</c> dropped matching identifiers.</param>
    /// <param name="items">The fetched work items.</param>
    public static void WriteJson(
        IAnsiConsole console,
        string project,
        string wiql,
        int totalCount,
        int returnedCount,
        bool truncated,
        IReadOnlyList<TfsWorkItem> items)
    {
        ArgumentNullException.ThrowIfNull(console);
        ArgumentNullException.ThrowIfNull(items);

        QueryResultJson payload = new QueryResultJson
        {
            Project = project,
            Wiql = wiql,
            TotalCount = totalCount,
            ReturnedCount = returnedCount,
            Truncated = truncated,
            Items =
            [
                .. items.Select(static item => new QueryItemJson
                {
                    Id = item.Id,
                    WorkItemType = ReadField(item, "System.WorkItemType"),
                    State = ReadField(item, "System.State"),
                    Title = ReadField(item, "System.Title"),
                    AssignedTo = ReadField(item, "System.AssignedTo"),
                    AreaPath = ReadField(item, "System.AreaPath"),
                    IterationPath = ReadField(item, "System.IterationPath"),
                    Tags = ReadTags(item),
                })
            ],
        };

        console.Profile.Out.Writer.WriteLine(
            JsonSerializer.Serialize(payload, CliJsonContext.Default.QueryResultJson));
    }

    private static string BuildSummary(int totalCount, int returnedCount, bool truncated)
    {
        if (returnedCount == 0)
        {
            return "No work items matched.";
        }

        return truncated
            ? $"Showing {returnedCount} of {totalCount} work item(s)."
            : $"{returnedCount} work item(s).";
    }

    private static string ReadField(TfsWorkItem item, string field) =>
        item.Fields.TryGetValue(field, out string? value) ? value : string.Empty;

    private static string[] ReadTags(TfsWorkItem item)
    {
        if (!item.Fields.TryGetValue(WorkItemFields.Tags, out string? raw) || string.IsNullOrWhiteSpace(raw))
        {
            return [];
        }

        return
        [
            .. raw.Split(
                ';',
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
        ];
    }
}
