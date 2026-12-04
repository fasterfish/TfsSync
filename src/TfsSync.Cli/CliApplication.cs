using Microsoft.Extensions.DependencyInjection;
using TfsSync.Cli.Commands;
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
    /// <returns>A deterministic exit code: <c>0</c> success, <c>1</c> runtime failure, <c>2</c> invalid input or configuration.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="args"/> is <see langword="null"/>.</exception>
    public static int Run(string[] args, IAnsiConsole? console = null)
    {
        ArgumentNullException.ThrowIfNull(args);

        IAnsiConsole resolvedConsole = console ?? AnsiConsole.Console;
        IAnsiConsole previous = AnsiConsole.Console;
        AnsiConsole.Console = resolvedConsole;
        try
        {
            var services = new ServiceCollection();
            services.AddSingleton<IHtmlTransformer, HtmlTransformer>();
            services.AddSingleton<IDescriptionCanonicalizer, MarkdownCanonicalizer>();
            services.AddSingleton<ManifestService>();

            var app = new CommandApp(new TypeRegistrar(services));
            app.Configure(config =>
            {
                config.SetApplicationName("tfssync");
                config.SetExceptionHandler((exception, _) =>
                {
                    resolvedConsole.MarkupLine($"[red]{Markup.Escape(exception.Message)}[/]");
                    return ExitCodes.RuntimeError;
                });

                config.AddCommand<ValidateCommand>("validate")
                    .WithDescription("Validates a manifest and resolves its cascading presets.")
                    .WithExample("validate", "examples/manifest.yaml");

                config.AddCommand<RenderHtmlCommand>("render-html")
                    .WithDescription("Renders Markdown or a manifest description to canonical TFS HTML.")
                    .WithExample("render-html", "docs/design.md", "--profile", "inline-styled");

                config.AddCommand<PlanCommand>("plan")
                    .WithDescription("Prints the deterministic create/update/link execution plan.")
                    .WithExample("plan", "examples/manifest.yaml");

                config.AddCommand<ApplyCommand>("apply")
                    .WithDescription("Creates and updates work items in parent-first order.")
                    .WithExample("apply", "examples/manifest.yaml", "--dry-run")
                    .WithExample(
                        "apply",
                        "examples/manifest.yaml",
                        "--url",
                        "https://dev.azure.com/org/",
                        "--project",
                        "MyProject");

                config.AddCommand<InspectCommand>("inspect")
                    .WithDescription("Fetches a work item and prints its fields and relations.")
                    .WithExample(
                        "inspect",
                        "42",
                        "--url",
                        "https://tfs.local/tfs/DefaultCollection/",
                        "--project",
                        "MyProject");
            });

            return app.Run(args);
        }
        catch (CommandAppException exception)
        {
            resolvedConsole.MarkupLine($"[red]{Markup.Escape(exception.Message)}[/]");
            return ExitCodes.InvalidInput;
        }
        finally
        {
            AnsiConsole.Console = previous;
        }
    }
}
