using TfsSync.Core.Application;
using TfsSync.Core.Domain;
using TfsSync.Core.Infrastructure.Yaml;
using TfsSync.Core.Tests.TestSupport;

namespace TfsSync.Core.Tests.Application;

public sealed class ManifestValidatorTests
{
    [Fact]
    public void Validate_ExampleManifest_ResolvesPresetCascade()
    {
        Result<ManifestDocument> manifestResult = new ManifestLoader().Load(RepositoryPaths.ExampleManifest);
        manifestResult.IsSuccess.ShouldBeTrue();

        Result<PresetCatalog> catalogResult = new PresetLoader().LoadDirectories(manifestResult.Value.PresetPaths);
        catalogResult.IsSuccess.ShouldBeTrue();

        ValidationReport report = ManifestValidator.Validate(
            manifestResult.Value,
            new PresetResolver(catalogResult.Value));

        report.HasErrors.ShouldBeFalse();
        report.Issues.ShouldBeEmpty();
        report.Items.Count.ShouldBe(4);

        ResolvedWorkItem feature = report.Items.Single(item => item.Key == "feat-yaml-sync");
        feature.Project.ShouldBe("TfsSyncSandbox");
        feature.Spec.WorkItemType.ShouldBe("Feature");
        feature.Spec.HtmlProfile.ShouldBe("inline-styled");
        feature.Spec.Fields["System.AreaPath"].ShouldBe("TfsSyncSandbox");
        feature.Spec.Tags.ShouldBe(["tfssync", "automation"], ignoreOrder: false);
        feature.ParentKey.ShouldBeNull();

        ResolvedWorkItem firstTask = report.Items.Single(item => item.Key == "task-preset-engine");
        firstTask.ParentKey.ShouldBe("feat-yaml-sync");
        firstTask.Spec.WorkItemType.ShouldBe("Task");
        firstTask.Spec.Fields["Microsoft.VSTS.Common.Priority"].ShouldBe("2");
        firstTask.Spec.Tags.ShouldBe(["tfssync", "backend", "dotnet"], ignoreOrder: false);

        ResolvedWorkItem secondTask = report.Items.Single(item => item.Key == "task-tfs-client");
        secondTask.ParentKey.ShouldBe("feat-yaml-sync");
        secondTask.Spec.HtmlProfile.ShouldBe("plain");
        secondTask.Spec.Fields["Microsoft.VSTS.Common.Priority"].ShouldBe("1");
        secondTask.Spec.Tags.ShouldBe(["tfssync", "backend", "dotnet", "rest-api"], ignoreOrder: false);

        ResolvedWorkItem existing = report.Items.Single(item => item.Key == "task-existing-follow-up");
        existing.Id.ShouldBe(4242);
        existing.ParentKey.ShouldBeNull();
        existing.ParentId.ShouldBe(1234);
    }

    [Fact]
    public void Validate_DuplicateWorkItemKeys_ReportsError()
    {
        ManifestDocument manifest = CreateManifest(
            new WorkItemNode { Key = "same", WorkItemType = "Task", Title = "One" },
            new WorkItemNode { Key = "SAME", WorkItemType = "Task", Title = "Two" });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        report.Issues.ShouldContain(issue => issue.Code == ValidationCodes.DuplicateWorkItemKey);
    }

