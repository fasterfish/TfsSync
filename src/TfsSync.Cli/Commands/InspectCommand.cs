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

    /// <summary>
    /// Initializes the command.
    /// </summary>
    /// <param name="logger">The opt-in diagnostic logger.</param>
    public InspectCommand(StderrDiagnosticLogger logger)
    {
        ArgumentNullException.ThrowIfNull(logger);

        _logger = logger;
    }

    /// <inheritdoc />
    public override async Task<int> ExecuteAsync(
        CommandContext context,
        InspectSettings settings,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);

        IAnsiConsole console = AnsiConsole.Console;
        _logger.IsEnabled = settings.Verbose;
        _logger.Log("cli", $"inspect: resolving connection for work item #{settings.Id}");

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

        if (settings.Id <= 0)
        {
            console.MarkupLine("[red]The work item id must be a positive integer.[/]");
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
            WorkItemWriter.Write(console, workItem);
            return ExitCodes.Success;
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
            console.MarkupLine("[yellow]Inspect cancelled.[/]");
            return ExitCodes.RuntimeError;
        }
    }
}
