using TfsSync.Core.Application;
using TfsSync.Core.Domain;
using TfsSync.Core.Infrastructure.Yaml;
using TfsSync.Core.Tests.TestSupport;

namespace TfsSync.Core.Tests.Infrastructure.Yaml;

public sealed class PresetLoaderTests
{
    private static readonly PresetLoader Loader = new();

    [Fact]
    public void Parse_ValidPreset_MapsEveryProperty()
    {
        const string yaml = """
            name: backend-task
            presets:
              - base
              - shared
            type: Task
            htmlProfile: inline-styled
            fields:
              Microsoft.VSTS.Common.Priority: 2
              Custom.Flag: true
            tags: backend
            """;

        Result<IReadOnlyList<PresetDocument>> result = Loader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        PresetDocument preset = result.Value.ShouldHaveSingleItem();
        preset.Name.ShouldBe("backend-task");
        preset.Presets.ShouldBe(["base", "shared"], ignoreOrder: false);
        preset.Type.ShouldBe("Task");
        preset.HtmlProfile.ShouldBe("inline-styled");
        preset.Fields["Microsoft.VSTS.Common.Priority"].ShouldBe("2");
        preset.Fields["Custom.Flag"].ShouldBe("true");
        preset.Tags.ShouldBe(["backend"], ignoreOrder: false);
    }

    [Fact]
    public void Parse_FieldAliases_MapsAliasesAndPreservesRawFieldKeys()
    {
        const string yaml = """
            name: backend-task
            fieldAliases:
              priority: Microsoft.VSTS.Common.Priority
              area: " System.AreaPath "
            fields:
              priority: 2
            """;

        Result<IReadOnlyList<PresetDocument>> result = Loader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        PresetDocument preset = result.Value.ShouldHaveSingleItem();
        preset.FieldAliases["priority"].ShouldBe("Microsoft.VSTS.Common.Priority");
        preset.FieldAliases["AREA"].ShouldBe("System.AreaPath");
        preset.Fields.ContainsKey("priority").ShouldBeTrue();
        preset.Fields.ContainsKey("Microsoft.VSTS.Common.Priority").ShouldBeFalse();
    }

