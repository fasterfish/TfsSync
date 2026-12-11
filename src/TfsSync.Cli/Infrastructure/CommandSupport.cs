using TfsSync.Core.Application.Html;
using TfsSync.Core.Application.Sync;

namespace TfsSync.Cli.Infrastructure;

/// <summary>
/// Shared command helpers for loading manifests and producing plans.
/// </summary>
internal static class CommandSupport
{
    /// <summary>
    /// Loads and validates a manifest, writing issues to <paramref name="console"/>.
    /// </summary>
    /// <param name="console">The target console.</param>
    /// <param name="manifests">The manifest service.</param>
    /// <param name="path">The manifest path.</param>
    /// <param name="rawVariables">The repeatable <c>--var key=value</c> assignments, or <see langword="null"/>.</param>
    /// <param name="suppressWarnings">
    /// When <see langword="true"/>, warnings are not written unless validation also produced errors.
    /// </param>
    /// <returns>The validated manifest, or <see langword="null"/> when loading or validation failed.</returns>
    public static ValidatedManifest? Load(
        IAnsiConsole console,
        ManifestService manifests,
        string path,
        IReadOnlyList<string>? rawVariables = null,
        bool suppressWarnings = false)
    {
        ArgumentNullException.ThrowIfNull(console);
        ArgumentNullException.ThrowIfNull(manifests);

        Result<IReadOnlyDictionary<string, string>> parsedVariables = CliVariableParser.Parse(rawVariables);
        if (parsedVariables.IsFailure)
        {
            ReportWriter.WriteIssues(console, parsedVariables.Issues);
            console.MarkupLine("[red]Invalid --var argument.[/]");
            return null;
        }

        Result<ValidatedManifest> result = manifests.Load(path, parsedVariables.Value);
        if (result.IsFailure)
        {
            ReportWriter.WriteIssues(console, result.Issues);
            console.MarkupLine("[red]Manifest loading failed.[/]");
            return null;
        }

        if (!suppressWarnings)
        {
            ReportWriter.WriteIssues(console, result.Value.Report.Issues);
        }

        if (result.Value.Report.HasErrors)
        {
            if (suppressWarnings)
            {
                ReportWriter.WriteIssues(console, result.Value.Report.Issues);
            }

            console.MarkupLine("[red]Manifest validation failed.[/]");
            return null;
        }

        return result.Value;
    }

    /// <summary>
    /// Creates a sync plan, writing issues to <paramref name="console"/>.
    /// </summary>
    /// <param name="console">The target console.</param>
    /// <param name="validated">The validated manifest.</param>
    /// <param name="project">An optional project override.</param>
    /// <param name="canonicalizer">The description renderer.</param>
    /// <returns>The plan, or <see langword="null"/> when plan creation failed.</returns>
    public static SyncPlan? CreatePlan(
        IAnsiConsole console,
        ValidatedManifest validated,
        string? project,
        IDescriptionCanonicalizer canonicalizer)
    {
        ArgumentNullException.ThrowIfNull(console);
        ArgumentNullException.ThrowIfNull(validated);
        ArgumentNullException.ThrowIfNull(canonicalizer);

        Result<SyncPlan> result = SyncPlanner.Create(
            validated.Report.Items,
            project,
            canonicalizer,
            string.IsNullOrWhiteSpace(validated.Manifest.SourcePath)
                ? null
                : Path.GetDirectoryName(Path.GetFullPath(validated.Manifest.SourcePath)));
        if (result.IsFailure)
        {
            ReportWriter.WriteIssues(console, result.Issues);
            console.MarkupLine("[red]Sync plan creation failed.[/]");
            return null;
        }

        return result.Value;
    }
}
