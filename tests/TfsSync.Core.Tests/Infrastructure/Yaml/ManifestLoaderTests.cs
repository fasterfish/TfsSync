using TfsSync.Core.Application;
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
    public void Parse_ValidManifest_MapsFlatItemsAndDefaults()
    {
        const string yaml = """
            version: 1
            presetsPaths: [./presets]
            tfs:
              project: MyProject
            defaults:
              htmlProfile: plain
            items:
              - key: root
                id: 42
                presets: [base]
                type: Feature
                title: Root
                descriptionMarkdown: |
                  # Heading
                fields:
                  System.AreaPath: MyProject\Area
                  Custom.Priority: 1
                tags: [alpha, beta]
              - key: child
                parent: root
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
        manifest.Tfs.Project.ShouldBe("MyProject");
        manifest.Defaults.HtmlProfile.ShouldBe("plain");
        manifest.Items.Count.ShouldBe(2);

        WorkItemNode root = manifest.Items[0];
        root.Key.ShouldBe("root");
        root.Id.ShouldBe(42);
        root.Presets.ShouldBe(["base"], ignoreOrder: false);
        root.WorkItemType.ShouldBe("Feature");
        root.Title.ShouldBe("Root");
        root.DescriptionMarkdown.ShouldNotBeNull();
        root.Fields["System.AreaPath"].ShouldBe(@"MyProject\Area");
        root.Fields["Custom.Priority"].ShouldBe("1");
        root.Tags.ShouldBe(["alpha", "beta"], ignoreOrder: false);
        root.ParentKey.ShouldBeNull();
        root.ParentId.ShouldBeNull();

        WorkItemNode child = manifest.Items[1];
        child.Key.ShouldBe("child");
        child.ParentKey.ShouldBe("root");
        child.ParentId.ShouldBeNull();
        child.DescriptionFile.ShouldBe("child.md");
        child.WorkItemType.ShouldBeNull();
    }

    [Fact]
    public void Parse_ParentId_MapsExternalParentIdentifier()
    {
        const string yaml = """
            version: "1"
            items:
              - key: child
                parentId: 1234
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml, SourcePath);

        result.IsSuccess.ShouldBeTrue();
        WorkItemNode child = result.Value.Items.ShouldHaveSingleItem();
        child.ParentKey.ShouldBeNull();
        child.ParentId.ShouldBe(1234);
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
    public void Parse_NoPresetPaths_DoesNotScanImplicitPresetsSubdirectory()
    {
        const string yaml = """
            version: "1"
            items: []
            """;
        using TemporaryDirectory directory = new TemporaryDirectory();
        string presetsDirectory = Path.Combine(directory.Path, "presets");
        Directory.CreateDirectory(presetsDirectory);
        File.WriteAllText(Path.Combine(presetsDirectory, "broken.yaml"), "name: [unclosed");

        Result<ManifestDocument> result = Loader.Parse(yaml, Path.Combine(directory.Path, "manifest.yaml"));

        result.IsSuccess.ShouldBeTrue();
        result.Value.PresetPaths.ShouldBeEmpty();
    }

    [Fact]
    public void Parse_NoPresetPathsAndMissingPresetsDirectory_LeavesPresetPathsEmpty()
    {
        const string yaml = """
            version: "1"
            items: []
            """;
        using TemporaryDirectory directory = new TemporaryDirectory();

        Result<ManifestDocument> result = Loader.Parse(yaml, Path.Combine(directory.Path, "manifest.yaml"));

        result.IsSuccess.ShouldBeTrue();
        result.Value.PresetPaths.ShouldBeEmpty();

        Result<PresetCatalog> presets = new PresetLoader().LoadDirectories(result.Value.PresetPaths);
        presets.IsSuccess.ShouldBeTrue();
        presets.Value.Count.ShouldBe(0);
    }

    [Fact]
    public void Parse_ExplicitMissingPresetPath_KeepsPathForMissingDirectoryValidation()
    {
        const string yaml = """
            version: "1"
            presetsPaths: [./missing]
            items: []
            """;
        using TemporaryDirectory directory = new TemporaryDirectory();

        Result<ManifestDocument> result = Loader.Parse(yaml, Path.Combine(directory.Path, "manifest.yaml"));

        result.IsSuccess.ShouldBeTrue();
        string missingDirectory = Path.Combine(directory.Path, "missing");
        result.Value.PresetPaths.ShouldBe([missingDirectory], ignoreOrder: false);

        Result<PresetCatalog> presets = new PresetLoader().LoadDirectories(result.Value.PresetPaths);
        presets.IsFailure.ShouldBeTrue();
        presets.Issues.ShouldContain(issue => issue.Code == ValidationCodes.MissingPresetDirectory);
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
    public void Parse_MultipleDocuments_ReportsSingleDocumentError()
    {
        const string yaml = """
            version: "1"
            items: []
            ---
            version: "1"
            items: []
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        ValidationIssue issue = result.Issues.ShouldHaveSingleItem();
        issue.Code.ShouldBe(ValidationCodes.InvalidSchema);
        issue.Message.ShouldBe("Manifest files must contain a single YAML document.");
    }

    [Fact]
    public void Parse_TrailingDocumentSeparator_ReportsSingleDocumentError()
    {
        const string yaml = """
            version: "1"
            items: []
            ---
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue =>
            issue.Code == ValidationCodes.InvalidSchema &&
            issue.Message == "Manifest files must contain a single YAML document.");
    }

    [Fact]
    public void Load_MissingFile_ReportsInvalidYaml()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();

        Result<ManifestDocument> result = Loader.Load(Path.Combine(directory.Path, "missing.yaml"));

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidYaml);
    }

    [Fact]
    public void Load_ExampleManifest_Loads()
    {
        Result<ManifestDocument> result = Loader.Load(RepositoryPaths.ExampleManifest);

        result.IsSuccess.ShouldBeTrue();
        ManifestDocument manifest = result.Value;
        manifest.SourcePath.ShouldBe(RepositoryPaths.ExampleManifest);
        manifest.Items.ShouldNotBeEmpty();
        manifest.Items.ShouldAllBe(static item => item.Key.Length > 0);
        manifest.PresetPaths.ShouldAllBe(static path => Path.IsPathRooted(path));

        Result<PresetCatalog> catalog = new PresetLoader().LoadForManifest(manifest);
        catalog.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Parse_InlinePresets_AreMappedWithTheirBody()
    {
        const string yaml = """
            version: "1"
            inlinePresets:
              - name: base
                type: Task
                fields:
                  priority: 2
                tags: [alpha]
              - name: leaf
                presets: [base]
                htmlProfile: plain
            items: []
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        IReadOnlyList<PresetDocument> presets = result.Value.InlinePresets;
        presets.Count.ShouldBe(2);
        presets[0].Name.ShouldBe("base");
        presets[0].Type.ShouldBe("Task");
        presets[0].Fields["priority"].ShouldBe("2");
        presets[0].Tags.ShouldBe(["alpha"], ignoreOrder: false);
        presets[1].Presets.ShouldBe(["base"], ignoreOrder: false);
        presets[1].HtmlProfile.ShouldBe("plain");
    }

    [Fact]
    public void Parse_InlinePresetWithoutName_ReportsSchemaErrorAtThatIndex()
    {
        const string yaml = """
            version: "1"
            inlinePresets:
              - type: Task
            items: []
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue =>
            issue.Code == ValidationCodes.InvalidSchema &&
            issue.Location!.Contains("inlinePresets[0].name", StringComparison.Ordinal));
    }

    [Fact]
    public void Parse_InlinePresetWithInvalidBody_ReportsSchemaErrorAtThatIndex()
    {
        const string yaml = """
            version: "1"
            inlinePresets:
              - name: base
                fields:
                  priority:
                    nested: value
            items: []
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue =>
            issue.Code == ValidationCodes.InvalidSchema &&
            issue.Location!.Contains("inlinePresets[0].fields", StringComparison.Ordinal));
    }

    [Fact]
    public void Parse_DefaultsFieldAliases_AreMappedInsteadOfRootAliases()
    {
        const string yaml = """
            version: "1"
            defaults:
              fieldAliases:
                priority: Microsoft.VSTS.Common.Priority
            items: []
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Defaults.FieldAliases["priority"].ShouldBe("Microsoft.VSTS.Common.Priority");
    }
}
