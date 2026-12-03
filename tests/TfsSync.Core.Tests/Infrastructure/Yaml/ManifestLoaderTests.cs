using TfsSync.Core.Domain;
using TfsSync.Core.Infrastructure.Yaml;
using TfsSync.Core.Tests.TestSupport;

namespace TfsSync.Core.Tests.Infrastructure.Yaml;

public sealed class ManifestLoaderTests
{
    private static readonly ManifestLoader Loader = new();
    private static readonly string SourceDirectory = Path.Combine(Path.GetTempPath(), "tfssync-manifest-tests");
    private static readonly string SourcePath = Path.Combine(SourceDirectory, "manifest.yaml");

    [Fact]
    public void Parse_ValidManifest_MapsTreeAndDefaults()
    {
        const string yaml = """
            version: 1
            presetsPaths: [./presets]
            defaults:
              project: MyProject
              htmlProfile: plain
            items:
              - key: root
                id: 42
                preset: base
                type: Feature
                title: Root
                descriptionMarkdown: |
                  # Heading
                fields:
                  System.AreaPath: MyProject\Area
                  Custom.Priority: 1
                tags: [alpha, beta]
                children:
                  - key: child
                    descriptionFile: child.md
                    tags: solo
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml, SourcePath);

        result.IsSuccess.ShouldBeTrue();
        ManifestDocument manifest = result.Value;
        manifest.Version.ShouldBe("1");
        manifest.SourcePath.ShouldBe(SourcePath);
        manifest.PresetPaths.ShouldHaveSingleItem();
        manifest.PresetPaths[0].ShouldBe(Path.Combine(SourceDirectory, "presets"));
        manifest.Defaults.Project.ShouldBe("MyProject");
        manifest.Defaults.HtmlProfile.ShouldBe("plain");
        manifest.Items.ShouldHaveSingleItem();

        WorkItemNode root = manifest.Items[0];
        root.Key.ShouldBe("root");
        root.Id.ShouldBe(42);
        root.Preset.ShouldBe("base");
        root.WorkItemType.ShouldBe("Feature");
        root.Title.ShouldBe("Root");
        root.DescriptionMarkdown.ShouldNotBeNull();
        root.Fields["System.AreaPath"].ShouldBe(@"MyProject\Area");
        root.Fields["Custom.Priority"].ShouldBe("1");
        root.Tags.ShouldBe(["alpha", "beta"], ignoreOrder: false);
        root.Children.ShouldHaveSingleItem();
        root.Children[0].Key.ShouldBe("child");
        root.Children[0].DescriptionFile.ShouldBe("child.md");
        root.Children[0].WorkItemType.ShouldBeNull();
    }

    [Fact]
    public void Parse_PresetPathsAlias_IsAccepted()
    {
        const string yaml = """
            version: "1"
            presetPaths: [./one, ./two]
            items: []
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml, SourcePath);

        result.IsSuccess.ShouldBeTrue();
        result.Value.PresetPaths.ShouldBe(
            [Path.Combine(SourceDirectory, "one"), Path.Combine(SourceDirectory, "two")],
            ignoreOrder: false);
    }

    [Fact]
    public void Parse_NoPresetPaths_DefaultsToPresetsSubdirectory()
    {
        const string yaml = """
            version: "1"
            items: []
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml, SourcePath);

        result.IsSuccess.ShouldBeTrue();
        result.Value.PresetPaths.ShouldBe([Path.Combine(SourceDirectory, "presets")], ignoreOrder: false);
    }

    [Fact]
    public void Parse_MissingVersion_ReportsSchemaError()
    {
        const string yaml = """
            items: []
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidSchema);
    }

    [Fact]
    public void Parse_MalformedYaml_ReportsInvalidYaml()
    {
        const string yaml = "items: [unclosed";

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidYaml);
    }

    [Fact]
    public void Parse_DuplicateMappingKeys_ReportsInvalidYaml()
    {
        const string yaml = """
            version: "1"
            items:
              - key: root
                key: duplicate
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidYaml);
    }

    [Fact]
    public void Load_MissingFile_ReportsInvalidYaml()
    {
        using var directory = new TemporaryDirectory();

        Result<ManifestDocument> result = Loader.Load(Path.Combine(directory.Path, "missing.yaml"));

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidYaml);
    }

    [Fact]
    public void Load_ExampleManifest_Loads()
    {
        Result<ManifestDocument> result = Loader.Load(RepositoryPaths.ExampleManifest);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Items.ShouldHaveSingleItem();
        result.Value.Items[0].Children.Count.ShouldBe(2);
        result.Value.PresetPaths.ShouldHaveSingleItem();
        Path.IsPathRooted(result.Value.PresetPaths[0]).ShouldBeTrue();
    }
}
