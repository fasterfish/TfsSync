using Spectre.Console;
using TfsSync.Cli.Infrastructure;

namespace TfsSync.Cli.Tests;

public sealed class CliInfrastructureTests
{
    [Fact]
    public async Task RunAsync_ValidateExampleManifest_ReturnsSuccess()
    {
        StringWriter writer = new();
        IAnsiConsole console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            ColorSystem = ColorSystemSupport.NoColors,
            Out = new AnsiConsoleOutput(writer),
        });
        using StringWriter diagnostics = new();

        int exitCode = await CliApplication.RunAsync(
            ["validate", Path.Combine(FindRepositoryRoot(), "examples", "01-presets-composition", "manifest.yaml")],
            TestContext.Current.CancellationToken,
            console,
            diagnostics);

        exitCode.ShouldBe(0, writer.ToString());
        writer.ToString().ShouldContain("Validation succeeded");
        diagnostics.ToString().ShouldBeEmpty();
    }

    [Fact]
    public async Task RunAsync_WithCancelledToken_WritesMessageToStderrAndReturnsRuntimeError()
    {
        StringWriter writer = new();
        IAnsiConsole console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            ColorSystem = ColorSystemSupport.NoColors,
            Out = new AnsiConsoleOutput(writer),
        });
        using StringWriter diagnostics = new();
        using CancellationTokenSource cancellation = new();
        await cancellation.CancelAsync();

        int exitCode = ExitCodes.Success;
        Exception? escaped = await Record.ExceptionAsync(async () =>
            exitCode = await CliApplication.RunAsync(
                ["validate", Path.Combine(FindRepositoryRoot(), "examples", "01-presets-composition", "manifest.yaml")],
                cancellation.Token,
                console,
                diagnostics));

        escaped.ShouldBeNull();
        exitCode.ShouldBe(ExitCodes.RuntimeError);
        diagnostics.ToString().ShouldContain("Operation cancelled.");
    }

    [Fact]
    public void TypeResolver_Dispose_DisposesServiceProvider()
    {
        DisposableProvider provider = new();
        TypeResolver resolver = new(provider);
        using (provider)
        using (resolver)
        {
            resolver.Resolve(typeof(string)).ShouldBeNull();
        }

        provider.Disposed.ShouldBeTrue();
    }

    private static string FindRepositoryRoot()
    {
        DirectoryInfo? directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "TfsSync.slnx")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("Could not locate the repository root (TfsSync.slnx).");
    }

    private sealed class DisposableProvider : IServiceProvider, IDisposable
    {
        public bool Disposed { get; private set; }

        public object? GetService(Type serviceType) => null;

        public void Dispose() => Disposed = true;
    }
}