    [Fact]
    public void Validate_BothDescriptionSources_ReportsConflict()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        directory.WriteFile("description.md", "# Body");
        ManifestDocument manifest = CreateManifest(
            Path.Combine(directory.Path, "manifest.yaml"),
            new WorkItemNode
            {
                Key = "root",
                WorkItemType = "Task",
                Title = "Root",
                DescriptionMarkdown = "# Inline",
                DescriptionFile = "description.md",
            });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        report.Issues.ShouldContain(issue => issue.Code == ValidationCodes.DescriptionConflict);
    }

    [Fact]
    public void Validate_MissingDescriptionFile_ReportsError()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        ManifestDocument manifest = CreateManifest(
            Path.Combine(directory.Path, "manifest.yaml"),
            new WorkItemNode
            {
                Key = "root",
                WorkItemType = "Task",
                Title = "Root",
                DescriptionFile = "missing.md",
            });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        report.Issues.ShouldContain(issue => issue.Code == ValidationCodes.MissingDescriptionFile);
    }

    [Fact]
    public void Validate_DescriptionFile_ResolvesAbsolutePath()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        string descriptionPath = directory.WriteFile("docs/description.md", "# Body");
        ManifestDocument manifest = CreateManifest(
            Path.Combine(directory.Path, "manifest.yaml"),
            new WorkItemNode
            {
                Key = "root",
                WorkItemType = "Task",
                Title = "Root",
                DescriptionFile = "docs/description.md",
            });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeFalse();
        report.Items[0].Spec.DescriptionFile.ShouldBe(descriptionPath);
    }

    [Fact]
    public void Validate_CreateWithoutTypeOrTitle_ReportsMissingValues()
    {
        ManifestDocument manifest = CreateManifest(new WorkItemNode { Key = "root" });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        report.Issues.Count(issue => issue.Code == ValidationCodes.MissingRequiredValue).ShouldBe(2);
    }

    [Fact]
    public void Validate_UpdateWithId_DoesNotRequireTypeOrTitle()
    {
        ManifestDocument manifest = CreateManifest(new WorkItemNode { Key = "root", Id = 42 });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeFalse();
        report.Items[0].Id.ShouldBe(42);
    }

    [Fact]
    public void Validate_ChildDeclaredBeforeParent_ResolvesParentReference()
    {
        ManifestDocument manifest = CreateManifest(
            new WorkItemNode { Key = "child", Id = 2, ParentKey = "root" },
            new WorkItemNode { Key = "root", Id = 1 });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeFalse();
        report.Items.Single(item => item.Key == "child").ParentKey.ShouldBe("root");
        report.Items.Single(item => item.Key == "child").ParentId.ShouldBeNull();
    }

    [Fact]
    public void Validate_BothParentAndParentId_ReportsConflict()
    {
        ManifestDocument manifest = CreateManifest(
            new WorkItemNode { Key = "root", Id = 1 },
            new WorkItemNode { Key = "child", Id = 2, ParentKey = "root", ParentId = 1 });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        report.Issues.ShouldContain(issue => issue.Code == ValidationCodes.ParentConflict);
    }

    [Fact]
    public void Validate_NonPositiveParentId_ReportsInvalidParentId()
    {
        ManifestDocument manifest = CreateManifest(
            new WorkItemNode { Key = "child", Id = 2, ParentId = 0 });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        report.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidParentId);
    }

    [Fact]
    public void Validate_UnknownParent_ReportsError()
    {
        ManifestDocument manifest = CreateManifest(
            new WorkItemNode { Key = "child", Id = 2, ParentKey = "ghost" });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        report.Issues.ShouldContain(issue => issue.Code == ValidationCodes.UnknownParent);
    }

    [Fact]
    public void Validate_SelfParent_ReportsCycle()
    {
        ManifestDocument manifest = CreateManifest(
            new WorkItemNode { Key = "a", Id = 1, ParentKey = "a" });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        ValidationIssue issue = report.Issues.Single(candidate => candidate.Code == ValidationCodes.ParentCycle);
        issue.Message.ShouldContain("a -> a");
    }

    [Fact]
    public void Validate_ParentCycle_ReportsClearChain()
    {
        ManifestDocument manifest = CreateManifest(
            new WorkItemNode { Key = "a", Id = 1, ParentKey = "b" },
            new WorkItemNode { Key = "b", Id = 2, ParentKey = "c" },
            new WorkItemNode { Key = "c", Id = 3, ParentKey = "a" });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        ValidationIssue issue = report.Issues.Single(candidate => candidate.Code == ValidationCodes.ParentCycle);
        issue.Message.ShouldContain("a -> b -> c -> a");
    }

    [Fact]
    public void Validate_MissingPreset_ReportsError()
    {
        ManifestDocument manifest = CreateManifest(
            new WorkItemNode { Key = "root", Presets = ["ghost"], WorkItemType = "Task", Title = "Root" });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        report.Issues.ShouldContain(issue => issue.Code == ValidationCodes.MissingPreset);
        report.Issues.ShouldContain(issue => issue.Location == "items[0].presets");
    }

    [Fact]
    public void Validate_DefaultsPresetsAndType_ApplyToItemsWithoutPresets()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new PresetDocument { Name = "base", Type = "Task", Tags = ["default"] },
        ]);
        ManifestDocument manifest = new()
        {
            Version = "1",
            Defaults = new ManifestDefaults { Project = "P", Presets = ["base"], Type = "Task" },
            Items = [new WorkItemNode { Key = "root", Title = "Root" }],
        };

        ValidationReport report = ManifestValidator.Validate(manifest, new PresetResolver(catalog));

        report.HasErrors.ShouldBeFalse();
        report.Items[0].Spec.WorkItemType.ShouldBe("Task");
        report.Items[0].Spec.Tags.ShouldBe(["default"], ignoreOrder: false);
    }

    [Fact]
    public void Validate_DefaultsType_UsedWhenNeitherItemNorPresetsDeclareType()
    {
        ManifestDocument manifest = new()
        {
            Version = "1",
            Defaults = new ManifestDefaults { Project = "P", Type = "Bug" },
            Items = [new WorkItemNode { Key = "root", Title = "Root" }],
        };

        ValidationReport report = ManifestValidator.Validate(
            manifest,
            new PresetResolver(new PresetCatalog([])));

        report.HasErrors.ShouldBeFalse();
        report.Items[0].Spec.WorkItemType.ShouldBe("Bug");
    }

    [Fact]
    public void Validate_ItemPresets_OverrideDefaultsPresets()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new PresetDocument
            {
                Name = "base",
                Type = "Feature",
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["a"] = "base" },
            },
            new PresetDocument
            {
                Name = "other",
                Type = "Task",
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["b"] = "other" },
            },
        ]);
        ManifestDocument manifest = new()
        {
            Version = "1",
            Defaults = new ManifestDefaults { Project = "P", Presets = ["base"] },
            Items = [new WorkItemNode { Key = "root", Presets = ["other"], Title = "Root" }],
        };

        ValidationReport report = ManifestValidator.Validate(manifest, new PresetResolver(catalog));

        report.HasErrors.ShouldBeFalse();
        report.Items[0].Spec.WorkItemType.ShouldBe("Task");
        report.Items[0].Spec.Fields.ContainsKey("a").ShouldBeFalse();
        report.Items[0].Spec.Fields["b"].ShouldBe("other");
    }

    [Fact]
    public void Validate_MissingDefaultsPreset_ReportsLocationOnDefaultsPresets()
    {
        ManifestDocument manifest = new()
        {
            Version = "1",
            Defaults = new ManifestDefaults { Project = "P", Presets = ["ghost"] },
            Items = [new WorkItemNode { Key = "root", Id = 1 }],
        };

        ValidationReport report = ManifestValidator.Validate(
            manifest,
            new PresetResolver(new PresetCatalog([])));

        report.HasErrors.ShouldBeTrue();
        report.Issues.ShouldContain(issue =>
            issue.Code == ValidationCodes.MissingPreset &&
            issue.Location == "defaults.presets");
    }

    [Fact]
    public void Validate_TagsFromPresetAndItem_DeduplicateCaseInsensitively()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new PresetDocument { Name = "base", Tags = ["Alpha", "beta"] },
        ]);
        ManifestDocument manifest = CreateManifest(
            new WorkItemNode
            {
                Key = "root",
                Presets = ["base"],
                WorkItemType = "Task",
                Title = "Root",
                Tags = ["alpha", "gamma"],
            });

        ValidationReport report = ManifestValidator.Validate(manifest, new PresetResolver(catalog));

        report.HasErrors.ShouldBeFalse();
        report.Items[0].Spec.Tags.ShouldBe(["Alpha", "beta", "gamma"], ignoreOrder: false);
    }

    [Fact]
    public void Validate_NonFatalFindings_AreWarningsAndDoNotBlockItems()
    {
        ManifestDocument manifest = new()
        {
            Version = "2",
            Defaults = new ManifestDefaults(),
            Items = [],
        };

        ValidationReport report = ManifestValidator.Validate(
            manifest,
            new PresetResolver(new PresetCatalog([])));

        report.HasErrors.ShouldBeFalse();
        report.Issues.ShouldAllBe(issue => issue.Severity == ValidationSeverity.Warning);
        report.Issues.ShouldContain(issue => issue.Code == ValidationCodes.UnsupportedVersion);
        report.Issues.ShouldContain(issue => issue.Code == ValidationCodes.MissingProject);
        report.Issues.ShouldContain(issue => issue.Code == ValidationCodes.EmptyManifest);
    }

    [Fact]
    public void Validate_PresetHtmlProfile_OverridesManifestDefault()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new PresetDocument { Name = "base", Type = "Task", HtmlProfile = "inline-styled" },
        ]);
        ManifestDocument manifest = new()
        {
            Version = "1",
            Defaults = new ManifestDefaults { Project = "P", HtmlProfile = "plain" },
            Items = [new WorkItemNode { Key = "root", Presets = ["base"], Title = "Root" }],
        };

        ValidationReport report = ManifestValidator.Validate(manifest, new PresetResolver(catalog));

        report.HasErrors.ShouldBeFalse();
        report.Items[0].Spec.HtmlProfile.ShouldBe("inline-styled");
    }

    [Fact]
    public void Validate_ManifestFieldAlias_OverridesPresetAliasForItemFields()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new PresetDocument
            {
                Name = "base",
                Type = "Task",
                FieldAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["area"] = "System.AreaPath",
                },
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["area"] = "PresetArea",
                },
            },
        ]);
        ManifestDocument manifest = CreateManifest(
            new WorkItemNode
            {
                Key = "root",
                Presets = ["base"],
                Title = "Root",
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["area"] = "ItemArea",
                },
            }) with
        {
            FieldAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["area"] = "System.IterationPath",
            },
        };

        ValidationReport report = ManifestValidator.Validate(manifest, new PresetResolver(catalog));

        report.HasErrors.ShouldBeFalse();
        IReadOnlyDictionary<string, string> fields = report.Items[0].Spec.Fields;
        fields.ContainsKey("area").ShouldBeFalse();
        fields["System.AreaPath"].ShouldBe("PresetArea");
        fields["System.IterationPath"].ShouldBe("ItemArea");
    }

    [Fact]
    public void Validate_ItemAliasAndCanonicalName_MergeIntoOneField()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new PresetDocument
            {
                Name = "base",
                Type = "Task",
                FieldAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["priority"] = "Microsoft.VSTS.Common.Priority",
                },
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["priority"] = "2",
                },
            },
        ]);
        ManifestDocument manifest = CreateManifest(
            new WorkItemNode
            {
                Key = "root",
                Presets = ["base"],
                Title = "Root",
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["Microsoft.VSTS.Common.Priority"] = "1",
                },
            });

        ValidationReport report = ManifestValidator.Validate(manifest, new PresetResolver(catalog));

        report.HasErrors.ShouldBeFalse();
        IReadOnlyDictionary<string, string> fields = report.Items[0].Spec.Fields;
        fields.Count.ShouldBe(1);
        fields.ContainsKey("priority").ShouldBeFalse();
        fields["Microsoft.VSTS.Common.Priority"].ShouldBe("1");
    }

    [Fact]
    public void Validate_ItemAliasAndTargetInSameFieldsBlock_ReportsCollision()
    {
        ManifestDocument manifest = CreateManifest(
            new WorkItemNode
            {
                Key = "root",
                Id = 1,
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["priority"] = "2",
                    ["Microsoft.VSTS.Common.Priority"] = "1",
                },
            }) with
        {
            FieldAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["priority"] = "Microsoft.VSTS.Common.Priority",
            },
        };

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        report.Issues.ShouldContain(issue => issue.Code == ValidationCodes.FieldAliasCollision);
    }

    [Fact]
    public void Validate_ReservedManifestFieldAlias_ReportsError()
    {
        ManifestDocument manifest = CreateManifest(new WorkItemNode { Key = "root", Id = 1 }) with
        {
            FieldAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["tags"] = "System.Tags",
            },
        };

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        report.Issues.ShouldContain(issue => issue.Code == ValidationCodes.ReservedFieldAlias);
    }

    private static ValidationReport Validate(ManifestDocument manifest) => ManifestValidator.Validate(manifest, new PresetResolver(new PresetCatalog([])));

    private static ManifestDocument CreateManifest(params WorkItemNode[] items) => CreateManifest(null, items);

    private static ManifestDocument CreateManifest(
        string? sourcePath,
        params WorkItemNode[] items)
    {
        return new ManifestDocument
        {
            Version = "1",
            Defaults = new ManifestDefaults { Project = "TestProject" },
            SourcePath = sourcePath,
            Items = items,
        };
    }
}
