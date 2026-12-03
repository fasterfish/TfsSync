using Spectre.Console;
using Spectre.Console.Cli;
using TfsSync.Cli.Infrastructure;
using TfsSync.Cli.Services;
using TfsSync.Core.Application.Api;
using TfsSync.Core.Application.Html;
using TfsSync.Core.Application.Sync;
using TfsSync.Core.Infrastructure.Http;

namespace TfsSync.Cli.Commands;

/// <summary>
/// Settings for <c>tfssync apply</c>.
/// </summary>
public sealed class ApplySettings : TfsConnectionSettings
{
    /// <summary>
    /// Gets or sets the manifest path.
    /// </summary>
    [CommandArgument(0, "<manifest>")]
    public string Manifest { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the project override; falls back to <c>TFS_PROJECT</c> and then the manifest default.
    /// </summary>
    [CommandOption("--project <PROJECT>")]
    public string? Project { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the plan is printed without contacting TFS.
    /// </summary>
    [CommandOption("--dry-run")]
    public bool DryRun { get; set; }
}

/// <summary>
/// Creates and updates work items parent-first, isolating branch failures.
/// </summary>
internal sealed class ApplyCommand : AsyncCommand<ApplySettings>
{
    private readonly ManifestService _manifests;
    private readonly IDescriptionCanonicalizer _canonicalizer;

    /// <summary>
    /// Initializes the command.
    /// </summary>
    /// <param name="manifests">The manifest loader.</param>
    /// <param name="canonicalizer">The Markdown renderer.</param>
    public ApplyCommand(
        ManifestService manifests,
        IDescriptionCanonicalizer canonicalizer)
    {
        ArgumentNullException.ThrowIfNull(manifests);
        ArgumentNullException.ThrowIfNull(canonicalizer);

        _manifests = manifests;
        _canonicalizer = canonicalizer;
    }

    /// <inheritdoc />
    public override async Task<int> ExecuteAsync(
        CommandContext context,
        ApplySettings settings,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);

        IAnsiConsole console = AnsiConsole.Console;

        ValidatedManifest? validated = CommandSupport.Load(console, _manifests, settings.Manifest);
        if (validated is null)
        {
            return ExitCodes.InvalidInput;
        }

        string? project = TfsConnectionResolver.ResolveProject(
            settings.Project,
            Environment.GetEnvironmentVariable);

        SyncPlan? plan = CommandSupport.CreatePlan(
            console,
            validated,
            project,
            _canonicalizer);

        if (plan is null)
        {
            return ExitCodes.InvalidInput;
        }

        if (settings.DryRun)
        {
            PlanRenderer.Write(console, plan);
            console.MarkupLine("[yellow]Dry run[/] — no TFS requests were sent.");
            return ExitCodes.Success;
        }

        TfsConnectionResolution connection = TfsConnectionResolver.Resolve(
            settings.Server,
            settings.Auth,
            settings.ApiVersion,
            Environment.GetEnvironmentVariable);

        if (connection.Options is null)
        {
            console.MarkupLine($"[red]{Markup.Escape(connection.Error ?? "Invalid TFS configuration.")}[/]");
            return ExitCodes.InvalidInput;
        }

        try
        {
            using var client = new TfsHttpClient(connection.Options);
            var executor = new SyncExecutor(client, connection.Options.BaseUrl);
            SyncExecutionResult result = await executor
                .ExecuteAsync(plan, cancellationToken)
                .ConfigureAwait(false);

            ReportWriter.WriteExecution(console, result);
            return result.HasFailures ? ExitCodes.RuntimeError : ExitCodes.Success;
        }
        catch (TfsApiException exception)
        {
            console.MarkupLine($"[red]{Markup.Escape(exception.Message)}[/]");
            return ExitCodes.RuntimeError;
        }
        catch (HttpRequestException exception)
        {
            console.MarkupLine($"[red]{Markup.Escape(exception.Message)}[/]");
            return ExitCodes.RuntimeError;
        }
        catch (OperationCanceledException)
        {
            console.MarkupLine("[yellow]Apply cancelled.[/]");
            return ExitCodes.RuntimeError;
        }
    }
}
