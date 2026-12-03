using System.Globalization;
using Spectre.Console;
using TfsSync.Core.Application.Sync;
using TfsSync.Core.Domain;

namespace TfsSync.Cli.Infrastructure;

/// <summary>
/// Writes validation issues and execution summaries to the console.
/// </summary>
internal static class ReportWriter
{
    /// <summary>
    /// Writes <paramref name="issues"/> as a table; does nothing when the list is empty.
    /// </summary>
    /// <param name="console">The target console.</param>
    /// <param name="issues">The issues to display.</param>
    public static void WriteIssues(IAnsiConsole console, IReadOnlyList<ValidationIssue> issues)
    {
        ArgumentNullException.ThrowIfNull(console);
        ArgumentNullException.ThrowIfNull(issues);

        if (issues.Count == 0)
        {
            return;
        }

        var table = new Table()
            .Border(TableBorder.Rounded)
            .AddColumn("Severity")
            .AddColumn("Code")
            .AddColumn("Location")
            .AddColumn("Message");

        foreach (ValidationIssue issue in issues)
        {
            string severity = issue.Severity == ValidationSeverity.Error
                ? "[red]ERROR[/]"
                : "[yellow]WARN[/]";

            table.AddRow(
                severity,
                Markup.Escape(issue.Code),
                Markup.Escape(issue.Location ?? "-"),
                Markup.Escape(issue.Message));
        }

        console.Write(table);
    }

    /// <summary>
    /// Writes the per-item results of an execution and a summary line.
    /// </summary>
    /// <param name="console">The target console.</param>
    /// <param name="result">The execution result to display.</param>
    public static void WriteExecution(IAnsiConsole console, SyncExecutionResult result)
    {
        ArgumentNullException.ThrowIfNull(console);
        ArgumentNullException.ThrowIfNull(result);

        var table = new Table()
            .Border(TableBorder.Rounded)
            .AddColumn("Key")
            .AddColumn("Outcome")
            .AddColumn("Id")
            .AddColumn("Details");

        foreach (SyncRunResult item in result.Items)
        {
            table.AddRow(
                Markup.Escape(item.Key),
                FormatOutcome(item.Outcome),
                item.Id?.ToString(CultureInfo.InvariantCulture) ?? "-",
                Markup.Escape(item.Message ?? string.Empty));
        }

        console.Write(table);
        console.MarkupLine(
            $"[grey]Created {result.CreatedCount}, updated {result.UpdatedCount}, "
            + $"unchanged {result.UnchangedCount}, skipped {result.SkippedCount}, failed {result.FailedCount}.[/]");
    }

    private static string FormatOutcome(SyncItemOutcome outcome) => outcome switch
    {
        SyncItemOutcome.Created => "[green]CREATED[/]",
        SyncItemOutcome.Updated => "[blue]UPDATED[/]",
        SyncItemOutcome.Unchanged => "[grey]UNCHANGED[/]",
        SyncItemOutcome.Skipped => "[yellow]SKIPPED[/]",
        SyncItemOutcome.Failed => "[red]FAILED[/]",
        _ => Markup.Escape(outcome.ToString()),
    };
}
