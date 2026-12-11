using TfsSync.Core.Application;
using TfsSync.Core.Domain;
using TfsSync.Core.Infrastructure.Yaml;
using TfsSync.Core.Tests.TestSupport;

namespace TfsSync.Core.Tests.Application;

public sealed class ExampleManifestsTests
{
    public static IEnumerable<object[]> Manifests() =>
        ExampleManifestPaths().Select(static path => new object[] { path });

    [Fact]
    public void ExamplesContainSevenManifests()
    {
        ExampleManifestPaths().Length.ShouldBe(7);
    }

    [Theory]
    [MemberData(nameof(Manifests))]
    public void ExampleManifest_LoadsAndValidatesOffline(string path)
    {
        Result<ManifestDocument> manifestResult = new ManifestLoader().Load(path);
        manifestResult.IsSuccess.ShouldBeTrue();

        Result<PresetCatalog> catalogResult = new PresetLoader().LoadForManifest(manifestResult.Value);
        catalogResult.IsSuccess.ShouldBeTrue();

        ValidationReport report = ManifestValidator.Validate(
            manifestResult.Value,
            new PresetResolver(catalogResult.Value));

        report.HasErrors.ShouldBeFalse();
        report.Items.Count.ShouldBe(manifestResult.Value.Items.Count);
    }

    private static string[] ExampleManifestPaths() =>
    [
        .. Directory
            .EnumerateFiles(
                Path.Combine(RepositoryPaths.Root, "examples"),
                "manifest.yaml",
                SearchOption.AllDirectories)
            .OrderBy(static path => path, StringComparer.Ordinal),
    ];
}
