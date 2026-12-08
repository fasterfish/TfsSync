using TfsSync.Core.Application.Html;

namespace TfsSync.Cli.Commands;

/// <summary>
/// Settings for <c>tfssync render-html</c>.
/// </summary>
public sealed class RenderHtmlSettings : CliCommandSettings
{
    /// <summary>
    /// Gets or sets the Markdown file or manifest path.
    /// </summary>
    [CommandArgument(0, "<path>")]
    public string Path { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the HTML profile override.
    /// </summary>
    [CommandOption("--profile <PROFILE>")]
    public string? Profile { get; set; }
}

/// <summary>
/// Renders Markdown or manifest descriptions to canonical TFS HTML without contacting TFS.
/// </summary>
internal sealed class RenderHtmlCommand : Command<RenderHtmlSettings>
{
    private static readonly string[] MarkdownExtensions = [".md", ".markdown"];

    private readonly ManifestService _manifests;
    private readonly IDescriptionCanonicalizer _canonicalizer;
    private readonly StderrDiagnosticLogger _logger;
    private readonly IAnsiConsole _console;

    /// <summary>
    /// Initializes the command.
    /// </summary>
    /// <param name="manifests">The manifest loader.</param>
    /// <param name="canonicalizer">The Markdown renderer.</param>
    /// <param name="logger">The opt-in diagnostic logger.</param>
    /// <param name="console">The console that receives command output.</param>
    public RenderHtmlCommand(
        ManifestService manifests,
        IDescriptionCanonicalizer canonicalizer,
        StderrDiagnosticLogger logger,
        IAnsiConsole console)
    {
        ArgumentNullException.ThrowIfNull(manifests);
        ArgumentNullException.ThrowIfNull(canonicalizer);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(console);

        _manifests = manifests;
        _canonicalizer = canonicalizer;
        _logger = logger;
        _console = console;
    }

    /// <inheritdoc />
    public override int Execute(CommandContext context, RenderHtmlSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);

        IAnsiConsole console = _console;
        _logger.IsEnabled = settings.Verbose;
        _logger.Log("cli", $"render-html: rendering '{settings.Path}'");

        HtmlStyleProfile? profileOverride = null;
        if (!string.IsNullOrWhiteSpace(settings.Profile))
        {
            if (!HtmlStyleProfileParser.TryParse(settings.Profile, out HtmlStyleProfile parsed))
            {
                console.MarkupLine($"[red]Unknown HTML profile '{Markup.Escape(settings.Profile)}'.[/]");
                return ExitCodes.InvalidInput;
            }

            profileOverride = parsed;
        }

        string extension = Path.GetExtension(settings.Path);
        if (MarkdownExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
        {
            return RenderMarkdownFile(console, settings.Path, profileOverride ?? HtmlStyleProfile.Default);
        }

        return RenderManifest(console, settings.Path, profileOverride);
    }

    private int RenderMarkdownFile(IAnsiConsole console, string path, HtmlStyleProfile profile)
    {
        string markdown;
        try
        {
            markdown = File.ReadAllText(path);
        }
        catch (IOException exception)
        {
            console.MarkupLine($"[red]{Markup.Escape(exception.Message)}[/]");
            return ExitCodes.InvalidInput;
        }
        catch (UnauthorizedAccessException exception)
        {
            console.MarkupLine($"[red]{Markup.Escape(exception.Message)}[/]");
            return ExitCodes.InvalidInput;
        }

        WriteHtml(console, _canonicalizer.Canonicalize(markdown, profile));
        return ExitCodes.Success;
    }

    private int RenderManifest(IAnsiConsole console, string path, HtmlStyleProfile? profileOverride)
    {
        ValidatedManifest? validated = CommandSupport.Load(console, _manifests, path);
        if (validated is null)
        {
            return ExitCodes.InvalidInput;
        }

        for (int index = 0; index < validated.Report.Items.Count; index++)
        {
            ResolvedWorkItem item = validated.Report.Items[index];
            string key = item.Id.LocalId
                ?? (item.Id.TfsId is { } tfsId ? $"#{tfsId}" : $"item[{index}]");
            string? markdown = item.Spec.Description;
            if (markdown is null && !string.IsNullOrWhiteSpace(item.Spec.DescriptionFile))
            {
                try
                {
                    markdown = File.ReadAllText(item.Spec.DescriptionFile);
                }
                catch (IOException exception)
                {
                    console.MarkupLine(
                        $"[red]{Markup.Escape(key)}: {Markup.Escape(exception.Message)}[/]");
                    return ExitCodes.InvalidInput;
                }
                catch (UnauthorizedAccessException exception)
                {
                    console.MarkupLine(
                        $"[red]{Markup.Escape(key)}: {Markup.Escape(exception.Message)}[/]");
                    return ExitCodes.InvalidInput;
                }
            }

            HtmlStyleProfile profile = profileOverride
                ?? HtmlStyleProfileParser.ParseOrDefault(item.Spec.HtmlProfile);

            console.WriteLine();
            console.MarkupLine($"[bold]{Markup.Escape(key)}[/]");
            WriteHtml(console, markdown is null ? string.Empty : _canonicalizer.Canonicalize(markdown, profile));
        }

        return ExitCodes.Success;
    }

    private static void WriteHtml(IAnsiConsole console, string html)
    {
        console.Write(new Text(html));
        console.WriteLine();
    }
}
