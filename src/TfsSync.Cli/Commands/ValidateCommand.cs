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
}

/// <summary>
/// Validates a manifest and resolves its cascading presets without contacting TFS.
/// </summary>
internal sealed class ValidateCommand : Command<ValidateSettings>
{
    private readonly ManifestService _manifests;
    private readonly StderrDiagnosticLogger _logger;

    /// <summary>
    /// Initializes the command.
    /// </summary>
    /// <param name="manifests">The manifest loader.</param>
    /// <param name="logger">The opt-in diagnostic logger.</param>
    public ValidateCommand(ManifestService manifests, StderrDiagnosticLogger logger)
    {
        ArgumentNullException.ThrowIfNull(manifests);
        ArgumentNullException.ThrowIfNull(logger);

        _manifests = manifests;
        _logger = logger;
    }

    /// <inheritdoc />
    public override int Execute(CommandContext context, ValidateSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);

        IAnsiConsole console = AnsiConsole.Console;
        _logger.IsEnabled = settings.Verbose;
        _logger.Log("cli", $"validate: loading manifest '{settings.Manifest}'");

        ValidatedManifest? validated = CommandSupport.Load(console, _manifests, settings.Manifest);
        if (validated is null)
        {
            _logger.Log("cli", "validate: manifest loading or validation failed");
            return ExitCodes.InvalidInput;
        }

        int itemCount = validated.Report.Items.Count;
        _logger.Log("cli", $"validate: {itemCount} work item(s) resolved");
        console.MarkupLine($"[green]Validation succeeded[/] — {itemCount} work item(s) resolved.");
        return ExitCodes.Success;
    }
}
