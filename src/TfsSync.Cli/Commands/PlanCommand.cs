using Spectre.Console;
using Spectre.Console.Cli;
using TfsSync.Cli.Infrastructure;
using TfsSync.Cli.Services;
using TfsSync.Core.Application.Html;
using TfsSync.Core.Application.Sync;

namespace TfsSync.Cli.Commands;

/// <summary>
/// Settings for <c>tfssync plan</c>.
/// </summary>
public sealed class PlanSettings : CommandSettings
{
    /// <summary>
    /// Gets or sets the manifest path.
    /// </summary>
    [CommandArgument(0, "<manifest>")]
    public string Manifest { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the project override; falls back to <c>TFS_PROJECT</c> and then the manifest default.
    /// </summary>
    [CommandOption("--project <PROJECT>")]
    public string? Project { get; set; }
}

/// <summary>
/// Prints the deterministic create/update/link plan without contacting TFS.
/// </summary>
internal sealed class PlanCommand : Command<PlanSettings>
{
    private readonly ManifestService _manifests;
    private readonly IDescriptionCanonicalizer _canonicalizer;

    /// <summary>
    /// Initializes the command.
    /// </summary>
    /// <param name="manifests">The manifest loader.</param>
    /// <param name="canonicalizer">The Markdown renderer.</param>
    public PlanCommand(
        ManifestService manifests,
        IDescriptionCanonicalizer canonicalizer)
    {
        ArgumentNullException.ThrowIfNull(manifests);
        ArgumentNullException.ThrowIfNull(canonicalizer);

        _manifests = manifests;
        _canonicalizer = canonicalizer;
    }

    /// <inheritdoc />
    public override int Execute(CommandContext context, PlanSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);

        IAnsiConsole console = AnsiConsole.Console;

        ValidatedManifest? validated = CommandSupport.Load(console, _manifests, settings.Manifest);
        if (validated is null)
        {
            return ExitCodes.InvalidInput;
        }

        string? project = TfsConnectionResolver.ResolveProject(
            settings.Project,
            Environment.GetEnvironmentVariable);

        SyncPlan? plan = CommandSupport.CreatePlan(
            console,
            validated,
            project,
            _canonicalizer);

        if (plan is null)
        {
            return ExitCodes.InvalidInput;
        }

        PlanRenderer.Write(console, plan);
        return ExitCodes.Success;
    }
}
