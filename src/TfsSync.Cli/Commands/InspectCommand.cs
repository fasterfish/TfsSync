using System.ComponentModel;
using TfsSync.Core.Application.Api;
using TfsSync.Core.Infrastructure.Http;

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
}

/// <summary>
/// Fetches a work item and prints its fields and relations.
/// </summary>
internal sealed class InspectCommand : AsyncCommand<InspectSettings>
{
    private readonly StderrDiagnosticLogger _logger;
    private readonly IAnsiConsole _console;

    /// <summary>
    /// Initializes the command.
    /// </summary>
    /// <param name="logger">The opt-in diagnostic logger.</param>
    /// <param name="console">The console that receives command output.</param>
    public InspectCommand(StderrDiagnosticLogger logger, IAnsiConsole console)
    {
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(console);

        _logger = logger;
        _console = console;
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
            using TfsHttpClient client = new TfsHttpClient(connection.Options, _logger);
            TfsWorkItem workItem = await client
                .GetWorkItemAsync(settings.Id, cancellationToken)
                .ConfigureAwait(false);

            _logger.Log("cli", $"inspect: received work item #{workItem.Id} rev {workItem.Rev}");
            WorkItemWriter.Write(_console, workItem);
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
}
