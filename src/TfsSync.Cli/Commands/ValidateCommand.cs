using System.ComponentModel;

namespace TfsSync.Cli.Commands;

/// <summary>
/// Settings for <c>tfssync validate</c>.
/// </summary>
public sealed class ValidateSettings : CliCommandSettings
{
    /// <summary>
    /// Gets or sets the manifest path.
    /// </summary>
    [CommandArgument(0, "<manifest>")]
    public string Manifest { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the repeatable manifest variable overrides.
    /// </summary>
    [CommandOption("--var <KEY=VALUE>")]
    [Description("Override a manifest variable (KEY=VALUE); repeat for multiple variables.")]
    public string[]? Vars { get; set; }
}

/// <summary>
/// Validates a manifest and resolves its cascading presets without contacting TFS.
/// </summary>
internal sealed class ValidateCommand : Command<ValidateSettings>
{
    private readonly ManifestService _manifests;
    private readonly StderrDiagnosticLogger _logger;
    private readonly IAnsiConsole _console;

    /// <summary>
    /// Initializes the command.
    /// </summary>
    /// <param name="manifests">The manifest loader.</param>
    /// <param name="logger">The opt-in diagnostic logger.</param>
    /// <param name="console">The console that receives command output.</param>
    public ValidateCommand(ManifestService manifests, StderrDiagnosticLogger logger, IAnsiConsole console)
    {
        ArgumentNullException.ThrowIfNull(manifests);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(console);

        _manifests = manifests;
        _logger = logger;
        _console = console;
    }

    /// <inheritdoc />
    public override int Execute(CommandContext context, ValidateSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        cancellationToken.ThrowIfCancellationRequested();

        _logger.IsEnabled = settings.Verbose;
        _logger.Log("cli", $"validate: loading manifest '{settings.Manifest}'");

        ValidatedManifest? validated = CommandSupport.Load(
            _console,
            _manifests,
            settings.Manifest,
            settings.Vars);
        if (validated is null)
        {
            _logger.Log("cli", "validate: manifest loading or validation failed");
            return ExitCodes.InvalidInput;
        }

        int itemCount = validated.Report.Items.Count;
        _logger.Log("cli", $"validate: {itemCount} work item(s) resolved");
        _console.MarkupLine($"[green]Validation succeeded[/] — {itemCount} work item(s) resolved.");
        return ExitCodes.Success;
    }
}
