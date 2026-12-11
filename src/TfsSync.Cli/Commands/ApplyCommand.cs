using System.ComponentModel;
using TfsSync.Core.Application.Api;
using TfsSync.Core.Application.Html;
using TfsSync.Core.Application.Sync;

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
    /// Gets or sets a value indicating whether <c>--dry-run</c> compares the plan with the live TFS state.
    /// </summary>
    [CommandOption("--online")]
    [Description(
        "With --dry-run, queries the current TFS state read-only and reports the live diff; "
        + "without --dry-run the command exits 2.")]
    public bool Online { get; set; }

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

    /// <summary>
    /// Gets or sets the repeatable manifest variable overrides.
    /// </summary>
    [CommandOption("--var <KEY=VALUE>")]
    [Description("Override a manifest variable (KEY=VALUE); repeat for multiple variables.")]
    public string[]? Vars { get; set; }

    /// <summary>
    /// Gets or sets the local ids or numeric TFS ids that restrict the run.
    /// </summary>
    [CommandOption("--only <IDS>")]
    [Description("Apply or preview only the named local ids or numeric TFS ids (comma-separated or repeated).")]
    public string[]? Only { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether <c>--only</c> also includes in-manifest descendants.
    /// </summary>
    [CommandOption("--with-children")]
    [Description("With --only, also include in-manifest descendants of the selected items.")]
    public bool WithChildren { get; set; }
}

/// <summary>
/// Creates and updates work items parent-first, isolating branch failures.
/// </summary>
internal sealed partial class ApplyCommand : AsyncCommand<ApplySettings>
{
    private readonly ManifestService _manifests;
    private readonly IDescriptionCanonicalizer _canonicalizer;
    private readonly ITfsClientFactory _clientFactory;
    private readonly StderrDiagnosticLogger _logger;
    private readonly IAnsiConsole _console;
    private readonly IAnsiConsole _errorConsole;

    /// <summary>
    /// Initializes the command.
    /// </summary>
    /// <param name="manifests">The manifest loader.</param>
    /// <param name="canonicalizer">The Markdown renderer.</param>
    /// <param name="clientFactory">The factory that creates and releases the TFS client.</param>
    /// <param name="logger">The opt-in diagnostic logger.</param>
    /// <param name="console">The console that receives machine-readable output.</param>
    /// <param name="errorWriter">The writer that receives human-readable errors in JSON mode.</param>
    public ApplyCommand(
        ManifestService manifests,
        IDescriptionCanonicalizer canonicalizer,
        ITfsClientFactory clientFactory,
        StderrDiagnosticLogger logger,
        IAnsiConsole console,
        TextWriter errorWriter)
    {
        ArgumentNullException.ThrowIfNull(manifests);
        ArgumentNullException.ThrowIfNull(canonicalizer);
        ArgumentNullException.ThrowIfNull(clientFactory);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(console);
        ArgumentNullException.ThrowIfNull(errorWriter);

        _manifests = manifests;
        _canonicalizer = canonicalizer;
        _clientFactory = clientFactory;
        _logger = logger;
        _console = console;
        _errorConsole = AnsiConsole.Create(new AnsiConsoleSettings
        {
            ColorSystem = ColorSystemSupport.NoColors,
            Out = new AnsiConsoleOutput(errorWriter),
        });
    }

    /// <inheritdoc />
    public override async Task<int> ExecuteAsync(
        CommandContext context,
        ApplySettings settings,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);

        IAnsiConsole messages = settings.Json ? _errorConsole : _console;
        _logger.IsEnabled = settings.Verbose;
        _logger.Log("cli", $"apply: loading manifest '{settings.Manifest}'");

        if (settings.WriteBack && settings.NoWriteBack)
        {
            messages.MarkupLine("[red]Pass either --write-back or --no-write-back, not both.[/]");
            return ExitCodes.InvalidInput;
        }

        if (settings.Online && !settings.DryRun)
        {
            messages.MarkupLine("[red]--online requires --dry-run; live apply never reads a diff.[/]");
            return ExitCodes.InvalidInput;
        }

        if (settings.WithChildren && (settings.Only is null || settings.Only.Length == 0))
        {
            messages.MarkupLine("[red]--with-children requires --only.[/]");
            return ExitCodes.InvalidInput;
        }

        ValidatedManifest? validated = CommandSupport.Load(
            messages,
            _manifests,
            settings.Manifest,
            settings.Vars,
            suppressWarnings: settings.Json);
        if (validated is null)
        {
            return ExitCodes.InvalidInput;
        }

        string? project = TfsConnectionResolver.ResolveProject(
            settings.Project,
            Environment.GetEnvironmentVariable);

        SyncPlan? plan = CommandSupport.CreatePlan(
            messages,
            validated,
            project,
            _canonicalizer);

        if (plan is null)
        {
            return ExitCodes.InvalidInput;
        }

