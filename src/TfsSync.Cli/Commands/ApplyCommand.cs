using TfsSync.Core.Application.Api;
using TfsSync.Core.Application.Html;
using TfsSync.Core.Application.Sync;
using TfsSync.Core.Infrastructure.Http;
using TfsSync.Core.Infrastructure.Yaml;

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
    /// Gets or sets a value indicating whether the plan is printed without creating or updating work items.
    /// </summary>
    [CommandOption("--dry-run")]
    public bool DryRun { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether created identifiers are written back into the manifest.
    /// </summary>
    [CommandOption("--write-back")]
    public bool WriteBack { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether identifier write-back is disabled for this run.
    /// </summary>
    [CommandOption("--no-write-back")]
    public bool NoWriteBack { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the result is written as a single JSON object.
    /// </summary>
    [CommandOption("--json")]
    public bool Json { get; set; }
}

/// <summary>
/// Creates and updates work items parent-first, isolating branch failures.
/// </summary>
internal sealed class ApplyCommand : AsyncCommand<ApplySettings>
{
    private readonly ManifestService _manifests;
    private readonly IDescriptionCanonicalizer _canonicalizer;
    private readonly StderrDiagnosticLogger _logger;

    /// <summary>
    /// Initializes the command.
    /// </summary>
    /// <param name="manifests">The manifest loader.</param>
    /// <param name="canonicalizer">The Markdown renderer.</param>
    /// <param name="logger">The opt-in diagnostic logger.</param>
    public ApplyCommand(
        ManifestService manifests,
        IDescriptionCanonicalizer canonicalizer,
        StderrDiagnosticLogger logger)
    {
        ArgumentNullException.ThrowIfNull(manifests);
        ArgumentNullException.ThrowIfNull(canonicalizer);
        ArgumentNullException.ThrowIfNull(logger);

        _manifests = manifests;
        _canonicalizer = canonicalizer;
        _logger = logger;
    }

    /// <inheritdoc />
    public override async Task<int> ExecuteAsync(
        CommandContext context,
        ApplySettings settings,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);

        IAnsiConsole console = AnsiConsole.Console;
        _logger.IsEnabled = settings.Verbose;
        _logger.Log("cli", $"apply: loading manifest '{settings.Manifest}'");

        if (settings.WriteBack && settings.NoWriteBack)
        {
            console.MarkupLine("[red]Pass either --write-back or --no-write-back, not both.[/]");
            return ExitCodes.InvalidInput;
        }

        ValidatedManifest? validated = CommandSupport.Load(
            console,
            _manifests,
            settings.Manifest,
            suppressWarnings: settings.Json);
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

        _logger.Log("cli", $"apply: plan contains {plan.Items.Count} work item(s)");

        if (settings.DryRun)
        {
            _logger.Log("cli", "apply: dry run, no TFS requests will be sent");
            return ExecuteDryRun(console, settings, validated, plan);
        }

        TfsConnectionResolution connection = ResolveConnection(settings, validated.Manifest.Tfs);

        if (connection.Options is null)
        {
            console.MarkupLine($"[red]{Markup.Escape(connection.Error ?? "Invalid TFS configuration.")}[/]");
            return ExitCodes.InvalidInput;
        }

        try
        {
            _logger.Log("cli", $"apply: executing {plan.Items.Count} work item(s)");
            using TfsHttpClient client = new TfsHttpClient(connection.Options, _logger);
            SyncExecutor executor = new SyncExecutor(client, connection.Options.BaseUrl, _logger);
            SyncExecutionResult result = await executor
                .ExecuteAsync(plan, cancellationToken)
                .ConfigureAwait(false);

            bool writeBackApplied = false;
            bool writeBack = settings.WriteBack
                || (!settings.NoWriteBack && validated.Manifest.WriteBack);

            if (writeBack)
            {
                int writeBackResult = WriteBackCreatedIds(
                    console,
                    settings,
                    validated,
                    plan,
                    result,
                    quiet: settings.Json,
                    out writeBackApplied);
                if (writeBackResult != ExitCodes.Success)
                {
                    return writeBackResult;
                }
            }

            if (settings.Json)
            {
                ApplyJsonWriter.WriteLive(console, result, writeBackApplied);
            }
            else
            {
                ReportWriter.WriteExecution(console, result);
            }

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

    private static int ExecuteDryRun(
        IAnsiConsole console,
        ApplySettings settings,
        ValidatedManifest validated,
        SyncPlan plan)
    {
        if (TfsConnectionResolver.IsUrlConfigured(
            settings.Server,
            Environment.GetEnvironmentVariable,
            validated.Manifest.Tfs.Url))
        {
            TfsConnectionResolution connection = ResolveConnection(settings, validated.Manifest.Tfs);
            if (connection.Options is null)
            {
                console.MarkupLine($"[red]{Markup.Escape(connection.Error ?? "Invalid TFS configuration.")}[/]");
                return ExitCodes.InvalidInput;
            }
        }

        if (settings.Json)
        {
            ApplyJsonWriter.WriteDryRun(console, plan);
            return ExitCodes.Success;
        }

        PlanRenderer.Write(console, plan);
        console.MarkupLine("[yellow]Dry run[/] — no TFS requests were sent.");
        return ExitCodes.Success;
    }

    private int WriteBackCreatedIds(
        IAnsiConsole console,
        ApplySettings settings,
        ValidatedManifest validated,
        SyncPlan plan,
        SyncExecutionResult result,
        bool quiet,
        out bool applied)
    {
        applied = false;
        Dictionary<string, int> createdIds = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int index = 0; index < result.Items.Count && index < plan.Items.Count; index++)
        {
            // Match on the planned operation, not only the final outcome: a create whose deferred
            // linking failed still exists in TFS, so its new id must be written back to avoid
            // creating a duplicate on the next run.
            if (plan.Items[index].Operation == SyncOperationKind.Create
                && result.Items[index].Id is { } id)
            {
                createdIds[result.Items[index].Reference] = id;
            }
        }

        if (createdIds.Count == 0)
        {
            return ExitCodes.Success;
        }

        string path = validated.Manifest.SourcePath ?? Path.GetFullPath(settings.Manifest);
        try
        {
            string yaml = File.ReadAllText(path);
            string patched = ManifestIdPatcher.Patch(yaml, createdIds);
            if (!string.Equals(yaml, patched, StringComparison.Ordinal))
            {
                File.WriteAllText(path, patched);
                _logger.Log("cli", $"apply: wrote back {createdIds.Count} created id(s) to '{path}'");
                if (!quiet)
                {
                    console.MarkupLine($"[green]Wrote back {createdIds.Count} created id(s) to {Markup.Escape(path)}.[/]");
                }
            }

            applied = true;
        }
        catch (IOException exception)
        {
            console.MarkupLine($"[red]Could not write ids back to the manifest: {Markup.Escape(exception.Message)}[/]");
            return ExitCodes.RuntimeError;
        }
        catch (UnauthorizedAccessException exception)
        {
            console.MarkupLine($"[red]Could not write ids back to the manifest: {Markup.Escape(exception.Message)}[/]");
            return ExitCodes.RuntimeError;
        }

        return ExitCodes.Success;
    }

    private static TfsConnectionResolution ResolveConnection(
        ApplySettings settings,
        TfsSettings tfs) =>
        TfsConnectionResolver.Resolve(
            settings.Server,
            settings.Auth,
            settings.ApiVersion,
            Environment.GetEnvironmentVariable,
            tfs.Url,
            tfs.Auth,
            tfs.ApiVersion);
}
