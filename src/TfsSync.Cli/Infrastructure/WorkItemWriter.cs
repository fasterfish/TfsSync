using Spectre.Console;
using TfsSync.Core.Domain;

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
    public static void Write(IAnsiConsole console, TfsWorkItem workItem)
    {
        ArgumentNullException.ThrowIfNull(console);
        ArgumentNullException.ThrowIfNull(workItem);

        console.MarkupLine(
            $"[bold]Work item #{workItem.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)}[/] "
            + $"[grey]rev {workItem.Rev.ToString(System.Globalization.CultureInfo.InvariantCulture)}[/]");

        var fields = new Table()
            .Border(TableBorder.Rounded)
            .AddColumn("Field")
            .AddColumn("Value");

        foreach ((string field, string value) in workItem.Fields.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
        {
            fields.AddRow(Markup.Escape(field), Markup.Escape(value));
        }

        console.Write(fields);

        if (workItem.Relations.Count == 0)
        {
            return;
        }

        var relations = new Table()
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
