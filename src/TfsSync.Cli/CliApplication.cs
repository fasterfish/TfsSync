using System.Reflection;
using System.Runtime.ExceptionServices;
using Microsoft.Extensions.DependencyInjection;
using TfsSync.Cli.Commands;
using TfsSync.Core.Application;
using TfsSync.Core.Application.Html;
using TfsSync.Core.Infrastructure.Markdown;

namespace TfsSync.Cli;

/// <summary>
/// Composes and runs the <c>tfssync</c> command line application.
/// </summary>
public static class CliApplication
{
    /// <summary>
    /// Runs the command line application.
    /// </summary>
    /// <param name="args">The command line arguments.</param>
    /// <param name="console">The console that receives command output; defaults to <see cref="AnsiConsole.Console"/>.</param>
    /// <param name="diagnostics">
    /// The writer that receives opt-in <c>--verbose</c> diagnostics; defaults to <see cref="Console.Error"/>.
    /// </param>
    /// <returns>A deterministic exit code: <c>0</c> success, <c>1</c> runtime failure, <c>2</c> invalid input or configuration.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="args"/> is <see langword="null"/>.</exception>
    public static int Run(string[] args, IAnsiConsole? console = null, TextWriter? diagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(args);

        return RunSync(args, console ?? AnsiConsole.Console, diagnostics ?? Console.Error);
    }

