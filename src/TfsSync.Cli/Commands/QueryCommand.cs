using System.ComponentModel;
using TfsSync.Core.Application;
using TfsSync.Core.Application.Api;

namespace TfsSync.Cli.Commands;

/// <summary>
/// Settings for <c>tfssync query</c>.
/// </summary>
public sealed class QuerySettings : TfsConnectionSettings
{
    /// <summary>
    /// Gets or sets a raw WIQL query; mutually exclusive with the structured filter flags.
    /// </summary>
    [CommandOption("--wiql <QUERY>")]
    [Description("Raw WIQL query; mutually exclusive with --state, --type, --area, --iteration, --assigned-to, and --tag.")]
    public string? Wiql { get; set; }

    /// <summary>
    /// Gets or sets the project used to execute the WIQL query; falls back to <c>TFS_PROJECT</c>.
    /// </summary>
    [CommandOption("--project <PROJECT>")]
    [Description("Project for the WIQL execution. Falls back to TFS_PROJECT.")]
    public string? Project { get; set; }

    /// <summary>
    /// Gets or sets the <c>System.State</c> filter.
    /// </summary>
    [CommandOption("--state <STATE>")]
    [Description("Filter by System.State.")]
    public string? State { get; set; }

    /// <summary>
    /// Gets or sets the <c>System.WorkItemType</c> filter.
    /// </summary>
    [CommandOption("--type <TYPE>")]
    [Description("Filter by System.WorkItemType.")]
    public string? WorkItemType { get; set; }

    /// <summary>
    /// Gets or sets the <c>System.AreaPath</c> filter matched with <c>UNDER</c>.
    /// </summary>
    [CommandOption("--area <PATH>")]
    [Description("Filter by System.AreaPath using UNDER.")]
    public string? AreaPath { get; set; }

    /// <summary>
    /// Gets or sets the <c>System.IterationPath</c> filter matched with <c>UNDER</c>.
    /// </summary>
    [CommandOption("--iteration <PATH>")]
    [Description("Filter by System.IterationPath using UNDER.")]
    public string? IterationPath { get; set; }

    /// <summary>
    /// Gets or sets the <c>System.AssignedTo</c> filter; <c>@Me</c> is supported and must be quoted
    /// as <c>'@Me'</c> in PowerShell, which otherwise treats unquoted <c>@Me</c> as splatting.
    /// </summary>
    [CommandOption("--assigned-to <USER>")]
    [Description("Filter by System.AssignedTo (supports @Me; quote '@Me' in PowerShell).")]
    public string? AssignedTo { get; set; }

    /// <summary>
    /// Gets or sets the <c>System.Tags</c> filter matched with <c>CONTAINS</c>.
    /// </summary>
    [CommandOption("--tag <TAG>")]
    [Description("Filter by System.Tags using CONTAINS.")]
    public string? Tag { get; set; }

    /// <summary>
    /// Gets or sets the maximum number of work items to return; defaults to <c>50</c>.
    /// </summary>
    [CommandOption("--top <N>")]
    [Description("Maximum number of work items to return; must be greater than zero and defaults to 50.")]
    public int? Top { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether one JSON object is written to stdout.
    /// </summary>
    [CommandOption("--json")]
    [Description("Write one JSON object to stdout; errors go to stderr.")]
    public bool Json { get; set; }
}

/// <summary>
/// Queries work items read-only and renders a table or one JSON object.
/// </summary>
internal sealed class QueryCommand : AsyncCommand<QuerySettings>
{
    private const int DefaultTop = 50;

    private readonly StderrDiagnosticLogger _logger;
    private readonly IAnsiConsole _console;
    private readonly TextWriter _errorWriter;
    private readonly ITfsClientFactory _clientFactory;

    /// <summary>
    /// Initializes the command.
    /// </summary>
    /// <param name="logger">The opt-in diagnostic logger.</param>
    /// <param name="console">The console that receives command output.</param>
    /// <param name="errorWriter">The writer that receives errors when <c>--json</c> keeps stdout clean.</param>
    /// <param name="clientFactory">The factory that creates and releases the TFS client.</param>
    public QueryCommand(
        StderrDiagnosticLogger logger,
        IAnsiConsole console,
        TextWriter errorWriter,
        ITfsClientFactory clientFactory)
    {
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(console);
        ArgumentNullException.ThrowIfNull(errorWriter);
        ArgumentNullException.ThrowIfNull(clientFactory);

        _logger = logger;
        _console = console;
        _errorWriter = errorWriter;
        _clientFactory = clientFactory;
    }

