using Spectre.Console;
using Spectre.Console.Cli;
using TfsSync.Cli.Infrastructure;
using TfsSync.Cli.Services;

namespace TfsSync.Cli.Commands;

/// <summary>
/// Settings for <c>tfssync validate</c>.
/// </summary>
public sealed class ValidateSettings : CommandSettings
{
    /// <summary>
    /// Gets or sets the manifest path.
    /// </summary>
    [CommandArgument(0, "<manifest>")]
    public string Manifest { get; set; } = string.Empty;
}

/// <summary>
/// Validates a manifest and resolves its cascading presets without contacting TFS.
/// </summary>
internal sealed class ValidateCommand : Command<ValidateSettings>
{
    private readonly ManifestService _manifests;

    /// <summary>
    /// Initializes the command.
    /// </summary>
    /// <param name="manifests">The manifest loader.</param>
    public ValidateCommand(ManifestService manifests)
    {
        ArgumentNullException.ThrowIfNull(manifests);

        _manifests = manifests;
    }

    /// <inheritdoc />
    public override int Execute(CommandContext context, ValidateSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);

        IAnsiConsole console = AnsiConsole.Console;

        ValidatedManifest? validated = CommandSupport.Load(console, _manifests, settings.Manifest);
        if (validated is null)
        {
            return ExitCodes.InvalidInput;
        }

        int itemCount = CommandSupport.Flatten(validated.Report.Items).Count();
        console.MarkupLine($"[green]Validation succeeded[/] — {itemCount} work item(s) resolved.");
        return ExitCodes.Success;
    }
}
