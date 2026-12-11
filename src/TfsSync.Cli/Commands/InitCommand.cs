using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace TfsSync.Cli.Commands;

/// <summary>
/// Settings for <c>tfssync init</c>.
/// </summary>
public sealed class InitSettings : CliCommandSettings
{
    /// <summary>
    /// Gets or sets the target directory; defaults to the current directory.
    /// </summary>
    [CommandArgument(0, "[directory]")]
    [Description("Target directory for the scaffold; defaults to the current directory.")]
    public string? Directory { get; set; }

    /// <summary>
    /// Gets or sets the <c>tfs.project</c> value; defaults to <c>MyProject</c>.
    /// </summary>
    [CommandOption("--project <PROJECT>")]
    [Description("Value written to tfs.project; defaults to MyProject.")]
    public string? Project { get; set; }

    /// <summary>
    /// Gets or sets the optional <c>tfs.url</c> collection or organization URL.
    /// </summary>
    [CommandOption("--url <URL>")]
    [Description("Optional tfs.url collection/organization URL. Do not include the project name.")]
    [SuppressMessage(
        "Design",
        "CA1056:URI-like properties should not be strings",
        Justification = "The scaffold writes the flag value verbatim after URL validation.")]
    public string? Url { get; set; }

    /// <summary>
    /// Gets or sets the optional <c>tfs.auth</c> mode (<c>none</c>, <c>pat</c>, or <c>ntlm</c>).
    /// </summary>
    [CommandOption("--auth <MODE>")]
    [Description("Optional tfs.auth mode: none, pat, or ntlm.")]
    public string? Auth { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether <c>presets/team.yaml</c> is created and wired.
    /// </summary>
    [CommandOption("--with-presets")]
    [Description("Also create presets/team.yaml and wire the presets directory.")]
    public bool WithPresets { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether existing scaffold files are overwritten.
    /// </summary>
    [CommandOption("--force")]
    [Description("Overwrite existing scaffold files.")]
    public bool Force { get; set; }
}

/// <summary>
/// Scaffolds a valid manifest and optional presets directory without contacting TFS.
/// </summary>
internal sealed class InitCommand : Command<InitSettings>
{
    private readonly StderrDiagnosticLogger _logger;
    private readonly IAnsiConsole _console;

    /// <summary>
    /// Initializes the command.
    /// </summary>
    /// <param name="logger">The opt-in diagnostic logger.</param>
    /// <param name="console">The console that receives command output.</param>
    public InitCommand(StderrDiagnosticLogger logger, IAnsiConsole console)
    {
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(console);

        _logger = logger;
        _console = console;
    }

    /// <inheritdoc />
    public override int Execute(
        CommandContext context,
        InitSettings settings,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        cancellationToken.ThrowIfCancellationRequested();

        _logger.IsEnabled = settings.Verbose;

        if (!TryValidate(settings))
        {
            return ExitCodes.InvalidInput;
        }

        string targetDirectory = string.IsNullOrWhiteSpace(settings.Directory)
            ? Directory.GetCurrentDirectory()
            : Path.GetFullPath(settings.Directory.Trim());

        string manifestPath = Path.Combine(targetDirectory, ManifestScaffolder.ManifestFileName);
        string presetPath = Path.Combine(
            targetDirectory,
            ManifestScaffolder.PresetFolderName,
            ManifestScaffolder.PresetFileName);

        if (!settings.Force && !EnsureTargetsAreWritable(manifestPath, presetPath, settings.WithPresets))
        {
            return ExitCodes.InvalidInput;
        }

        string project = string.IsNullOrWhiteSpace(settings.Project) ? "MyProject" : settings.Project.Trim();
        string manifest = ManifestScaffolder.BuildManifest(project, settings.Url, settings.Auth, settings.WithPresets);

        try
        {
            _logger.Log("cli", $"init: writing manifest '{manifestPath}'");
            WriteAtomically(manifestPath, manifest);

            if (settings.WithPresets)
            {
                _logger.Log("cli", $"init: writing preset '{presetPath}'");
                WriteAtomically(presetPath, ManifestScaffolder.BuildPreset());
            }
        }
        catch (IOException exception)
        {
            _console.MarkupLine($"[red]Could not create the scaffold: {Markup.Escape(exception.Message)}[/]");
            return ExitCodes.RuntimeError;
        }
        catch (UnauthorizedAccessException exception)
        {
            _console.MarkupLine($"[red]Could not create the scaffold: {Markup.Escape(exception.Message)}[/]");
            return ExitCodes.RuntimeError;
        }

        _console.MarkupLine($"[green]Created[/] {Markup.Escape(manifestPath)}");
        if (settings.WithPresets)
        {
            _console.MarkupLine($"[green]Created[/] {Markup.Escape(presetPath)}");
        }

        _console.MarkupLine(
            $"[grey]Next:[/] tfssync validate {Markup.Escape(ManifestScaffolder.ManifestFileName)}");
        return ExitCodes.Success;
    }

    private bool TryValidate(InitSettings settings)
    {
        if (settings.Project is not null && string.IsNullOrWhiteSpace(settings.Project))
        {
            _console.MarkupLine("[red]--project must not be blank.[/]");
            return false;
        }

        if (settings.Url is not null)
        {
            if (string.IsNullOrWhiteSpace(settings.Url))
            {
                _console.MarkupLine("[red]--url must not be blank.[/]");
                return false;
            }

            if (!TfsConnectionResolver.TryResolveBaseUrl(settings.Url, out _, out string? urlError))
            {
                _console.MarkupLine($"[red]{Markup.Escape(urlError ?? "Invalid --url value.")}[/]");
                return false;
            }
        }

        if (settings.Auth is not null && !TfsConnectionResolver.IsSupportedAuthMode(settings.Auth))
        {
            _console.MarkupLine(
                $"[red]Authentication mode '{Markup.Escape(settings.Auth)}' is not supported. Use none, pat, or ntlm.[/]");
            return false;
        }

        return true;
    }

    private bool EnsureTargetsAreWritable(string manifestPath, string presetPath, bool withPresets)
    {
        List<string> existing = [];
        if (File.Exists(manifestPath))
        {
            existing.Add(manifestPath);
        }

        if (withPresets && File.Exists(presetPath))
        {
            existing.Add(presetPath);
        }

        if (existing.Count == 0)
        {
            return true;
        }

        foreach (string file in existing)
        {
            _console.MarkupLine($"[red]{Markup.Escape(file)} already exists.[/]");
        }

        _console.MarkupLine("[red]Pass --force to overwrite the existing scaffold files.[/]");
        return false;
    }

    private static void WriteAtomically(string path, string content)
    {
        string directory = Path.GetDirectoryName(Path.GetFullPath(path)) ?? Directory.GetCurrentDirectory();
        Directory.CreateDirectory(directory);

        string tempPath = Path.Combine(
            directory,
            $".{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(
                tempPath,
                content,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(tempPath, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }
}
