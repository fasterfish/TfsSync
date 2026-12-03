using Spectre.Console;
using Spectre.Console.Cli;
using TfsSync.Cli.Infrastructure;
using TfsSync.Cli.Services;
using TfsSync.Core.Application.Api;
using TfsSync.Core.Domain;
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
    public int Id { get; set; }
}

/// <summary>
/// Fetches a work item and prints its fields and relations.
/// </summary>
internal sealed class InspectCommand : AsyncCommand<InspectSettings>
{
    /// <inheritdoc />
    public override async Task<int> ExecuteAsync(
        CommandContext context,
        InspectSettings settings,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);

        IAnsiConsole console = AnsiConsole.Console;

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
            using var client = new TfsHttpClient(connection.Options);
            TfsWorkItem workItem = await client
                .GetWorkItemAsync(settings.Id, cancellationToken)
                .ConfigureAwait(false);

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