    [Fact]
    public void Parse_BlankFieldAliasName_ReportsSchemaError()
    {
        const string yaml = """
            name: backend-task
            fieldAliases:
              "": Microsoft.VSTS.Common.Priority
            """;

        Result<IReadOnlyList<PresetDocument>> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidSchema);
    }

    [Fact]
    public void Parse_BlankFieldAliasTarget_ReportsSchemaError()
    {
        const string yaml = """
            name: backend-task
            fieldAliases:
              priority: "   "
            """;

        Result<IReadOnlyList<PresetDocument>> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidSchema);
    }

    [Fact]
    public void Parse_NonScalarFieldAliasTarget_ReportsSchemaError()
    {
        const string yaml = """
            name: backend-task
            fieldAliases:
              priority:
                nested: Microsoft.VSTS.Common.Priority
            """;

        Result<IReadOnlyList<PresetDocument>> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidSchema);
    }

    [Fact]
    public void Parse_ScalarPresetsAndDuplicateParents_NormalizesAndDeduplicates()
    {
        const string yaml = """
            name: leaf
            presets: [base, Base]
            """;

        Result<IReadOnlyList<PresetDocument>> result = Loader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldHaveSingleItem().Presets.ShouldBe(["base"], ignoreOrder: false);
    }

    [Fact]
    public void Parse_MissingName_ReportsSchemaError()
    {
        const string yaml = """
            type: Task
            """;

        Result<IReadOnlyList<PresetDocument>> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidSchema);
    }

    [Fact]
    public void Parse_EmptyDocument_ReportsSchemaError()
    {
        const string yaml = "---\n";

        Result<IReadOnlyList<PresetDocument>> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        ValidationIssue issue = result.Issues.ShouldHaveSingleItem();
        issue.Code.ShouldBe(ValidationCodes.InvalidSchema);
        issue.Message.ShouldBe("The preset document is empty.");
    }

    [Fact]
    public void Parse_MalformedYaml_ReportsInvalidYaml()
    {
        const string yaml = "name: [unclosed";

        Result<IReadOnlyList<PresetDocument>> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidYaml);
    }

    [Fact]
    public void Parse_DuplicateMappingKeys_ReportsInvalidYaml()
    {
        const string yaml = """
            name: base
            fields:
              System.Title: first
              System.Title: second
            """;

        Result<IReadOnlyList<PresetDocument>> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidYaml);
    }

    [Fact]
    public void Parse_NonScalarFieldValue_ReportsSchemaError()
    {
        const string yaml = """
            name: base
            fields:
              System.Title:
                nested: value
            """;

        Result<IReadOnlyList<PresetDocument>> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidSchema);
    }

    [Fact]
    public void Parse_MultipleDocuments_ReturnsEveryPreset()
    {
        const string yaml = """
            name: base
            type: Feature
            ---
            name: task
            presets: base
            type: Task
            """;

        Result<IReadOnlyList<PresetDocument>> result = Loader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Count.ShouldBe(2);
        result.Value[0].Name.ShouldBe("base");
        result.Value[0].Type.ShouldBe("Feature");
        result.Value[1].Name.ShouldBe("task");
        result.Value[1].Presets.ShouldBe(["base"], ignoreOrder: false);
        result.Value[1].Type.ShouldBe("Task");
    }

    [Fact]
    public void Parse_TrailingDocumentSeparator_IgnoresEmptyDocument()
    {
        const string yaml = """
            name: base
            type: Feature
            ---
            """;

        Result<IReadOnlyList<PresetDocument>> result = Loader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        PresetDocument preset = result.Value.ShouldHaveSingleItem();
        preset.Name.ShouldBe("base");
    }

    [Fact]
    public void Parse_ErrorInSecondDocument_ReportsLineAccurateLocation()
    {
        const string yaml = """
            name: base
            ---
            type: Task
            """;
        string sourcePath = Path.Combine(Path.GetTempPath(), "tfssync-presets", "multi.yaml");

        Result<IReadOnlyList<PresetDocument>> result = Loader.Parse(yaml, sourcePath);

        result.IsFailure.ShouldBeTrue();
        ValidationIssue issue = result.Issues.ShouldHaveSingleItem();
        issue.Code.ShouldBe(ValidationCodes.InvalidSchema);
        issue.Location.ShouldBe($"{Path.GetFullPath(sourcePath)}:2:name");
    }

    [Fact]
    public void LoadFile_MissingFile_ReportsInvalidYaml()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();

        Result<IReadOnlyList<PresetDocument>> result = Loader.LoadFile(Path.Combine(directory.Path, "none.yaml"));

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidYaml);
    }

    [Fact]
    public void LoadDirectories_LoadsYamlAndYmlFilesOnly()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        directory.WriteFile("base.yaml", "name: base\ntype: Feature\n");
        directory.WriteFile("task.yml", "name: task\npresets: base\n");
        directory.WriteFile("notes.txt", "name: ignored\n");

        Result<PresetCatalog> result = Loader.LoadDirectories([directory.Path]);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Count.ShouldBe(2);
        result.Value.TryGet("base", out PresetDocument? basePreset).ShouldBeTrue();
        basePreset.ShouldNotBeNull();
        basePreset.Type.ShouldBe("Feature");
    }

    [Fact]
    public void LoadDirectories_LoadsEveryDocumentInOneFile()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        directory.WriteFile("presets.yaml", "name: base\ntype: Feature\n---\nname: task\npresets: base\n");

        Result<PresetCatalog> result = Loader.LoadDirectories([directory.Path]);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Count.ShouldBe(2);
        result.Value.TryGet("task", out PresetDocument? task).ShouldBeTrue();
        task.ShouldNotBeNull();
        task.Presets.ShouldBe(["base"], ignoreOrder: false);
    }

    [Fact]
    public void LoadDirectories_MissingDirectory_ReportsMissingPresetDirectory()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();

        Result<PresetCatalog> result = Loader.LoadDirectories(
            [Path.Combine(directory.Path, "does-not-exist")]);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.MissingPresetDirectory);
    }

    [Fact]
    public void LoadDirectories_DuplicatePresetNames_ReportsDuplicatePreset()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        directory.WriteFile("one.yaml", "name: base\n");
        directory.WriteFile("two.yaml", "name: BASE\n");

        Result<PresetCatalog> result = Loader.LoadDirectories([directory.Path]);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.DuplicatePreset);
    }

    [Fact]
    public void LoadDirectories_DuplicatePresetNamesInOneFile_ReportsDuplicatePreset()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        directory.WriteFile("both.yaml", "name: base\n---\nname: BASE\n");

        Result<PresetCatalog> result = Loader.LoadDirectories([directory.Path]);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.DuplicatePreset);
    }

    [Fact]
    public void LoadForManifest_MergesFileAndInlinePresets()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        directory.WriteFile("file.yaml", "name: from-file\ntype: Feature\n");
        ManifestDocument manifest = new()
        {
            Version = "1",
            PresetPaths = [directory.Path],
            InlinePresets =
            [
                new PresetDocument { Name = "from-inline", Type = "Task" },
            ],
            Items =
            [
                new WorkItemNode { Key = "item", Presets = ["from-file"] },
            ],
        };

        Result<PresetCatalog> result = Loader.LoadForManifest(manifest);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Count.ShouldBe(2);
        result.Value.TryGet("from-file", out PresetDocument? filePreset).ShouldBeTrue();
        filePreset.ShouldNotBeNull();
        filePreset.Type.ShouldBe("Feature");
        result.Value.TryGet("from-inline", out PresetDocument? inlinePreset).ShouldBeTrue();
        inlinePreset.ShouldNotBeNull();
        inlinePreset.Type.ShouldBe("Task");
    }

    [Fact]
    public void LoadForManifest_NoPresets_ReturnsEmptyCatalog()
    {
        ManifestDocument manifest = new() { Version = "1" };

        Result<PresetCatalog> result = Loader.LoadForManifest(manifest);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Count.ShouldBe(0);
    }

    [Fact]
    public void LoadForManifest_DuplicateInlinePresetNames_ReportsDuplicatePreset()
    {
        ManifestDocument manifest = new()
        {
            Version = "1",
            InlinePresets =
            [
                new PresetDocument { Name = "shared" },
                new PresetDocument { Name = "SHARED" },
            ],
        };

        Result<PresetCatalog> result = Loader.LoadForManifest(manifest);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.DuplicatePreset);
    }

    [Fact]
    public void LoadForManifest_InlinePresetCollidingWithFilePreset_ReportsDuplicatePreset()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        directory.WriteFile("file.yaml", "name: shared\n");
        ManifestDocument manifest = new()
        {
            Version = "1",
            PresetPaths = [directory.Path],
            InlinePresets =
            [
                new PresetDocument { Name = "Shared" },
            ],
            Items =
            [
                new WorkItemNode { Key = "item", Presets = ["shared"] },
            ],
        };

        Result<PresetCatalog> result = Loader.LoadForManifest(manifest);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue =>
            issue.Code == ValidationCodes.DuplicatePreset &&
            issue.Message.Contains("shared", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void LoadForManifest_NoConfiguredDirectory_DoesNotScanImplicitPresetsFolder()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        directory.WriteFile("presets/broken.yaml", "name: [unclosed");
        directory.WriteFile("presets/base.yaml", "name: base\ntype: Feature\n");
        const string yaml = """
            version: "1"
            items: []
            """;
        Result<ManifestDocument> manifest = new ManifestLoader().Parse(
            yaml,
            Path.Combine(directory.Path, "manifest.yaml"));
        manifest.IsSuccess.ShouldBeTrue();

        Result<PresetCatalog> result = Loader.LoadForManifest(manifest.Value);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Count.ShouldBe(0);
    }

    [Fact]
    public void LoadForManifest_NoConfiguredDirectoryWithReference_ReportsClearMissingPreset()
    {
        ManifestDocument manifest = new()
        {
            Version = "1",
            Items = [new WorkItemNode { Key = "item", Presets = ["base"] }],
        };

        Result<PresetCatalog> result = Loader.LoadForManifest(manifest);

        result.IsFailure.ShouldBeTrue();
        ValidationIssue issue = result.Issues.ShouldHaveSingleItem();
        issue.Code.ShouldBe(ValidationCodes.MissingPreset);
        issue.Message.ShouldContain("no presets directory is configured");
        issue.Message.ShouldContain("base");
    }

    [Fact]
    public void LoadForManifest_ExplicitDirectory_IgnoresUnreferencedMalformedFile()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        directory.WriteFile("base.yaml", "name: base\ntype: Feature\n");
        directory.WriteFile("broken.yaml", "name: [unclosed");
        directory.WriteFile("invalid.yaml", "name: other\nfields:\n  Custom.Nested:\n    nested: value\n");
        ManifestDocument manifest = new()
        {
            Version = "1",
            PresetPaths = [directory.Path],
            Items = [new WorkItemNode { Key = "item", Presets = ["base"] }],
        };

        Result<PresetCatalog> result = Loader.LoadForManifest(manifest);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Count.ShouldBe(1);
        result.Value.TryGet("base", out PresetDocument? preset).ShouldBeTrue();
        preset.ShouldNotBeNull();
        preset.Type.ShouldBe("Feature");
    }

    [Fact]
    public void LoadForManifest_ExplicitDirectoryWithoutReferences_SkipsPresetFiles()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        directory.WriteFile("broken.yaml", "name: [unclosed");
        ManifestDocument manifest = new()
        {
            Version = "1",
            PresetPaths = [directory.Path],
            Items = [new WorkItemNode { Key = "item", WorkItemType = "Task", Title = "Item" }],
        };

        Result<PresetCatalog> result = Loader.LoadForManifest(manifest);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Count.ShouldBe(0);
    }

    [Fact]
    public void LoadForManifest_LoadsTransitivePresetDependencies()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        directory.WriteFile("child.yaml", "name: child\npresets: [parent]\ntype: Task\n");
        directory.WriteFile("parent.yaml", "name: parent\ntype: Feature\n");
        directory.WriteFile("broken.yaml", "name: [unclosed");
        ManifestDocument manifest = new()
        {
            Version = "1",
            PresetPaths = [directory.Path],
            Items = [new WorkItemNode { Key = "item", Presets = ["child"] }],
        };

        Result<PresetCatalog> result = Loader.LoadForManifest(manifest);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Count.ShouldBe(2);
        result.Value.TryGet("child", out PresetDocument? child).ShouldBeTrue();
        child.ShouldNotBeNull();
        child.Presets.ShouldBe(["parent"], ignoreOrder: false);
        result.Value.TryGet("parent", out PresetDocument? parent).ShouldBeTrue();
        parent.ShouldNotBeNull();
        parent.Type.ShouldBe("Feature");
    }
}
