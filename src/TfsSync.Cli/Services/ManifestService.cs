using TfsSync.Core.Application;
using TfsSync.Core.Domain;
using TfsSync.Core.Infrastructure.Yaml;

namespace TfsSync.Cli.Services;

/// <summary>
/// Loads a manifest, its preset catalog, and the validation report in one step.
/// </summary>
internal sealed class ManifestService
{
    private readonly ManifestLoader _manifestLoader = new();
    private readonly PresetLoader _presetLoader = new();

    /// <summary>
    /// Loads and validates the manifest stored in <paramref name="path"/>.
    /// </summary>
    /// <param name="path">The path of the manifest YAML file.</param>
    /// <returns>
    /// A successful result with the manifest and report, or a failed result when the manifest or
    /// its presets cannot be loaded.
    /// </returns>
    public Result<ValidatedManifest> Load(string path)
    {
        Result<ManifestDocument> manifest = _manifestLoader.Load(path);
        if (manifest.IsFailure)
        {
            return Result.Fail<ValidatedManifest>(manifest.Issues);
        }

        Result<PresetCatalog> presets = _presetLoader.LoadDirectories(manifest.Value.PresetPaths);
        if (presets.IsFailure)
        {
            return Result.Fail<ValidatedManifest>(presets.Issues);
        }

        ValidationReport report = ManifestValidator.Validate(
            manifest.Value,
            new PresetResolver(presets.Value));

        return Result.Ok(new ValidatedManifest(manifest.Value, report));
    }
}

/// <summary>
/// Pairs a loaded manifest with its validation report.
/// </summary>
/// <param name="Manifest">The loaded manifest.</param>
/// <param name="Report">The validation report, including resolved items when no errors occurred.</param>
internal sealed record ValidatedManifest(ManifestDocument Manifest, ValidationReport Report);
