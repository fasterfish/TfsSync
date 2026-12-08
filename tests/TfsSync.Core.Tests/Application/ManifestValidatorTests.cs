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

        Result<PresetCatalog> catalogResult = new PresetLoader().LoadForManifest(manifestResult.Value);
        catalogResult.IsSuccess.ShouldBeTrue();

        ValidationReport report = ManifestValidator.Validate(
            manifestResult.Value,
            new PresetResolver(catalogResult.Value));

        report.HasErrors.ShouldBeFalse();
        report.Issues.ShouldBeEmpty();
        report.Items.Count.ShouldBe(manifestResult.Value.Items.Count);
        report.Items.ShouldAllBe(item =>
            !string.IsNullOrWhiteSpace(item.Project) && !string.IsNullOrWhiteSpace(item.Spec.WorkItemType));
    }

    [Fact]
    public void Validate_DuplicateWorkItemIds_ReportsError()
    {
        ManifestDocument manifest = CreateManifest(
            new WorkItem { Id = WorkItemId.FromLocalId("same"), Type = "Task", Title = "One" },
            new WorkItem { Id = WorkItemId.FromLocalId("SAME"), Type = "Task", Title = "Two" });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        report.Issues.ShouldContain(issue => issue.Code == ValidationCodes.DuplicateWorkItemKey);
    }

    [Fact]
    public void Validate_QuotedNumericLocalId_ReportsAmbiguousNumericId()
    {
        ManifestDocument manifest = CreateManifest(
            new WorkItem { Id = WorkItemId.FromLocalId("12345"), Type = "Task", Title = "Root" });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        ValidationIssue issue = report.Issues.Single(candidate => candidate.Code == ValidationCodes.AmbiguousNumericId);
        issue.Location.ShouldBe("items[0].id");
    }

    [Theory]
    [InlineData("-123")]
    [InlineData("+123")]
    public void Validate_QuotedSignedNumericLocalId_ReportsAmbiguousNumericId(string localId)
    {
        ManifestDocument manifest = CreateManifest(
            new WorkItem { Id = WorkItemId.FromLocalId(localId), Type = "Task", Title = "Root" });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        ValidationIssue issue = report.Issues.Single(candidate => candidate.Code == ValidationCodes.AmbiguousNumericId);
        issue.Location.ShouldBe("items[0].id");
    }

    [Fact]
    public void Validate_DuplicatePositiveTfsIds_ReportsDuplicateWorkItemKey()
    {
        ManifestDocument manifest = CreateManifest(
            new WorkItem { Id = WorkItemId.FromTfsId(42) },
            new WorkItem { Id = WorkItemId.FromTfsId(42) });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        ValidationIssue issue = report.Issues.Single(candidate => candidate.Code == ValidationCodes.DuplicateWorkItemKey);
        issue.Location.ShouldBe("items[1].id");
        issue.Message.ShouldContain("42");
    }

    [Fact]
    public void Validate_NonPositiveTfsId_ReportsInvalidSchema()
    {
        ManifestDocument manifest = CreateManifest(new WorkItem { Id = WorkItemId.FromTfsId(0) });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        report.Issues.ShouldContain(issue =>
            issue.Code == ValidationCodes.InvalidSchema &&
            issue.Location == "items[0].id");
    }

    [Fact]
    public void Validate_BothDescriptionSources_ReportsConflict()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        directory.WriteFile("description.md", "# Body");
        ManifestDocument manifest = CreateManifest(
            Path.Combine(directory.Path, "manifest.yaml"),
            new WorkItem
            {
                Id = WorkItemId.FromTfsId(1),
                Title = "Root",
                Description = "# Inline",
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
            new WorkItem
            {
                Id = WorkItemId.FromTfsId(1),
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
            new WorkItem
            {
                Id = WorkItemId.FromTfsId(1),
                Title = "Root",
                DescriptionFile = "docs/description.md",
            });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeFalse();
        report.Items[0].Spec.DescriptionFile.ShouldBe(descriptionPath);
    }

    [Fact]
    public void Validate_AnonymousCreateWithoutTypeOrTitle_ReportsMissingValues()
    {
        ManifestDocument manifest = CreateManifest(new WorkItem());

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        report.Issues.Count(issue => issue.Code == ValidationCodes.MissingRequiredValue).ShouldBe(2);
    }

    [Fact]
    public void Validate_AnonymousCreateWithTypeAndTitle_ResolvesWithoutId()
    {
        ManifestDocument manifest = CreateManifest(new WorkItem { Type = "Task", Title = "Root" });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeFalse();
        report.Items[0].Id.IsPresent.ShouldBeFalse();
        report.Items[0].Spec.WorkItemType.ShouldBe("Task");
    }

    [Fact]
    public void Validate_UpdateWithTfsId_DoesNotRequireTypeOrTitle()
    {
        ManifestDocument manifest = CreateManifest(new WorkItem { Id = WorkItemId.FromTfsId(42) });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeFalse();
        report.Items[0].Id.TfsId.ShouldBe(42);
        report.Items[0].Id.LocalId.ShouldBeNull();
    }

    [Fact]
    public void Validate_ChildDeclaredBeforeParent_ResolvesParentReference()
    {
        ManifestDocument manifest = CreateManifest(
            new WorkItem
            {
                Id = WorkItemId.FromLocalId("child"),
                Type = "Task",
                Title = "Child",
                Links = Links(("parent", LinkValue.FromScalar(new LinkTarget { LocalId = "root" }))),
            },
            new WorkItem { Id = WorkItemId.FromLocalId("root"), Type = "Task", Title = "Root" });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeFalse();
        ResolvedWorkItem child = report.Items.Single(item => item.Id.LocalId == "child");
        LinkTarget parent = child.Parent.ShouldNotBeNull();
        parent.LocalId.ShouldBe("root");
        parent.Id.ShouldBeNull();
        child.Links.ShouldBeEmpty();
    }

    [Fact]
    public void Validate_ParentDeclaredAsAliasAndReference_ResolvesSingleParent()
    {
        ManifestDocument manifest = CreateManifest(
            new WorkItem
            {
                Id = WorkItemId.FromLocalId("child"),
                Type = "Task",
                Title = "Child",
                Links = Links(
                    ("parent", LinkValue.FromScalar(new LinkTarget { LocalId = "root" })),
                    ("System.LinkTypes.Hierarchy-Reverse", LinkValue.FromScalar(new LinkTarget { LocalId = "root" }))),
            },
            new WorkItem { Id = WorkItemId.FromLocalId("root"), Type = "Task", Title = "Root" });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeFalse();
        ResolvedWorkItem child = report.Items.Single(item => item.Id.LocalId == "child");
        child.Parent!.LocalId.ShouldBe("root");
        child.Links.ShouldBeEmpty();
    }

    [Fact]
    public void Validate_ParentDeclaredNull_ClearsParent()
    {
        ManifestDocument manifest = CreateManifest(
            new WorkItem { Id = WorkItemId.FromTfsId(1), Links = Links(("parent", LinkValue.ExplicitNull())) });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeFalse();
        report.Items[0].Parent.ShouldBeNull();
        report.Items[0].ClearsParent.ShouldBeTrue();
    }

    [Fact]
    public void Validate_NonPositiveParentLinkId_ReportsInvalidLinkTargetId()
    {
        ManifestDocument manifest = CreateManifest(
            new WorkItem
            {
                Id = WorkItemId.FromLocalId("child"),
                Type = "Task",
                Title = "Child",
                Links = Links(("parent", LinkValue.FromScalar(new LinkTarget { Id = 0 }))),
            });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        report.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidLinkTargetId);
    }

    [Fact]
    public void Validate_UnknownParent_ReportsError()
    {
        ManifestDocument manifest = CreateManifest(
            new WorkItem
            {
                Id = WorkItemId.FromLocalId("child"),
                Type = "Task",
                Title = "Child",
                Links = Links(("parent", LinkValue.FromScalar(new LinkTarget { LocalId = "ghost" }))),
            });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        report.Issues.ShouldContain(issue => issue.Code == ValidationCodes.UnknownParent);
    }

    [Fact]
    public void Validate_SelfParent_ReportsCycle()
    {
        ManifestDocument manifest = CreateManifest(
            new WorkItem
            {
                Id = WorkItemId.FromLocalId("a"),
                Type = "Task",
                Title = "A",
                Links = Links(("parent", LinkValue.FromScalar(new LinkTarget { LocalId = "a" }))),
            });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        ValidationIssue issue = report.Issues.Single(candidate => candidate.Code == ValidationCodes.ParentCycle);
        issue.Message.ShouldContain("a -> a");
    }

    [Fact]
    public void Validate_ParentCycle_ReportsClearChain()
    {
        ManifestDocument manifest = CreateManifest(
            new WorkItem
            {
                Id = WorkItemId.FromLocalId("a"),
                Type = "Task",
                Title = "A",
                Links = Links(("parent", LinkValue.FromScalar(new LinkTarget { LocalId = "b" }))),
            },
            new WorkItem
            {
                Id = WorkItemId.FromLocalId("b"),
                Type = "Task",
                Title = "B",
                Links = Links(("parent", LinkValue.FromScalar(new LinkTarget { LocalId = "c" }))),
            },
            new WorkItem
            {
                Id = WorkItemId.FromLocalId("c"),
                Type = "Task",
                Title = "C",
                Links = Links(("parent", LinkValue.FromScalar(new LinkTarget { LocalId = "a" }))),
            });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        ValidationIssue issue = report.Issues.Single(candidate => candidate.Code == ValidationCodes.ParentCycle);
        issue.Message.ShouldContain("a -> b -> c -> a");
    }

    [Fact]
    public void Validate_MissingPreset_ReportsError()
    {
        ManifestDocument manifest = CreateManifest(
            new WorkItem
            {
                Id = WorkItemId.FromLocalId("root"),
                Presets = ["ghost"],
                Type = "Task",
                Title = "Root",
            });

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
            new Preset
            {
                Name = "base",
                Type = "Task",
                Fields = Fields(("System.Tags", FieldValue.FromList(["default"]))),
            },
        ]);
        ManifestDocument manifest = new()
        {
            Version = "1",
            Tfs = new TfsSettings { Project = "P" },
            Defaults = new WorkItemTemplate { Presets = ["base"], Type = "Task" },
            Items = [new WorkItem { Id = WorkItemId.FromLocalId("root"), Title = "Root" }],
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
            Tfs = new TfsSettings { Project = "P" },
            Defaults = new WorkItemTemplate { Type = "Bug" },
            Items = [new WorkItem { Id = WorkItemId.FromLocalId("root"), Title = "Root" }],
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
            new Preset
            {
                Name = "base",
                Type = "Feature",
                Fields = Fields(("a", FieldValue.FromScalar("base"))),
            },
            new Preset
            {
                Name = "other",
                Type = "Task",
                Fields = Fields(("b", FieldValue.FromScalar("other"))),
            },
        ]);
        ManifestDocument manifest = new()
        {
            Version = "1",
            Tfs = new TfsSettings { Project = "P" },
            Defaults = new WorkItemTemplate { Presets = ["base"] },
            Items = [new WorkItem { Id = WorkItemId.FromLocalId("root"), Presets = ["other"], Title = "Root" }],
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
            Tfs = new TfsSettings { Project = "P" },
            Defaults = new WorkItemTemplate { Presets = ["ghost"] },
            Items = [new WorkItem { Id = WorkItemId.FromTfsId(1) }],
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
            new Preset
            {
                Name = "base",
                Fields = Fields(("System.Tags", FieldValue.FromList(["Alpha", "beta"]))),
            },
        ]);
        ManifestDocument manifest = CreateManifest(
            new WorkItem
            {
                Id = WorkItemId.FromLocalId("root"),
                Presets = ["base"],
                Type = "Task",
                Title = "Root",
                Fields = Fields(("System.Tags", FieldValue.FromList(["alpha", "gamma"]))),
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
            Defaults = new WorkItemTemplate(),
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
            new Preset { Name = "base", Type = "Task", HtmlProfile = "inline-styled" },
        ]);
        ManifestDocument manifest = new()
        {
            Version = "1",
            Tfs = new TfsSettings { Project = "P" },
            Defaults = new WorkItemTemplate { HtmlProfile = "plain" },
            Items = [new WorkItem { Id = WorkItemId.FromLocalId("root"), Presets = ["base"], Title = "Root" }],
        };

        ValidationReport report = ManifestValidator.Validate(manifest, new PresetResolver(catalog));

        report.HasErrors.ShouldBeFalse();
        report.Items[0].Spec.HtmlProfile.ShouldBe("inline-styled");
    }

    [Fact]
    public void Validate_ItemPresetFieldAlias_OverridesDefaultsAlias()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new Preset
            {
                Name = "base",
                Type = "Task",
                FieldAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["area"] = "System.AreaPath",
                },
                Fields = Fields(("area", FieldValue.FromScalar("PresetArea"))),
            },
        ]);
        ManifestDocument manifest = CreateManifest(
            new WorkItem
            {
                Id = WorkItemId.FromLocalId("root"),
                Presets = ["base"],
                Title = "Root",
            }) with
        {
            Defaults = new WorkItemTemplate
            {
                FieldAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["area"] = "System.IterationPath",
                },
            },
        };

        ValidationReport report = ManifestValidator.Validate(manifest, new PresetResolver(catalog));

        report.HasErrors.ShouldBeFalse();
        IReadOnlyDictionary<string, string> fields = report.Items[0].Spec.Fields;
        fields.ContainsKey("area").ShouldBeFalse();
        fields.ContainsKey("System.IterationPath").ShouldBeFalse();
        fields["System.AreaPath"].ShouldBe("PresetArea");
    }

    [Fact]
    public void Validate_ItemFieldAlias_OverridesPresetAlias()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new Preset
            {
                Name = "base",
                Type = "Task",
                FieldAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["area"] = "System.AreaPath",
                },
            },
        ]);
        ManifestDocument manifest = CreateManifest(
            new WorkItem
            {
                Id = WorkItemId.FromLocalId("root"),
                Presets = ["base"],
                Title = "Root",
                FieldAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["area"] = "Custom.Area",
                },
                Fields = Fields(("area", FieldValue.FromScalar("ItemArea"))),
            });

        ValidationReport report = ManifestValidator.Validate(manifest, new PresetResolver(catalog));

        report.HasErrors.ShouldBeFalse();
        IReadOnlyDictionary<string, string> fields = report.Items[0].Spec.Fields;
        fields.ContainsKey("System.AreaPath").ShouldBeFalse();
        fields["Custom.Area"].ShouldBe("ItemArea");
    }

    [Fact]
    public void Validate_ItemAliasAndCanonicalName_MergeIntoOneField()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new Preset
            {
                Name = "base",
                Type = "Task",
                FieldAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["priority"] = "Microsoft.VSTS.Common.Priority",
                },
                Fields = Fields(("priority", FieldValue.FromScalar("2"))),
            },
        ]);
        ManifestDocument manifest = CreateManifest(
            new WorkItem
            {
                Id = WorkItemId.FromLocalId("root"),
                Presets = ["base"],
                Title = "Root",
                Fields = Fields(("Microsoft.VSTS.Common.Priority", FieldValue.FromScalar("1"))),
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
            new WorkItem
            {
                Id = WorkItemId.FromTfsId(1),
                Fields = Fields(
                    ("priority", FieldValue.FromScalar("2")),
                    ("Microsoft.VSTS.Common.Priority", FieldValue.FromScalar("1"))),
            }) with
        {
            Defaults = new WorkItemTemplate
            {
                FieldAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["priority"] = "Microsoft.VSTS.Common.Priority",
                },
            },
        };

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        report.Issues.ShouldContain(issue => issue.Code == ValidationCodes.FieldAliasCollision);
    }

    [Fact]
    public void Validate_ReservedDefaultsFieldAlias_ReportsError()
    {
        ManifestDocument manifest = CreateManifest(new WorkItem { Id = WorkItemId.FromTfsId(1) }) with
        {
            Defaults = new WorkItemTemplate
            {
                FieldAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["title"] = "System.Title",
                },
            },
        };

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        ValidationIssue issue = report.Issues.Single(candidate => candidate.Code == ValidationCodes.ReservedFieldAlias);
        issue.Location!.ShouldContain("defaults.fieldAliases.title");
    }

    [Fact]
    public void Validate_DefaultsFieldsWithoutPresets_ApplyAndItemOverrides()
    {
        ManifestDocument manifest = new()
        {
            Version = "1",
            Tfs = new TfsSettings { Project = "P" },
            Defaults = new WorkItemTemplate
            {
                Fields = Fields(
                    ("Custom.Priority", FieldValue.FromScalar("2")),
                    ("System.AreaPath", FieldValue.FromScalar("Area"))),
            },
            Items =
            [
                new WorkItem
                {
                    Id = WorkItemId.FromLocalId("root"),
                    Type = "Task",
                    Title = "Root",
                    Fields = Fields(("Custom.Priority", FieldValue.FromScalar("1"))),
                },
            ],
        };

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeFalse();
        IReadOnlyDictionary<string, string> fields = report.Items[0].Spec.Fields;
        fields["Custom.Priority"].ShouldBe("1");
        fields["System.AreaPath"].ShouldBe("Area");
    }

    [Fact]
    public void Validate_DefaultsFieldAliases_NormalizeDefaultsAndItemFields()
    {
        ManifestDocument manifest = new()
        {
            Version = "1",
            Tfs = new TfsSettings { Project = "P" },
            Defaults = new WorkItemTemplate
            {
                FieldAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["priority"] = "Microsoft.VSTS.Common.Priority",
                },
                Fields = Fields(("priority", FieldValue.FromScalar("2"))),
            },
            Items =
            [
                new WorkItem
                {
                    Id = WorkItemId.FromLocalId("root"),
                    Type = "Task",
                    Title = "Root",
                    Fields = Fields(("priority", FieldValue.FromScalar("3"))),
                },
            ],
        };

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeFalse();
        IReadOnlyDictionary<string, string> fields = report.Items[0].Spec.Fields;
        fields.Count.ShouldBe(1);
        fields["Microsoft.VSTS.Common.Priority"].ShouldBe("3");
    }

    [Fact]
    public void Validate_DefaultsPresetFieldsAndDefaultsFields_MergeWithDefaultsWinning()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new Preset
            {
                Name = "base",
                Type = "Task",
                Fields = Fields(
                    ("Preset.Only", FieldValue.FromScalar("preset")),
                    ("Shared", FieldValue.FromScalar("preset")),
                    ("System.Tags", FieldValue.FromList(["preset"]))),
            },
        ]);
        ManifestDocument manifest = new()
        {
            Version = "1",
            Tfs = new TfsSettings { Project = "P" },
            Defaults = new WorkItemTemplate
            {
                Presets = ["base"],
                Type = "Bug",
                Fields = Fields(
                    ("Shared", FieldValue.FromScalar("defaults")),
                    ("System.Tags", FieldValue.FromList(["defaults"]))),
            },
            Items =
            [
                new WorkItem
                {
                    Id = WorkItemId.FromLocalId("root"),
                    Title = "Root",
                    Fields = Fields(("System.Tags", FieldValue.FromList(["item"]))),
                },
            ],
        };

        ValidationReport report = ManifestValidator.Validate(manifest, new PresetResolver(catalog));

        report.HasErrors.ShouldBeFalse();
        report.Items[0].Spec.WorkItemType.ShouldBe("Bug");
        report.Items[0].Spec.Fields["Preset.Only"].ShouldBe("preset");
        report.Items[0].Spec.Fields["Shared"].ShouldBe("defaults");
        report.Items[0].Spec.Tags.ShouldBe(["preset", "defaults", "item"], ignoreOrder: false);
    }

    [Fact]
    public void Validate_ItemPresets_ReplaceDefaultsPresetsAndKeepDefaultsFallback()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new Preset
            {
                Name = "base",
                Type = "Feature",
                Fields = Fields(
                    ("Preset.Base", FieldValue.FromScalar("base")),
                    ("System.Tags", FieldValue.FromList(["base"]))),
            },
            new Preset
            {
                Name = "other",
                Fields = Fields(
                    ("Preset.Other", FieldValue.FromScalar("other")),
                    ("System.Tags", FieldValue.FromList(["other"]))),
            },
        ]);
        ManifestDocument manifest = new()
        {
            Version = "1",
            Tfs = new TfsSettings { Project = "P" },
            Defaults = new WorkItemTemplate
            {
                Presets = ["base"],
                Type = "Bug",
                HtmlProfile = "plain",
                FieldAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["area"] = "System.AreaPath",
                },
                Fields = Fields(
                    ("Defaults.Only", FieldValue.FromScalar("defaults")),
                    ("System.Tags", FieldValue.FromList(["defaults"]))),
            },
            Items =
            [
                new WorkItem
                {
                    Id = WorkItemId.FromLocalId("root"),
                    Presets = ["other"],
                    Title = "Root",
                    Fields = Fields(("area", FieldValue.FromScalar("ItemArea"))),
                },
            ],
        };

        ValidationReport report = ManifestValidator.Validate(manifest, new PresetResolver(catalog));

        report.HasErrors.ShouldBeFalse();
        WorkItemSpec spec = report.Items[0].Spec;
        spec.WorkItemType.ShouldBe("Bug");
        spec.HtmlProfile.ShouldBe("plain");
        spec.Fields.ContainsKey("Preset.Base").ShouldBeFalse();
        spec.Fields["Preset.Other"].ShouldBe("other");
        spec.Fields["Defaults.Only"].ShouldBe("defaults");
        spec.Fields["System.AreaPath"].ShouldBe("ItemArea");
        spec.Tags.ShouldBe(["defaults", "other"], ignoreOrder: false);
    }

    [Fact]
    public void Validate_ItemPresetsType_OverridesDefaultsType()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new Preset { Name = "other", Type = "Task" },
        ]);
        ManifestDocument manifest = new()
        {
            Version = "1",
            Tfs = new TfsSettings { Project = "P" },
            Defaults = new WorkItemTemplate { Type = "Bug" },
            Items = [new WorkItem { Id = WorkItemId.FromLocalId("root"), Presets = ["other"], Title = "Root" }],
        };

        ValidationReport report = ManifestValidator.Validate(manifest, new PresetResolver(catalog));

        report.HasErrors.ShouldBeFalse();
        report.Items[0].Spec.WorkItemType.ShouldBe("Task");
    }

    [Fact]
    public void Validate_DefaultsLinkAliases_ResolveItemLinks()
    {
        ManifestDocument manifest = new()
        {
            Version = "1",
            Tfs = new TfsSettings { Project = "P" },
            Defaults = new WorkItemTemplate
            {
                LinkAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["blocks"] = "Custom.Link.Blocks",
                },
            },
            Items =
            [
                new WorkItem
                {
                    Id = WorkItemId.FromTfsId(1),
                    Links = Links(("blocks", LinkValue.FromScalar(new LinkTarget { Id = 2 }))),
                },
                new WorkItem { Id = WorkItemId.FromTfsId(2) },
            ],
        };

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeFalse();
        report.Items.Single(item => item.Id.TfsId == 1).Links.ShouldHaveSingleItem()
            .RelationType.ShouldBe("Custom.Link.Blocks");
    }

    [Fact]
    public void Validate_ReservedDefaultsLinkAlias_ReportsInvalidSchema()
    {
        ManifestDocument manifest = CreateManifest(new WorkItem { Id = WorkItemId.FromTfsId(1) }) with
        {
            Defaults = new WorkItemTemplate
            {
                LinkAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["parent"] = "System.LinkTypes.Related",
                },
            },
        };

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        ValidationIssue issue = report.Issues.Single(candidate =>
            candidate.Code == ValidationCodes.InvalidSchema
            && candidate.Message.Contains("links.parent", StringComparison.Ordinal));
        issue.Location!.ShouldContain("defaults.linkAliases.parent");
    }

    [Fact]
    public void Validate_DefaultsFieldsWithAliasAndTarget_ReportsCollision()
    {
        ManifestDocument manifest = CreateManifest(new WorkItem { Id = WorkItemId.FromTfsId(1) }) with
        {
            Defaults = new WorkItemTemplate
            {
                FieldAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["priority"] = "Microsoft.VSTS.Common.Priority",
                },
                Fields = Fields(
                    ("priority", FieldValue.FromScalar("2")),
                    ("Microsoft.VSTS.Common.Priority", FieldValue.FromScalar("1"))),
            },
        };

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        ValidationIssue issue = report.Issues.Single(candidate => candidate.Code == ValidationCodes.FieldAliasCollision);
        issue.Location!.ShouldBe("defaults.fields");
    }

    [Fact]
    public void Validate_ReservedFieldInDefaultsFields_ReportsReservedField()
    {
        ManifestDocument manifest = CreateManifest(new WorkItem { Id = WorkItemId.FromTfsId(1) }) with
        {
            Defaults = new WorkItemTemplate
            {
                Fields = Fields(("System.Title", FieldValue.FromScalar("Reserved"))),
            },
        };

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        ValidationIssue issue = report.Issues.Single(candidate => candidate.Code == ValidationCodes.ReservedField);
        issue.Location!.ShouldContain("defaults.fields");
    }

    [Fact]
    public void Validate_MissingDefaultsPreset_ReportsSingleIssue()
    {
        ManifestDocument manifest = new()
        {
            Version = "1",
            Tfs = new TfsSettings { Project = "P" },
            Defaults = new WorkItemTemplate { Presets = ["ghost"] },
            Items =
            [
                new WorkItem { Id = WorkItemId.FromTfsId(1) },
                new WorkItem { Id = WorkItemId.FromTfsId(2) },
            ],
        };

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        report.Issues.Count(issue => issue.Code == ValidationCodes.MissingPreset).ShouldBe(1);
        report.Issues.ShouldContain(issue => issue.Location == "defaults.presets");
    }

    [Fact]
    public void Validate_InheritPolicyOnScalarField_ReportsPolicyOnScalar()
    {
        ManifestDocument manifest = CreateManifest(
            new WorkItem
            {
                Id = WorkItemId.FromTfsId(1),
                Inherit = new InheritPolicy
                {
                    Fields = new Dictionary<string, InheritMode>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["System.AreaPath"] = InheritMode.Override,
                    },
                },
            });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        ValidationIssue issue = report.Issues.Single(candidate => candidate.Code == ValidationCodes.PolicyOnScalar);
        issue.Location.ShouldBe("items[0].inherit.fields.System.AreaPath");
    }

    [Fact]
    public void Validate_ReconcilePolicyOnParentLink_ReportsPolicyOnScalar()
    {
        ManifestDocument manifest = CreateManifest(
            new WorkItem
            {
                Id = WorkItemId.FromTfsId(1),
                Reconcile = new ReconcilePolicy
                {
                    Links = new Dictionary<string, ReconcileMode>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["parent"] = ReconcileMode.Replace,
                    },
                },
            });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        ValidationIssue issue = report.Issues.Single(candidate => candidate.Code == ValidationCodes.PolicyOnScalar);
        issue.Location.ShouldBe("items[0].reconcile.links.parent");
    }

    [Fact]
    public void Validate_PoliciesOnTagsFieldAndMultiTargetLinks_AreAllowed()
    {
        ManifestDocument manifest = CreateManifest(
            new WorkItem
            {
                Id = WorkItemId.FromTfsId(1),
                Inherit = new InheritPolicy
                {
                    Fields = new Dictionary<string, InheritMode>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["Tags"] = InheritMode.Override,
                    },
                },
                Reconcile = new ReconcilePolicy
                {
                    Fields = new Dictionary<string, ReconcileMode>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["System.Tags"] = ReconcileMode.Replace,
                    },
                    Links = new Dictionary<string, ReconcileMode>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["related"] = ReconcileMode.Replace,
                    },
                },
            });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeFalse();
    }

    [Fact]
    public void Validate_DefaultsReconcile_CascadesPresetThenDefaults()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new Preset
            {
                Name = "base",
                Reconcile = new ReconcilePolicy
                {
                    Links = new Dictionary<string, ReconcileMode>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["related"] = ReconcileMode.Replace,
                    },
                },
            },
        ]);
        ManifestDocument manifest = new()
        {
            Version = "1",
            Tfs = new TfsSettings { Project = "P" },
            Defaults = new WorkItemTemplate
            {
                Presets = ["base"],
                Reconcile = new ReconcilePolicy
                {
                    Fields = new Dictionary<string, ReconcileMode>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["System.Tags"] = ReconcileMode.Replace,
                    },
                },
            },
            Items = [new WorkItem { Id = WorkItemId.FromTfsId(1) }],
        };

        ValidationReport report = ManifestValidator.Validate(manifest, new PresetResolver(catalog));

        report.HasErrors.ShouldBeFalse();
        ReconcilePolicy reconcile = report.Items.ShouldHaveSingleItem().Reconcile;
        reconcile.GetField(WorkItemFields.Tags).ShouldBe(ReconcileMode.Replace);
        reconcile.GetLink("System.LinkTypes.Related").ShouldBe(ReconcileMode.Replace);
    }

    [Fact]
    public void Validate_ItemReconcile_CascadesItemThenPresetThenDefaults()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new Preset
            {
                Name = "leaf",
                Reconcile = new ReconcilePolicy
                {
                    Fields = new Dictionary<string, ReconcileMode>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["System.Tags"] = ReconcileMode.Append,
                    },
                    Links = new Dictionary<string, ReconcileMode>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["related"] = ReconcileMode.Append,
                    },
                },
            },
        ]);
        ManifestDocument manifest = new()
        {
            Version = "1",
            Tfs = new TfsSettings { Project = "P" },
            Defaults = new WorkItemTemplate
            {
                Reconcile = new ReconcilePolicy
                {
                    Fields = new Dictionary<string, ReconcileMode>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["System.Tags"] = ReconcileMode.Replace,
                    },
                    Links = new Dictionary<string, ReconcileMode>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["related"] = ReconcileMode.Replace,
                    },
                },
            },
            Items =
            [
                new WorkItem
                {
                    Id = WorkItemId.FromTfsId(1),
                    Presets = ["leaf"],
                    Reconcile = new ReconcilePolicy
                    {
                        Fields = new Dictionary<string, ReconcileMode>(StringComparer.OrdinalIgnoreCase)
                        {
                            ["System.Tags"] = ReconcileMode.Replace,
                        },
                    },
                },
            ],
        };

        ValidationReport report = ManifestValidator.Validate(manifest, new PresetResolver(catalog));

        report.HasErrors.ShouldBeFalse();
        ReconcilePolicy reconcile = report.Items.ShouldHaveSingleItem().Reconcile;
        reconcile.GetField(WorkItemFields.Tags).ShouldBe(ReconcileMode.Replace);
        reconcile.GetLink("System.LinkTypes.Related").ShouldBe(ReconcileMode.Append);
    }

    private static Dictionary<string, FieldValue> Fields(
        params (string Key, FieldValue Value)[] fields)
    {
        Dictionary<string, FieldValue> result = new(StringComparer.OrdinalIgnoreCase);
        foreach ((string key, FieldValue value) in fields)
        {
            result[key] = value;
        }

        return result;
    }

    private static Dictionary<string, LinkValue> Links(
        params (string Key, LinkValue Value)[] links)
    {
        Dictionary<string, LinkValue> result = new(StringComparer.OrdinalIgnoreCase);
        foreach ((string key, LinkValue value) in links)
        {
            result[key] = value;
        }

        return result;
    }

    private static ValidationReport Validate(ManifestDocument manifest) => ManifestValidator.Validate(manifest, new PresetResolver(new PresetCatalog([])));

    private static ManifestDocument CreateManifest(params WorkItem[] items) => CreateManifest(null, items);

    private static ManifestDocument CreateManifest(
        string? sourcePath,
        params WorkItem[] items)
    {
        return new ManifestDocument
        {
            Version = "1",
            Tfs = new TfsSettings { Project = "TestProject" },
            SourcePath = sourcePath,
            Items = items,
        };
    }
}
