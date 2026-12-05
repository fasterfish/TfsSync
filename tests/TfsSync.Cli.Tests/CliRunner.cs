using Spectre.Console;

namespace TfsSync.Cli.Tests;

internal static class CliRunner
{
    public static (int ExitCode, string Output) Run(params string[] args)
    {
        StringWriter writer = new StringWriter();
        IAnsiConsole console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            ColorSystem = ColorSystemSupport.NoColors,
            Out = new AnsiConsoleOutput(writer),
        });

        int exitCode = CliApplication.Run(args, console);
        return (exitCode, writer.ToString());
    }
}
