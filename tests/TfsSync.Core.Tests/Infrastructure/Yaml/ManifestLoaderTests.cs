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
              - id: feat-auth
                presets: [base]
                type: Feature
                title: Root
                description: |
                  # Heading
                fields:
                  System.AreaPath: MyProject\Area
                  Custom.Priority: 1
                  System.Tags: [alpha, beta]
              - title: Child
                descriptionFile: child.md
                fields:
                  System.Tags: "solo; duo"
                links:
                  parent: feat-auth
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

        WorkItem root = manifest.Items[0];
        root.Id.LocalId.ShouldBe("feat-auth");
        root.Id.TfsId.ShouldBeNull();
        root.Presets.ShouldBe(["base"], ignoreOrder: false);
        root.Type.ShouldBe("Feature");
        root.Title.ShouldBe("Root");
        root.Description.ShouldNotBeNull();
        root.Fields["System.AreaPath"].Scalar.ShouldBe(@"MyProject\Area");
        root.Fields["Custom.Priority"].Scalar.ShouldBe("1");
        root.Fields["System.Tags"].IsList.ShouldBeTrue();
        root.Fields["System.Tags"].Values.ShouldBe(["alpha", "beta"], ignoreOrder: false);
        root.Links.ShouldBeEmpty();

        WorkItem child = manifest.Items[1];
        child.Id.ShouldBe(WorkItemId.None);
        child.Type.ShouldBeNull();
        child.DescriptionFile.ShouldBe("child.md");
        child.Fields["System.Tags"].Values.ShouldBe(["solo", "duo"], ignoreOrder: false);
        LinkValue parent = child.Links["parent"];
        parent.Kind.ShouldBe(LinkValueKind.Scalar);
        parent.Target.ShouldNotBeNull();
        parent.Target.Id.ShouldBeNull();
        parent.Target.LocalId.ShouldBe("feat-auth");
    }

    [Fact]
    public void Parse_IdForms_DistinguishTfsLocalAnonymousAndQuotedNumeric()
    {
        const string yaml = """
            version: "1"
            items:
              - id: 42
              - id: feat-auth
              - title: Anonymous
              - id: "12345"
              - id:
              - id: null
              - id: -5
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        IReadOnlyList<WorkItem> items = result.Value.Items;
        items.Count.ShouldBe(7);

        items[0].Id.TfsId.ShouldBe(42);
        items[0].Id.LocalId.ShouldBeNull();

        items[1].Id.LocalId.ShouldBe("feat-auth");
        items[1].Id.TfsId.ShouldBeNull();

        items[2].Id.ShouldBe(WorkItemId.None);

        items[3].Id.TfsId.ShouldBeNull();
        items[3].Id.LocalId.ShouldBe("12345");

        items[4].Id.ShouldBe(WorkItemId.None);
        items[5].Id.ShouldBe(WorkItemId.None);

        items[6].Id.TfsId.ShouldBe(-5);
        items[6].Id.LocalId.ShouldBeNull();
    }

    [Fact]
    public void Parse_UnquotedIntegerIdOverflow_ReportsSchemaError()
    {
        const string yaml = """
            version: "1"
            items:
              - id: 9999999999999
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue =>
            issue.Code == ValidationCodes.InvalidSchema &&
            issue.Location!.Contains("items[0].id", StringComparison.Ordinal));
    }

    [Fact]
    public void Parse_QuotedSignedNumericId_BecomesLocalIdForValidation()
    {
        const string yaml = """
            version: "1"
            items:
              - id: "-123"
              - id: "+123"
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Items[0].Id.LocalId.ShouldBe("-123");
        result.Value.Items[1].Id.LocalId.ShouldBe("+123");
    }

    [Fact]
    public void Parse_NonScalarId_ReportsSchemaError()
    {
        const string yaml = """
            version: "1"
            items:
              - id: [1, 2]
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue =>
            issue.Code == ValidationCodes.InvalidSchema &&
            issue.Location!.Contains("items[0].id", StringComparison.Ordinal));
    }

    [Fact]
    public void Parse_LinksParentUnquotedInteger_MapsExternalParentIdentifier()
    {
        const string yaml = """
            version: "1"
            items:
              - id: child
                links:
                  parent: 1234
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml, SourcePath);

        result.IsSuccess.ShouldBeTrue();
        WorkItem child = result.Value.Items.ShouldHaveSingleItem();
        LinkValue parent = child.Links["parent"];
        parent.Kind.ShouldBe(LinkValueKind.Scalar);
        parent.Target.ShouldNotBeNull();
        parent.Target.Id.ShouldBe(1234);
        parent.Target.LocalId.ShouldBeNull();
    }

    [Fact]
    public void Parse_LinksParentNull_ClearsInheritedParent()
    {
        const string yaml = """
            version: "1"
            items:
              - id: child
                links:
                  parent: null
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml, SourcePath);

        result.IsSuccess.ShouldBeTrue();
        LinkValue parent = result.Value.Items.ShouldHaveSingleItem().Links["parent"];
        parent.IsNull.ShouldBeTrue();
        parent.Target.ShouldBeNull();
        parent.ToTargets().ShouldBeEmpty();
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
              - title: root
                title: duplicate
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
        manifest.Items.ShouldAllBe(static item => item.Id.IsPresent);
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
                  System.Tags: [alpha]
              - name: leaf
                presets: [base]
                htmlProfile: plain
            items: []
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        IReadOnlyList<Preset> presets = result.Value.InlinePresets;
        presets.Count.ShouldBe(2);
        presets[0].Name.ShouldBe("base");
        presets[0].Type.ShouldBe("Task");
        presets[0].Fields["priority"].Scalar.ShouldBe("2");
        presets[0].Fields["System.Tags"].Values.ShouldBe(["alpha"], ignoreOrder: false);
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
    public void Parse_InlinePresetWithRemovedProperty_ReportsSchemaErrorAtThatIndex()
    {
        const string yaml = """
            version: "1"
            inlinePresets:
              - name: base
                tags: [alpha]
            items: []
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue =>
            issue.Code == ValidationCodes.InvalidSchema &&
            issue.Location!.Contains("inlinePresets[0].tags", StringComparison.Ordinal));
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
    public void Parse_RemovedLegacyWorkItemProperties_AreRejectedWithReplacementHints()
    {
        const string yaml = """
            version: "1"
            items:
              - key: legacy
                parent: root
                parentId: 42
                inline: [base]
                tags: [alpha]
                assignedTo: user@example.com
                areaPath: MyProject\Area
                iterationPath: MyProject\Sprint
                state: Active
                descriptionMarkdown: "# Legacy"
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldAllBe(issue => issue.Code == ValidationCodes.InvalidSchema);
        result.Issues.ShouldContain(issue => issue.Message.Contains("'key' was removed", StringComparison.Ordinal));
        result.Issues.ShouldContain(issue => issue.Message.Contains("'parent' was removed", StringComparison.Ordinal));
        result.Issues.ShouldContain(issue => issue.Message.Contains("'parentId' was removed", StringComparison.Ordinal));
        result.Issues.ShouldContain(issue => issue.Message.Contains("'inline' was removed", StringComparison.Ordinal));
        result.Issues.ShouldContain(issue => issue.Message.Contains("'tags' was removed", StringComparison.Ordinal));
        result.Issues.ShouldContain(issue => issue.Message.Contains("'assignedTo' was removed", StringComparison.Ordinal));
        result.Issues.ShouldContain(issue => issue.Message.Contains("'areaPath' was removed", StringComparison.Ordinal));
        result.Issues.ShouldContain(issue => issue.Message.Contains("'iterationPath' was removed", StringComparison.Ordinal));
        result.Issues.ShouldContain(issue => issue.Message.Contains("'state' was removed", StringComparison.Ordinal));
        result.Issues.ShouldContain(issue =>
            issue.Message.Contains("'descriptionMarkdown' was removed", StringComparison.Ordinal) &&
            issue.Message.Contains("rename it to 'description'", StringComparison.Ordinal));
    }

    [Fact]
    public void Parse_DescriptionMarkdown_ReportsRenameHint()
    {
        const string yaml = """
            version: "1"
            items:
              - id: item
                descriptionMarkdown: "# Legacy"
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue =>
            issue.Code == ValidationCodes.InvalidSchema &&
            issue.Message.Contains("rename it to 'description'", StringComparison.Ordinal));
    }

    [Fact]
    public void Parse_Description_IsMappedVerbatim()
    {
        const string yaml = """
            version: "1"
            items:
              - id: item
                description: "# Heading"
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Items.ShouldHaveSingleItem().Description.ShouldBe("# Heading");
    }

    [Fact]
    public void Parse_TagsSemicolonString_NormalizesToDeduplicatedList()
    {
        const string yaml = """
            version: "1"
            items:
              - id: item
                fields:
                  System.Tags: "alpha; beta; Alpha"
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        FieldValue tags = result.Value.Items.ShouldHaveSingleItem().Fields["System.Tags"];
        tags.IsList.ShouldBeTrue();
        tags.Values.ShouldBe(["alpha", "beta"], ignoreOrder: false);
    }

    [Fact]
    public void Parse_TagsAliasWithoutSeparator_NormalizesToOneElementList()
    {
        const string yaml = """
            version: "1"
            items:
              - id: item
                fields:
                  Tags: automation
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        FieldValue tags = result.Value.Items.ShouldHaveSingleItem().Fields["Tags"];
        tags.IsList.ShouldBeTrue();
        tags.Values.ShouldBe(["automation"], ignoreOrder: false);
    }

    [Fact]
    public void Parse_NonTagFieldSequence_ReportsSchemaError()
    {
        const string yaml = """
            version: "1"
            items:
              - id: item
                fields:
                  Custom.List: [alpha, beta]
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue =>
            issue.Code == ValidationCodes.InvalidSchema &&
            issue.Location!.Contains("items[0].fields.Custom.List", StringComparison.Ordinal));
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
