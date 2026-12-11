using Spectre.Console;

namespace TfsSync.Cli.Tests;

internal static class CliRunner
{
    public static (int ExitCode, string Output) Run(params string[] args)
    {
        (int exitCode, string output, _) = RunWithDiagnostics(args);
        return (exitCode, output);
    }

    public static (int ExitCode, string Output, string Diagnostics) RunWithDiagnostics(params string[] args)
    {
        StringWriter writer = new StringWriter();
        IAnsiConsole console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            ColorSystem = ColorSystemSupport.NoColors,
            Out = new AnsiConsoleOutput(writer),
        });
        console.Profile.Width = 240;

        using StringWriter diagnostics = new StringWriter();
        int exitCode = CliApplication.Run(args, console, diagnostics);
        return (exitCode, writer.ToString(), diagnostics.ToString());
    }
}
