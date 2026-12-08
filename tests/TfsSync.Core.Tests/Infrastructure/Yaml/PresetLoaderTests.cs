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
            title: Backend task
            description: "# Details"
            htmlProfile: inline-styled
            fields:
              Microsoft.VSTS.Common.Priority: 2
              Custom.Flag: true
              System.Tags: "backend; api"
            links:
              related: base
            inherit:
              fields:
                System.Tags: override
            reconcile:
              fields:
                System.Tags: replace
            """;

        Result<IReadOnlyList<Preset>> result = Loader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        Preset preset = result.Value.ShouldHaveSingleItem();
        preset.Name.ShouldBe("backend-task");
        preset.Presets.ShouldBe(["base", "shared"], ignoreOrder: false);
        preset.Type.ShouldBe("Task");
        preset.Title.ShouldBe("Backend task");
        preset.Description.ShouldBe("# Details");
        preset.HtmlProfile.ShouldBe("inline-styled");
        preset.Fields["Microsoft.VSTS.Common.Priority"].Scalar.ShouldBe("2");
        preset.Fields["Custom.Flag"].Scalar.ShouldBe("true");
        preset.Fields["System.Tags"].Values.ShouldBe(["backend", "api"], ignoreOrder: false);
        LinkValue related = preset.Links["related"];
        related.Target.ShouldNotBeNull();
        related.Target.LocalId.ShouldBe("base");
        preset.Inherit.GetField("System.Tags").ShouldBe(InheritMode.Override);
        preset.Reconcile.GetField("System.Tags").ShouldBe(ReconcileMode.Replace);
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

        Result<IReadOnlyList<Preset>> result = Loader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        Preset preset = result.Value.ShouldHaveSingleItem();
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

        Result<IReadOnlyList<Preset>> result = Loader.Parse(yaml);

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

        Result<IReadOnlyList<Preset>> result = Loader.Parse(yaml);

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

        Result<IReadOnlyList<Preset>> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidSchema);
    }

    [Fact]
    public void Parse_PresetList_DeduplicatesCaseInsensitively()
    {
        const string yaml = """
            name: leaf
            presets: [base, Base]
            """;

        Result<IReadOnlyList<Preset>> result = Loader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldHaveSingleItem().Presets.ShouldBe(["base"], ignoreOrder: false);
    }

    [Fact]
    public void Parse_TagsList_DeduplicatesCaseInsensitively()
    {
        const string yaml = """
            name: tags
            fields:
              System.Tags: [alpha, ALPHA, beta]
            """;

        Result<IReadOnlyList<Preset>> result = Loader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        FieldValue tags = result.Value.ShouldHaveSingleItem().Fields["System.Tags"];
        tags.IsList.ShouldBeTrue();
        tags.Values.ShouldBe(["alpha", "beta"], ignoreOrder: false);
    }

    [Fact]
    public void Parse_TagsAliasSemicolonString_NormalizesToList()
    {
        const string yaml = """
            name: tags
            fields:
              Tags: "alpha; beta; alpha"
            """;

        Result<IReadOnlyList<Preset>> result = Loader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        FieldValue tags = result.Value.ShouldHaveSingleItem().Fields["Tags"];
        tags.IsList.ShouldBeTrue();
        tags.Values.ShouldBe(["alpha", "beta"], ignoreOrder: false);
    }

    [Fact]
    public void Parse_NonTagFieldList_ReportsSchemaError()
    {
        const string yaml = """
            name: list
            fields:
              Custom.List: [alpha, beta]
            """;

        Result<IReadOnlyList<Preset>> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue =>
            issue.Code == ValidationCodes.InvalidSchema &&
            issue.Location!.Contains("fields.Custom.List", StringComparison.Ordinal));
    }

    [Fact]
    public void Parse_RemovedLegacyPresetProperties_AreRejectedWithReplacementHints()
    {
        const string yaml = """
            name: legacy
            tags: [alpha]
            assignedTo: user@example.com
            areaPath: MyProject\Area
            iterationPath: MyProject\Sprint
            state: Active
            descriptionMarkdown: "# Legacy"
            """;

        Result<IReadOnlyList<Preset>> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldAllBe(issue => issue.Code == ValidationCodes.InvalidSchema);
        result.Issues.ShouldContain(issue =>
            issue.Message.Contains("'tags' was removed", StringComparison.Ordinal) &&
            issue.Message.Contains("System.Tags", StringComparison.Ordinal));
        result.Issues.ShouldContain(issue => issue.Message.Contains("'assignedTo' was removed", StringComparison.Ordinal));
        result.Issues.ShouldContain(issue => issue.Message.Contains("'areaPath' was removed", StringComparison.Ordinal));
        result.Issues.ShouldContain(issue => issue.Message.Contains("'iterationPath' was removed", StringComparison.Ordinal));
        result.Issues.ShouldContain(issue => issue.Message.Contains("'state' was removed", StringComparison.Ordinal));
        result.Issues.ShouldContain(issue =>
            issue.Message.Contains("'descriptionMarkdown' was removed", StringComparison.Ordinal) &&
            issue.Message.Contains("rename it to 'description'", StringComparison.Ordinal));
    }

    [Fact]
    public void Parse_Description_IsMappedWithoutMarkdownSuffix()
    {
        const string yaml = """
            name: described
            description: "# Heading"
            """;

        Result<IReadOnlyList<Preset>> result = Loader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        Preset preset = result.Value.ShouldHaveSingleItem();
        preset.Description.ShouldBe("# Heading");
        preset.HasDescription.ShouldBeTrue();
        preset.HasConflictingDescriptionSources.ShouldBeFalse();
    }

    [Fact]
    public void Parse_MissingName_ReportsSchemaError()
    {
        const string yaml = """
            type: Task
            """;

        Result<IReadOnlyList<Preset>> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidSchema);
    }

    [Fact]
    public void Parse_EmptyDocument_ReportsSchemaError()
    {
        const string yaml = "---\n";

        Result<IReadOnlyList<Preset>> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        ValidationIssue issue = result.Issues.ShouldHaveSingleItem();
        issue.Code.ShouldBe(ValidationCodes.InvalidSchema);
        issue.Message.ShouldBe("The preset document is empty.");
    }

    [Fact]
    public void Parse_MalformedYaml_ReportsInvalidYaml()
    {
        const string yaml = "name: [unclosed";

        Result<IReadOnlyList<Preset>> result = Loader.Parse(yaml);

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

        Result<IReadOnlyList<Preset>> result = Loader.Parse(yaml);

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

        Result<IReadOnlyList<Preset>> result = Loader.Parse(yaml);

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

        Result<IReadOnlyList<Preset>> result = Loader.Parse(yaml);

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

        Result<IReadOnlyList<Preset>> result = Loader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        Preset preset = result.Value.ShouldHaveSingleItem();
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

        Result<IReadOnlyList<Preset>> result = Loader.Parse(yaml, sourcePath);

        result.IsFailure.ShouldBeTrue();
        ValidationIssue issue = result.Issues.ShouldHaveSingleItem();
        issue.Code.ShouldBe(ValidationCodes.InvalidSchema);
        issue.Location.ShouldBe($"{Path.GetFullPath(sourcePath)}:2:name");
    }

    [Fact]
    public void LoadFile_MissingFile_ReportsInvalidYaml()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();

        Result<IReadOnlyList<Preset>> result = Loader.LoadFile(Path.Combine(directory.Path, "none.yaml"));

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
        result.Value.TryGet("base", out Preset? basePreset).ShouldBeTrue();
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
        result.Value.TryGet("task", out Preset? task).ShouldBeTrue();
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
                new Preset { Name = "from-inline", Type = "Task" },
            ],
            Items =
            [
                new WorkItem { Id = WorkItemId.FromLocalId("item"), Presets = ["from-file"] },
            ],
        };

        Result<PresetCatalog> result = Loader.LoadForManifest(manifest);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Count.ShouldBe(2);
        result.Value.TryGet("from-file", out Preset? filePreset).ShouldBeTrue();
        filePreset.ShouldNotBeNull();
        filePreset.Type.ShouldBe("Feature");
        result.Value.TryGet("from-inline", out Preset? inlinePreset).ShouldBeTrue();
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
                new Preset { Name = "shared" },
                new Preset { Name = "SHARED" },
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
                new Preset { Name = "Shared" },
            ],
            Items =
            [
                new WorkItem { Id = WorkItemId.FromLocalId("item"), Presets = ["shared"] },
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
            Items = [new WorkItem { Id = WorkItemId.FromLocalId("item"), Presets = ["base"] }],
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
            Items = [new WorkItem { Id = WorkItemId.FromLocalId("item"), Presets = ["base"] }],
        };

        Result<PresetCatalog> result = Loader.LoadForManifest(manifest);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Count.ShouldBe(1);
        result.Value.TryGet("base", out Preset? preset).ShouldBeTrue();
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
            Items = [new WorkItem { Id = WorkItemId.FromLocalId("item"), Type = "Task", Title = "Item" }],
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
        directory.WriteFile("parent.yaml", "name: parent\npresets: [base]\ntype: Feature\n");
        directory.WriteFile("base.yaml", "name: base\nhtmlProfile: plain\n");
        directory.WriteFile("broken.yaml", "name: [unclosed");
        ManifestDocument manifest = new()
        {
            Version = "1",
            PresetPaths = [directory.Path],
            Items = [new WorkItem { Id = WorkItemId.FromLocalId("item"), Presets = ["child"] }],
        };

        Result<PresetCatalog> result = Loader.LoadForManifest(manifest);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Count.ShouldBe(3);
        result.Value.TryGet("child", out Preset? child).ShouldBeTrue();
        child.ShouldNotBeNull();
        child.Presets.ShouldBe(["parent"], ignoreOrder: false);
        result.Value.TryGet("parent", out Preset? parent).ShouldBeTrue();
        parent.ShouldNotBeNull();
        parent.Presets.ShouldBe(["base"], ignoreOrder: false);
        parent.Type.ShouldBe("Feature");
        result.Value.TryGet("base", out Preset? basePreset).ShouldBeTrue();
        basePreset.ShouldNotBeNull();
        basePreset.HtmlProfile.ShouldBe("plain");
    }
}
