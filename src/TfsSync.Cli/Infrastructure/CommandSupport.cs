using Spectre.Console;
using TfsSync.Cli.Services;
using TfsSync.Core.Application.Html;
using TfsSync.Core.Application.Sync;
using TfsSync.Core.Domain;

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
    /// <returns>The validated manifest, or <see langword="null"/> when loading or validation failed.</returns>
    public static ValidatedManifest? Load(
        IAnsiConsole console,
        ManifestService manifests,
        string path)
    {
        ArgumentNullException.ThrowIfNull(console);
        ArgumentNullException.ThrowIfNull(manifests);

        Result<ValidatedManifest> result = manifests.Load(path);
        if (result.IsFailure)
        {
            ReportWriter.WriteIssues(console, result.Issues);
            console.MarkupLine("[red]Manifest loading failed.[/]");
            return null;
        }

        ReportWriter.WriteIssues(console, result.Value.Report.Issues);
        if (result.Value.Report.HasErrors)
        {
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

        Result<SyncPlan> result = SyncPlanner.Create(validated.Report.Items, project, canonicalizer);
        if (result.IsFailure)
        {
            ReportWriter.WriteIssues(console, result.Issues);
            console.MarkupLine("[red]Sync plan creation failed.[/]");
            return null;
        }

        return result.Value;
    }

    /// <summary>
    /// Flattens a resolved work item tree in parent-first order.
    /// </summary>
    /// <param name="roots">The resolved root items.</param>
    /// <returns>The flattened items with their zero-based depth.</returns>
    public static IEnumerable<(ResolvedWorkItem Item, int Depth)> Flatten(IEnumerable<ResolvedWorkItem> roots)
    {
        ArgumentNullException.ThrowIfNull(roots);
        return FlattenCore(roots);
    }

    private static IEnumerable<(ResolvedWorkItem Item, int Depth)> FlattenCore(IEnumerable<ResolvedWorkItem> roots)
    {
        var stack = new Stack<(ResolvedWorkItem Item, int Depth)>();
        foreach (ResolvedWorkItem root in roots.Reverse())
        {
            stack.Push((root, 0));
        }

        while (stack.Count > 0)
        {
            (ResolvedWorkItem item, int depth) = stack.Pop();
            yield return (item, depth);

            foreach (ResolvedWorkItem child in item.Children.Reverse())
            {
                stack.Push((child, depth + 1));
            }
        }
    }
}
