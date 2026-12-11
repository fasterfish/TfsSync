using System.ComponentModel;
using System.Globalization;
using System.Text;
using TfsSync.Core.Application;
using TfsSync.Core.Application.Api;
using TfsSync.Core.Application.Html;
using TfsSync.Core.Infrastructure.Yaml;

namespace TfsSync.Cli.Commands;

/// <summary>
/// Settings for <c>tfssync pull</c>.
/// </summary>
public sealed class PullSettings : TfsConnectionSettings
{
    /// <summary>
    /// Gets or sets the root work item identifier whose subtree is pulled.
    /// </summary>
    [CommandArgument(0, "[id]")]
    [Description("Root work item id; pulls the item with its child subtree at unlimited depth unless --depth is set.")]
    public int? Id { get; set; }

    /// <summary>
    /// Gets or sets the comma-separated list of work item identifiers.
    /// </summary>
    [CommandOption("--ids <LIST>")]
    [Description("Comma-separated positive work item ids; defaults to --depth 0.")]
    public string? Ids { get; set; }

    /// <summary>
    /// Gets or sets the WIQL query that selects the work item identifiers.
    /// </summary>
    [CommandOption("--wiql <QUERY>")]
    [Description("WIQL query that selects the work item ids; defaults to --depth 0 and requires a project.")]
    public string? Wiql { get; set; }

    /// <summary>
    /// Gets or sets the project used by <c>--wiql</c>; falls back to <c>TFS_PROJECT</c>.
    /// </summary>
    [CommandOption("--project <PROJECT>")]
    [Description("Project for --wiql. Falls back to TFS_PROJECT.")]
    public string? Project { get; set; }

    /// <summary>
    /// Gets or sets the maximum child traversal depth; falls back to unlimited for <c>[id]</c> and <c>0</c> otherwise.
    /// </summary>
    [CommandOption("--depth <N>")]
    [Description("Maximum child traversal depth (>= 0); unlimited for [[id]] and 0 for --ids/--wiql unless set.")]
    public int? Depth { get; set; }

    /// <summary>
    /// Gets or sets the output path; when omitted the YAML manifest is written to stdout.
    /// </summary>
    [CommandOption("-o|--output <PATH>")]
    [Description("Write the exported YAML atomically to a file instead of stdout.")]
    public string? Output { get; set; }

