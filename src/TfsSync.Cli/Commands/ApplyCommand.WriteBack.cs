using TfsSync.Core.Application.Sync;
using TfsSync.Core.Infrastructure.Yaml;

namespace TfsSync.Cli.Commands;

/// <summary>
/// Implements identifier write-back for <see cref="ApplyCommand"/>.
/// </summary>
internal sealed partial class ApplyCommand
{
    private int WriteBackCreatedIds(
        IAnsiConsole console,
        ApplySettings settings,
        ValidatedManifest validated,
        SyncPlan plan,
        SyncExecutionResult result,
        bool quiet,
        out bool applied)
    {
        applied = false;
        Dictionary<string, int> createdIds = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int index = 0; index < result.Items.Count && index < plan.Items.Count; index++)
        {
            // Match on the planned operation, not only the final outcome: a create whose deferred
            // linking failed still exists in TFS, so its new id must be written back to avoid
            // creating a duplicate on the next run.
            if (plan.Items[index].Operation == SyncOperationKind.Create
                && result.Items[index].Id is { } id)
            {
                createdIds[result.Items[index].Reference] = id;
            }
        }

        if (createdIds.Count == 0)
        {
            return ExitCodes.Success;
        }

        string path = validated.Manifest.SourcePath ?? Path.GetFullPath(settings.Manifest);
        try
        {
            string yaml = File.ReadAllText(path);
            string patched = ManifestIdPatcher.Patch(yaml, createdIds);
            if (string.Equals(yaml, patched, StringComparison.Ordinal))
            {
                return ExitCodes.Success;
            }

            WriteAtomically(path, patched);
            applied = true;
            _logger.Log("cli", $"apply: wrote back {createdIds.Count} created id(s) to '{path}'");
            if (!quiet)
            {
                console.MarkupLine($"[green]Wrote back {createdIds.Count} created id(s) to {Markup.Escape(path)}.[/]");
            }
        }
        catch (IOException exception)
        {
            console.MarkupLine($"[red]Could not write ids back to the manifest: {Markup.Escape(exception.Message)}[/]");
            return ExitCodes.RuntimeError;
        }
        catch (UnauthorizedAccessException exception)
        {
            console.MarkupLine($"[red]Could not write ids back to the manifest: {Markup.Escape(exception.Message)}[/]");
            return ExitCodes.RuntimeError;
        }

        return ExitCodes.Success;
    }

    private static void WriteAtomically(string path, string content)
    {
        string directory = Path.GetDirectoryName(Path.GetFullPath(path)) ?? ".";
        string tempPath = Path.Combine(directory, $".{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(tempPath, content);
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