    /// <summary>
    /// Runs the command line application asynchronously so <see cref="Console.CancelKeyPress"/> can
    /// cancel in-flight work.
    /// </summary>
    /// <param name="args">The command line arguments.</param>
    /// <param name="cancellationToken">The token that cancels the running command.</param>
    /// <param name="console">The console that receives command output; defaults to <see cref="AnsiConsole.Console"/>.</param>
    /// <param name="diagnostics">
    /// The writer that receives opt-in <c>--verbose</c> diagnostics; defaults to <see cref="Console.Error"/>.
    /// </param>
    /// <returns>A deterministic exit code: <c>0</c> success, <c>1</c> runtime failure, <c>2</c> invalid input or configuration.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="args"/> is <see langword="null"/>.</exception>
    public static async Task<int> RunAsync(
        string[] args,
        CancellationToken cancellationToken,
        IAnsiConsole? console = null,
        TextWriter? diagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(args);

        IAnsiConsole resolvedConsole = console ?? AnsiConsole.Console;
        TextWriter errorWriter = diagnostics ?? Console.Error;
        CommandApp? app = null;
        try
        {
            app = CreateApp(resolvedConsole, errorWriter);
            return await app.RunAsync(args, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            await errorWriter.WriteLineAsync("Operation cancelled.".AsMemory(), CancellationToken.None).ConfigureAwait(false);
            return ExitCodes.RuntimeError;
        }
        catch (CommandAppException exception)
        {
            return HandleCommandAppException(app, args, resolvedConsole, exception);
        }
    }

    private static int RunSync(string[] args, IAnsiConsole resolvedConsole, TextWriter errorWriter)
    {
        CommandApp? app = null;
        try
        {
            app = CreateApp(resolvedConsole, errorWriter);
            return app.Run(args);
        }
        catch (OperationCanceledException)
        {
            errorWriter.WriteLine("Operation cancelled.");
            return ExitCodes.RuntimeError;
        }
        catch (CommandAppException exception)
        {
            return HandleCommandAppException(app, args, resolvedConsole, exception);
        }
    }

    private static CommandApp CreateApp(IAnsiConsole resolvedConsole, TextWriter errorWriter)
    {
        StderrDiagnosticLogger diagnosticLogger = new(errorWriter);
        ServiceCollection services = new ServiceCollection();
        services.AddSingleton<IAnsiConsole>(resolvedConsole);
        services.AddSingleton(errorWriter);
        services.AddSingleton(diagnosticLogger);
        services.AddSingleton<IDiagnosticLogger>(diagnosticLogger);
        services.AddSingleton<ITfsClientFactory, TfsClientFactory>();
        services.AddSingleton<IHtmlTransformer, HtmlTransformer>();
        services.AddSingleton<IHtmlToMarkdownConverter, HtmlToMarkdownConverter>();
        services.AddSingleton<IDescriptionCanonicalizer, MarkdownCanonicalizer>();
        services.AddSingleton<ManifestService>();

        CommandApp app = new CommandApp(new TypeRegistrar(services));
        ConfigureApp(app, resolvedConsole);
        return app;
    }

    private static void ConfigureApp(CommandApp app, IAnsiConsole resolvedConsole)
    {
        app.Configure(config =>
        {
            config.ConfigureConsole(resolvedConsole);
            config.UseStrictParsing();
            config.SetApplicationName("tfssync");
            config.SetApplicationVersion(ResolveVersion());
            config.SetExceptionHandler((exception, _) =>
            {
                if (exception is CommandAppException or OperationCanceledException)
                {
                    ExceptionDispatchInfo.Capture(exception).Throw();
                }

                resolvedConsole.MarkupLine($"[red]{Markup.Escape(exception.Message)}[/]");
                return ExitCodes.RuntimeError;
            });

            config.AddCommand<ValidateCommand>("validate")
                .WithDescription("Validates a manifest and resolves its cascading presets.")
                .WithExample("validate", "examples/01-presets-composition/manifest.yaml");

            config.AddCommand<RenderHtmlCommand>("render-html")
                .WithDescription("Renders Markdown or a manifest description to canonical TFS HTML.")
                .WithExample("render-html", "docs/design.md", "--profile", "inline-styled");

            config.AddCommand<ApplyCommand>("apply")
                .WithDescription("Creates and updates work items in parent-first order.")
                .WithExample("apply", "examples/01-presets-composition/manifest.yaml", "--dry-run")
                .WithExample(
                    "apply",
                    "examples/01-presets-composition/manifest.yaml",
                    "--dry-run",
                    "--online")
                .WithExample(
                    "apply",
                    "examples/01-presets-composition/manifest.yaml",
                    "--url",
                    "https://dev.azure.com/org/",
                    "--project",
                    "MyProject")
                .WithExample(
                    "apply",
                    "examples/07-vars-and-template/manifest.yaml",
                    "--dry-run",
                    "--var",
                    "sprint=Sprint-43")
                .WithExample(
                    "apply",
                    "examples/07-vars-and-template/manifest.yaml",
                    "--dry-run",
                    "--only",
                    "release-epic",
                    "--with-children");

            config.AddCommand<InspectCommand>("inspect")
                .WithDescription("Fetches a work item and prints its fields and relations.")
                .WithExample(
                    "inspect",
                    "42",
                    "--url",
                    "https://tfs.local/tfs/DefaultCollection/")
                .WithExample("inspect", "42", "--yaml", "--markdown");

            config.AddCommand<PullCommand>("pull")
                .WithDescription("Pulls work items, subtrees, or WIQL results into a v0.8 YAML manifest.")
                .WithExample(
                    "pull",
                    "4240",
                    "--markdown",
                    "--output",
                    "manifest.yaml")
                .WithExample(
                    "pull",
                    "--wiql",
                    "SELECT [System.Id] FROM WorkItems WHERE [System.State] = 'Active'",
                    "--project",
                    "MyProject",
                    "--markdown")
                .WithExample(
                    "pull",
                    "4240",
                    "--as-template",
                    "--markdown",
                    "--output",
                    "template.yaml");

            config.AddCommand<QueryCommand>("query")
                .WithDescription("Queries work items read-only and prints a table or JSON.")
                .WithExample(
                    "query",
                    "--state",
                    "Active",
                    "--type",
                    "Bug",
                    "--project",
                    "MyProject")
                .WithExample(
                    "query",
                    "--wiql",
                    "SELECT [System.Id] FROM WorkItems WHERE [System.State] = 'Active'",
                    "--project",
                    "MyProject",
                    "--json");

            config.AddCommand<InitCommand>("init")
                .WithDescription("Scaffolds a manifest and optional presets directory offline.")
                .WithExample("init")
                .WithExample("init", "./sprint", "--project", "MyProject", "--with-presets");
        });
    }

    private static int HandleCommandAppException(
        CommandApp? app,
        string[] args,
        IAnsiConsole resolvedConsole,
        CommandAppException exception)
    {
        if (exception.Pretty is not null)
        {
            resolvedConsole.Write(exception.Pretty);
        }
        else
        {
            resolvedConsole.MarkupLine($"[red]{Markup.Escape(exception.Message)}[/]");
            WriteCommandHelp(app, args);
        }

        return ExitCodes.InvalidInput;
    }

    private static string ResolveVersion()
    {
        Assembly assembly = typeof(CliApplication).Assembly;
        string? informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrEmpty(informational))
        {
            int metadataStart = informational.IndexOf('+');
            return metadataStart >= 0 ? informational[..metadataStart] : informational;
        }

        return assembly.GetName().Version?.ToString(3) ?? "0.0.0";
    }

    private static void WriteCommandHelp(CommandApp? app, string[] args)
    {
        if (app is null)
        {
            return;
        }

        string? command = args.FirstOrDefault(static argument => argument.Length > 0 && argument[0] != '-');
        if (string.IsNullOrEmpty(command))
        {
            return;
        }

        try
        {
            app.Run([command, "--help"]);
        }
        catch (CommandAppException)
        {
            // Help rendering must never hide the original parse error.
        }
    }
}
