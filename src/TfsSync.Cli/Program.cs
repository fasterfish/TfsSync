using Spectre.Console;

namespace TfsSync.Cli;

/// <summary>
/// Temporary entry point; the Spectre.Console.Cli command tree is introduced in Phase 5.
/// </summary>
internal static class Program
{
    private static int Main()
    {
        AnsiConsole.MarkupLine("[bold]tfssync[/] — run with [yellow]--help[/] once commands are available.");
        return 0;
    }
}
