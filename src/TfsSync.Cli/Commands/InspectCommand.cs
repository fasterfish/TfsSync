using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using TfsSync.Core.Application;
using TfsSync.Core.Application.Api;
using TfsSync.Core.Application.Html;
using TfsSync.Core.Infrastructure.Yaml;

namespace TfsSync.Cli.Commands;

/// <summary>
/// Settings for <c>tfssync inspect</c>.
/// </summary>
public sealed class InspectSettings : TfsConnectionSettings
{
    /// <summary>
    /// Gets or sets the numeric work item identifier.
    /// </summary>
    [CommandArgument(0, "<id>")]
    [Description("Numeric work item identifier.")]
    public int Id { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a single-item v0.8 YAML manifest is written to stdout.
    /// </summary>
    [CommandOption("--yaml")]
    [Description("Emit a single-item v0.8 YAML manifest on stdout instead of a table.")]
    public bool Yaml { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the HTML description is converted to Markdown in YAML output.
    /// </summary>
    [CommandOption("--markdown")]
    [Description("Convert HTML descriptions to Markdown when used with --yaml.")]
    public bool Markdown { get; set; }

    /// <summary>
    /// Gets or sets the comma-separated field selectors applied to table and YAML output.
    /// </summary>
    [CommandOption("--fields <LIST>")]
    [Description("Comma-separated field names or trailing-wildcard masks (for example Custom.*,Microsoft.VSTS.*).")]
    public string? Fields { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether system, audit, and read-only fields are kept.
    /// </summary>
    [CommandOption("--all-fields")]
    [Description("Include system, audit, and read-only fields that are hidden by default.")]
    public bool AllFields { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the server read-only field metadata is queried and applied.
    /// </summary>
    [CommandOption("--skip-server-readonly")]
    [Description("Query project field metadata (_apis/wit/fields) and hide fields the server marks read-only.")]
    public bool SkipServerReadOnly { get; set; }
}

/// <summary>
/// Fetches a work item and prints its fields and relations.
/// </summary>
internal sealed class InspectCommand : AsyncCommand<InspectSettings>
{
    private readonly StderrDiagnosticLogger _logger;
    private readonly IAnsiConsole _console;
    private readonly ITfsClientFactory _clientFactory;
    private readonly IHtmlToMarkdownConverter _markdownConverter;

    /// <summary>
    /// Initializes the command.
    /// </summary>
    /// <param name="logger">The opt-in diagnostic logger.</param>
    /// <param name="console">The console that receives command output.</param>
    /// <param name="clientFactory">The factory that creates the TFS client.</param>
    /// <param name="markdownConverter">The HTML-to-Markdown converter used by <c>--markdown</c>.</param>
    public InspectCommand(
        StderrDiagnosticLogger logger,
        IAnsiConsole console,
        ITfsClientFactory clientFactory,
        IHtmlToMarkdownConverter markdownConverter)
    {
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(console);
        ArgumentNullException.ThrowIfNull(clientFactory);
        ArgumentNullException.ThrowIfNull(markdownConverter);

        _logger = logger;
        _console = console;
        _clientFactory = clientFactory;
        _markdownConverter = markdownConverter;
    }

    /// <inheritdoc />
    public override async Task<int> ExecuteAsync(
        CommandContext context,
        InspectSettings settings,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);

        _logger.IsEnabled = settings.Verbose;

        if (settings.Id <= 0)
        {
            _console.MarkupLine("[red]The work item id must be a positive integer.[/]");
            return ExitCodes.InvalidInput;
        }

        if (settings.Markdown && !settings.Yaml)
        {
            _console.MarkupLine("[red]--markdown requires --yaml.[/]");
            return ExitCodes.InvalidInput;
        }

        _logger.Log("cli", $"inspect: resolving connection for work item #{settings.Id}");

        TfsConnectionResolution connection = TfsConnectionResolver.Resolve(
            settings.Server,
            settings.Auth,
            settings.ApiVersion,
            Environment.GetEnvironmentVariable);

        if (connection.Options is null)
        {
            _console.MarkupLine($"[red]{Markup.Escape(connection.Error ?? "Invalid TFS configuration.")}[/]");
            return ExitCodes.InvalidInput;
        }

        try
        {
            _logger.Log("cli", $"inspect: fetching work item #{settings.Id}");
            ITfsClient client = _clientFactory.Create(connection.Options);
            try
            {
                TfsWorkItem workItem = await client
                    .GetWorkItemAsync(settings.Id, cancellationToken)
                    .ConfigureAwait(false);

                _logger.Log("cli", $"inspect: received work item #{workItem.Id} rev {workItem.Rev}");
                IReadOnlySet<string>? serverReadOnlyFields = settings.SkipServerReadOnly
                    ? await GetServerReadOnlyFieldsAsync(client, workItem, cancellationToken).ConfigureAwait(false)
                    : null;
                IReadOnlyDictionary<string, string> selectedFields = WorkItemFieldSelector.Select(
                    workItem.Fields,
                    settings.Fields,
                    settings.AllFields,
                    serverReadOnlyFields);

                if (settings.Yaml)
                {
                    string yaml = WorkItemManifestExporter.Export(
                        workItem,
                        selectedFields,
                        settings.Markdown ? _markdownConverter : null);
                    TextWriter writer = _console.Profile.Out.Writer;
                    await writer.WriteAsync(yaml.AsMemory(), cancellationToken).ConfigureAwait(false);
                    await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    WorkItemWriter.Write(_console, workItem, selectedFields);
                }
            }
            finally
            {
                _clientFactory.Release(client);
            }

            return ExitCodes.Success;
        }
        catch (TfsApiException exception)
        {
            _console.MarkupLine($"[red]{Markup.Escape(exception.Message)}[/]");
            return ExitCodes.RuntimeError;
        }
        catch (HttpRequestException exception)
        {
            _console.MarkupLine($"[red]{Markup.Escape(exception.Message)}[/]");
            return ExitCodes.RuntimeError;
        }
        catch (OperationCanceledException)
        {
            _console.MarkupLine("[yellow]Inspect cancelled.[/]");
            return ExitCodes.RuntimeError;
        }
    }

    private async Task<IReadOnlySet<string>> GetServerReadOnlyFieldsAsync(
        ITfsClient client,
        TfsWorkItem workItem,
        CancellationToken cancellationToken)
    {
        if (!TryGetField(workItem, "System.TeamProject", out string? project))
        {
            _logger.Log("cli", "inspect: work item project is missing; skipping server read-only lookup");
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        _logger.Log("cli", $"inspect: querying read-only fields for project {project}");
        IReadOnlySet<string> readOnlyFields = await client
            .GetReadOnlyFieldReferencesAsync(project, cancellationToken)
            .ConfigureAwait(false);
        _logger.Log("cli", $"inspect: server reports {readOnlyFields.Count} read-only fields");
        return readOnlyFields;
    }

    private static bool TryGetField(TfsWorkItem workItem, string name, [NotNullWhen(true)] out string? value)
    {
        if (workItem.Fields.TryGetValue(name, out string? fieldValue) && !string.IsNullOrWhiteSpace(fieldValue))
        {
            value = fieldValue;
            return true;
        }

        value = null;
        return false;
    }
}
