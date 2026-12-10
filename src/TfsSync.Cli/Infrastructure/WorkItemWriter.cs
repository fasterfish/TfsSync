namespace TfsSync.Cli.Infrastructure;

/// <summary>
/// Writes a fetched work item to the console.
/// </summary>
internal static class WorkItemWriter
{
    /// <summary>
    /// Writes the fields and relations of <paramref name="workItem"/>.
    /// </summary>
    /// <param name="console">The target console.</param>
    /// <param name="workItem">The work item to display.</param>
    /// <param name="fields">The already-filtered fields to display; when omitted, every field is shown.</param>
    public static void Write(
        IAnsiConsole console,
        TfsWorkItem workItem,
        IReadOnlyDictionary<string, string>? fields = null)
    {
        ArgumentNullException.ThrowIfNull(console);
        ArgumentNullException.ThrowIfNull(workItem);

        IReadOnlyDictionary<string, string> shownFields = fields ?? workItem.Fields;
        console.MarkupLine(
            $"[bold]Work item #{workItem.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)}[/] "
            + $"[grey]rev {workItem.Rev.ToString(System.Globalization.CultureInfo.InvariantCulture)}[/]");

        Table fieldsTable = new Table()
            .Border(TableBorder.Rounded)
            .AddColumn("Field")
            .AddColumn("Value");

        foreach ((string field, string value) in shownFields.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
        {
            fieldsTable.AddRow(Markup.Escape(field), Markup.Escape(value));
        }

        console.Write(fieldsTable);

        if (workItem.Relations.Count == 0)
        {
            return;
        }

        Table relations = new Table()
            .Border(TableBorder.Rounded)
            .AddColumn("Relation")
            .AddColumn("Target");

        foreach (TfsWorkItemRelation relation in workItem.Relations)
        {
            relations.AddRow(
                Markup.Escape(relation.Rel),
                Markup.Escape(relation.Url?.AbsoluteUri ?? "-"));
        }

        console.Write(relations);
    }
}