    /// <inheritdoc />
    public override async Task<int> ExecuteAsync(
        CommandContext context,
        QuerySettings settings,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);

        _logger.IsEnabled = settings.Verbose;

        if (!TryValidate(settings, out string? project, out string? inputError))
        {
            WriteError(settings, inputError ?? "Invalid input.");
            return ExitCodes.InvalidInput;
        }

        TfsConnectionResolution connection = TfsConnectionResolver.Resolve(
            settings.Server,
            settings.Auth,
            settings.ApiVersion,
            Environment.GetEnvironmentVariable);

        if (connection.Options is null)
        {
            WriteError(settings, connection.Error ?? "Invalid TFS configuration.");
            return ExitCodes.InvalidInput;
        }

        string wiql = settings.Wiql is { } raw
            ? raw.Trim()
            : WiqlFilterBuilder.Build(project!, new WiqlFilterCriteria
            {
                State = settings.State,
                WorkItemType = settings.WorkItemType,
                AreaPath = settings.AreaPath,
                IterationPath = settings.IterationPath,
                AssignedTo = settings.AssignedTo,
                Tag = settings.Tag,
            });

        try
        {
            _logger.Log("cli", $"query: running WIQL in project {project}");
            ITfsClient client = _clientFactory.Create(connection.Options);
            try
            {
                IReadOnlyList<int> allIds = await client
                    .QueryWorkItemIdsAsync(project!, wiql, cancellationToken)
                    .ConfigureAwait(false);

                int effectiveTop = settings.Top ?? DefaultTop;
                List<int> selectedIds = [.. allIds.Take(effectiveTop)];
                bool truncated = allIds.Count > selectedIds.Count;
                _logger.Log(
                    "cli",
                    $"query: {allIds.Count} match(es), fetching {selectedIds.Count} with --top {effectiveTop}");

                IReadOnlyList<TfsWorkItem> workItems = selectedIds.Count == 0
                    ? []
                    : await client.GetWorkItemsBatchAsync(selectedIds, cancellationToken).ConfigureAwait(false);

                if (settings.Json)
                {
                    QueryRenderer.WriteJson(
                        _console,
                        project!,
                        wiql,
                        allIds.Count,
                        selectedIds.Count,
                        truncated,
                        workItems);
                }
                else
                {
                    QueryRenderer.WriteTable(_console, allIds.Count, selectedIds.Count, truncated, workItems);
                }

                return ExitCodes.Success;
            }
            finally
            {
                _clientFactory.Release(client);
            }
        }
        catch (TfsApiException exception)
        {
            WriteError(settings, exception.Message);
            return ExitCodes.RuntimeError;
        }
        catch (HttpRequestException exception)
        {
            WriteError(settings, exception.Message);
            return ExitCodes.RuntimeError;
        }
        catch (OperationCanceledException)
        {
            WriteError(settings, "Query cancelled.");
            return ExitCodes.RuntimeError;
        }
    }

    private static bool TryValidate(QuerySettings settings, out string? project, out string? error)
    {
        project = null;
        error = null;

        bool hasStructuredFilters = settings.State is not null
            || settings.WorkItemType is not null
            || settings.AreaPath is not null
            || settings.IterationPath is not null
            || settings.AssignedTo is not null
            || settings.Tag is not null;

        if (settings.Wiql is not null && hasStructuredFilters)
        {
            error = "--wiql cannot be combined with --state, --type, --area, --iteration, --assigned-to, or --tag.";
            return false;
        }

        if (settings.Wiql is not null && string.IsNullOrWhiteSpace(settings.Wiql))
        {
            error = "The --wiql query must not be blank.";
            return false;
        }

        if (settings.Top is <= 0)
        {
            error = "--top must be a positive integer.";
            return false;
        }

        project = TfsConnectionResolver.ResolveProject(settings.Project, Environment.GetEnvironmentVariable);
        if (string.IsNullOrWhiteSpace(project))
        {
            error = "A project is required. Pass --project or set TFS_PROJECT.";
            return false;
        }

        return true;
    }

    private void WriteError(QuerySettings settings, string message)
    {
        if (settings.Json)
        {
            _errorWriter.WriteLine(message);
            return;
        }

        _console.MarkupLine($"[red]{Markup.Escape(message)}[/]");
    }
}