    /// <summary>
    /// Gets or sets the comma-separated field names or trailing-wildcard masks.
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
    /// Gets or sets a value indicating whether project read-only field metadata is queried and applied.
    /// </summary>
    [CommandOption("--skip-server-readonly")]
    [Description("Query project field metadata (_apis/wit/fields) per project and hide fields the server marks read-only.")]
    public bool SkipServerReadOnly { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether HTML descriptions are exported as Markdown.
    /// </summary>
    [CommandOption("--markdown")]
    [Description("Convert HTML descriptions to Markdown and omit htmlProfile: plain.")]
    public bool Markdown { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether shared fields stay on each item instead of <c>defaults.fields</c>.
    /// </summary>
    [CommandOption("--no-defaults")]
    [Description("Keep shared fields on each item instead of extracting defaults.fields.")]
    public bool NoDefaults { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the export is a reusable template with local string ids.
    /// </summary>
    [CommandOption("--as-template")]
    [Description("Export as a reusable template with local string ids, rewritten internal links, and writeBack: false.")]
    public bool AsTemplate { get; set; }
}

/// <summary>
/// Pulls work items, subtrees, or WIQL results into a v0.8 YAML manifest.
/// </summary>
internal sealed class PullCommand : AsyncCommand<PullSettings>
{
    private const string TeamProjectField = "System.TeamProject";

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
    public PullCommand(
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
        PullSettings settings,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);

        _logger.IsEnabled = settings.Verbose;

        if (!TryValidate(settings, out List<int>? ids, out string? wiqlProject, out string? inputError))
        {
            _console.MarkupLine($"[red]{Markup.Escape(inputError ?? "Invalid input.")}[/]");
            return ExitCodes.InvalidInput;
        }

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
            _logger.Log("cli", "pull: resolving the source work items");
            ITfsClient client = _clientFactory.Create(connection.Options);
            try
            {
                List<int> rootIds;
                int? effectiveMaxDepth;
                if (settings.Id is { } rootId)
                {
                    rootIds = [rootId];
                    effectiveMaxDepth = settings.Depth;
                }
                else if (ids is not null)
                {
                    rootIds = ids;
                    effectiveMaxDepth = settings.Depth ?? 0;
                }
                else
                {
                    IReadOnlyList<int> queried = await client
                        .QueryWorkItemIdsAsync(wiqlProject!, settings.Wiql!, cancellationToken)
                        .ConfigureAwait(false);
                    rootIds = [.. queried];
                    effectiveMaxDepth = settings.Depth ?? 0;
                }

                IReadOnlyList<TfsWorkItem> workItems = rootIds.Count == 0
                    ? []
                    : await new WorkItemTreeLoader(client, _logger)
                        .LoadAsync(rootIds, effectiveMaxDepth, cancellationToken)
                        .ConfigureAwait(false);

                Dictionary<string, IReadOnlySet<string>> readOnlyByProject = await LoadReadOnlyFieldsAsync(
                    client,
                    workItems,
                    settings.SkipServerReadOnly,
                    cancellationToken).ConfigureAwait(false);

                string yaml = WorkItemManifestExporter.ExportMany(
                    workItems,
                    item => WorkItemFieldSelector.Select(
                        item.Fields,
                        settings.Fields,
                        settings.AllFields,
                        FindReadOnlyFields(readOnlyByProject, item)),
                    settings.Markdown ? _markdownConverter : null,
                    extractDefaults: !settings.NoDefaults,
                    asTemplate: settings.AsTemplate);

                if (!string.IsNullOrWhiteSpace(settings.Output))
                {
                    await WriteToFileAsync(settings.Output, yaml, workItems.Count, cancellationToken)
                        .ConfigureAwait(false);
                    return ExitCodes.Success;
                }

                TextWriter writer = _console.Profile.Out.Writer;
                await writer.WriteAsync(yaml.AsMemory(), cancellationToken).ConfigureAwait(false);
                await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
                return ExitCodes.Success;
            }
            finally
            {
                _clientFactory.Release(client);
            }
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
        catch (UnauthorizedAccessException exception)
        {
            _console.MarkupLine($"[red]Could not write the manifest: {Markup.Escape(exception.Message)}[/]");
            return ExitCodes.RuntimeError;
        }
        catch (IOException exception)
        {
            _console.MarkupLine($"[red]Could not write the manifest: {Markup.Escape(exception.Message)}[/]");
            return ExitCodes.RuntimeError;
        }
        catch (OperationCanceledException)
        {
            _console.MarkupLine("[yellow]Pull cancelled.[/]");
            return ExitCodes.RuntimeError;
        }
    }

    private static bool TryValidate(
        PullSettings settings,
        out List<int>? ids,
        out string? wiqlProject,
        out string? error)
    {
        ids = null;
        wiqlProject = null;
        error = null;

        string? idsOption = settings.Ids;
        string? wiqlOption = settings.Wiql;
        int sources = (settings.Id.HasValue ? 1 : 0)
            + (idsOption is null ? 0 : 1)
            + (wiqlOption is null ? 0 : 1);

        if (sources == 0)
        {
            error = "A work item source is required: pass [id], --ids, or --wiql.";
            return false;
        }

        if (sources > 1)
        {
            error = "Pass only one work item source: [id], --ids, or --wiql.";
            return false;
        }

        if (settings.Id is { } id && id <= 0)
        {
            error = "The work item id must be a positive integer.";
            return false;
        }

        if (idsOption is not null && !TryParseIds(idsOption, out ids, out error))
        {
            return false;
        }

        if (wiqlOption is not null)
        {
            if (string.IsNullOrWhiteSpace(wiqlOption))
            {
                error = "The --wiql query must not be blank.";
                return false;
            }

            string? project = TfsConnectionResolver.ResolveProject(
                settings.Project,
                Environment.GetEnvironmentVariable);
            if (string.IsNullOrWhiteSpace(project))
            {
                error = "--wiql requires a project. Pass --project or set TFS_PROJECT.";
                return false;
            }

            wiqlProject = project;
        }

        if (settings.Depth is < 0)
        {
            error = "The --depth value must be zero or greater.";
            return false;
        }

        return true;
    }

    private static bool TryParseIds(string value, out List<int>? ids, out string? error)
    {
        ids = null;
        error = null;
        List<int> parsed = [];
        foreach (string token in value.Split(','))
        {
            string candidate = token.Trim();
            if (candidate.Length == 0
                || !int.TryParse(candidate, NumberStyles.None, CultureInfo.InvariantCulture, out int id)
                || id <= 0)
            {
                error = $"--ids must be a comma-separated list of positive integers; '{value}' is invalid.";
                return false;
            }

            parsed.Add(id);
        }

        ids = parsed;
        return true;
    }

    private async Task<Dictionary<string, IReadOnlySet<string>>> LoadReadOnlyFieldsAsync(
        ITfsClient client,
        IReadOnlyList<TfsWorkItem> workItems,
        bool enabled,
        CancellationToken cancellationToken)
    {
        Dictionary<string, IReadOnlySet<string>> readOnlyByProject = new(StringComparer.OrdinalIgnoreCase);
        if (!enabled)
        {
            return readOnlyByProject;
        }

        HashSet<string> projects = new(StringComparer.OrdinalIgnoreCase);
        foreach (TfsWorkItem item in workItems)
        {
            if (item.Fields.TryGetValue(TeamProjectField, out string? project)
                && !string.IsNullOrWhiteSpace(project))
            {
                projects.Add(project.Trim());
            }
        }

        foreach (string project in projects)
        {
            _logger.Log("cli", $"pull: querying read-only fields for project {project}");
            readOnlyByProject[project] = await client
                .GetReadOnlyFieldReferencesAsync(project, cancellationToken)
                .ConfigureAwait(false);
        }

        return readOnlyByProject;
    }

    private static IReadOnlySet<string>? FindReadOnlyFields(
        Dictionary<string, IReadOnlySet<string>> readOnlyByProject,
        TfsWorkItem item)
    {
        if (readOnlyByProject.Count == 0
            || !item.Fields.TryGetValue(TeamProjectField, out string? project)
            || string.IsNullOrWhiteSpace(project))
        {
            return null;
        }

        return readOnlyByProject.TryGetValue(project.Trim(), out IReadOnlySet<string>? fields) ? fields : null;
    }

    private async Task WriteToFileAsync(
        string output,
        string yaml,
        int workItemCount,
        CancellationToken cancellationToken)
    {
        string fullPath = Path.GetFullPath(output);
        string? directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string tempDirectory = string.IsNullOrEmpty(directory) ? "." : directory;
        string tempPath = Path.Combine(
            tempDirectory,
            $".{Path.GetFileName(fullPath)}.{Guid.NewGuid():N}.tmp");
        try
        {
            await File.WriteAllTextAsync(
                tempPath,
                yaml,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
                cancellationToken).ConfigureAwait(false);
            File.Move(tempPath, fullPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }

        _console.MarkupLine(
            $"[green]Wrote {workItemCount} work item(s) to {Markup.Escape(fullPath)}.[/]");
    }
}