        if (settings.Only is { Length: > 0 })
        {
            Result<SyncPlan> selection = SyncPlanSelector.Select(plan, settings.Only, settings.WithChildren);
            if (selection.IsFailure)
            {
                ReportWriter.WriteIssues(messages, selection.Issues);
                messages.MarkupLine("[red]Invalid --only selection.[/]");
                return ExitCodes.InvalidInput;
            }

            plan = selection.Value;
        }

        _logger.Log("cli", $"apply: plan contains {plan.Items.Count} work item(s)");

        if (settings.DryRun)
        {
            if (settings.Online)
            {
                return await ExecuteOnlineDryRunAsync(messages, settings, validated, plan, cancellationToken)
                    .ConfigureAwait(false);
            }

            _logger.Log("cli", "apply: dry run, no TFS requests will be sent");
            return ExecuteDryRun(_console, messages, settings, validated, plan);
        }

        TfsConnectionResolution connection = ResolveConnection(settings, validated.Manifest.Tfs);

        if (connection.Options is null)
        {
            messages.MarkupLine($"[red]{Markup.Escape(connection.Error ?? "Invalid TFS configuration.")}[/]");
            return ExitCodes.InvalidInput;
        }

        try
        {
            _logger.Log("cli", $"apply: executing {plan.Items.Count} work item(s)");
            ITfsClient client = _clientFactory.Create(connection.Options);
            try
            {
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
                        messages,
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
                    ApplyJsonWriter.WriteLive(_console, result, writeBackApplied);
                }
                else
                {
                    ReportWriter.WriteExecution(_console, result);
                }

                return result.HasFailures ? ExitCodes.RuntimeError : ExitCodes.Success;
            }
            finally
            {
                _clientFactory.Release(client);
            }
        }
        catch (TfsApiException exception)
        {
            messages.MarkupLine($"[red]{Markup.Escape(exception.Message)}[/]");
            return ExitCodes.RuntimeError;
        }
        catch (HttpRequestException exception)
        {
            messages.MarkupLine($"[red]{Markup.Escape(exception.Message)}[/]");
            return ExitCodes.RuntimeError;
        }
        catch (OperationCanceledException)
        {
            messages.MarkupLine("[yellow]Apply cancelled.[/]");
            return ExitCodes.RuntimeError;
        }
    }

    private static int ExecuteDryRun(
        IAnsiConsole outputConsole,
        IAnsiConsole messages,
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
                messages.MarkupLine($"[red]{Markup.Escape(connection.Error ?? "Invalid TFS configuration.")}[/]");
                return ExitCodes.InvalidInput;
            }
        }

        if (settings.Json)
        {
            ApplyJsonWriter.WriteDryRun(outputConsole, plan);
            return ExitCodes.Success;
        }

        PlanRenderer.Write(outputConsole, plan);
        outputConsole.MarkupLine("[yellow]Dry run[/] — no TFS requests were sent.");
        return ExitCodes.Success;
    }

    private async Task<int> ExecuteOnlineDryRunAsync(
        IAnsiConsole messages,
        ApplySettings settings,
        ValidatedManifest validated,
        SyncPlan plan,
        CancellationToken cancellationToken)
    {
        TfsConnectionResolution connection = ResolveConnection(settings, validated.Manifest.Tfs);
        if (connection.Options is null)
        {
            messages.MarkupLine($"[red]{Markup.Escape(connection.Error ?? "Invalid TFS configuration.")}[/]");
            return ExitCodes.InvalidInput;
        }

        try
        {
            _logger.Log("cli", "apply: online dry run, reading current TFS state");
            ITfsClient client = _clientFactory.Create(connection.Options);
            try
            {
                OnlinePlanEvaluator evaluator = new OnlinePlanEvaluator(client, _logger);
                OnlinePlanEvaluation evaluation = await evaluator
                    .EvaluateAsync(plan, cancellationToken)
                    .ConfigureAwait(false);

                if (settings.Json)
                {
                    ApplyJsonWriter.WriteOnlineDryRun(_console, evaluation);
                }
                else
                {
                    PlanRenderer.WriteOnline(_console, evaluation);
                    _console.MarkupLine(
                        "[yellow]Online dry run[/] — read current TFS state; no changes were written.");
                }

                return evaluation.HasErrors ? ExitCodes.RuntimeError : ExitCodes.Success;
            }
            finally
            {
                _clientFactory.Release(client);
            }
        }
        catch (TfsApiException exception)
        {
            messages.MarkupLine($"[red]{Markup.Escape(exception.Message)}[/]");
            return ExitCodes.RuntimeError;
        }
        catch (HttpRequestException exception)
        {
            messages.MarkupLine($"[red]{Markup.Escape(exception.Message)}[/]");
            return ExitCodes.RuntimeError;
        }
        catch (OperationCanceledException)
        {
            messages.MarkupLine("[yellow]Apply cancelled.[/]");
            return ExitCodes.RuntimeError;
        }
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
