namespace TfsSync.Cli;

/// <summary>
/// Process entry point for the <c>tfssync</c> command line tool.
/// </summary>
internal static class Program
{
    private static int Main(string[] args) => CliApplication.Run(args);
}
