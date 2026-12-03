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
        report.Items.ShouldHaveSingleItem();

        ResolvedWorkItem feature = report.Items[0];
        feature.Key.ShouldBe("feat-yaml-sync");
        feature.Project.ShouldBe("TfsSyncSandbox");
        feature.Spec.WorkItemType.ShouldBe("Feature");
        feature.Spec.HtmlProfile.ShouldBe("inline-styled");
        feature.Spec.Fields["System.AreaPath"].ShouldBe("TfsSyncSandbox");
        feature.Spec.Tags.ShouldBe(["tfssync", "automation"], ignoreOrder: false);
        feature.Children.Count.ShouldBe(2);

        ResolvedWorkItem firstTask = feature.Children[0];
        firstTask.Spec.WorkItemType.ShouldBe("Task");
        firstTask.Spec.Fields["Microsoft.VSTS.Common.Priority"].ShouldBe("2");
        firstTask.Spec.Tags.ShouldBe(["tfssync", "backend", "dotnet"], ignoreOrder: false);

        ResolvedWorkItem secondTask = feature.Children[1];
        secondTask.Spec.Fields["Microsoft.VSTS.Common.Priority"].ShouldBe("1");
        secondTask.Spec.Tags.ShouldBe(["tfssync", "backend", "dotnet", "rest-api"], ignoreOrder: false);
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
        using var directory = new TemporaryDirectory();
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
        using var directory = new TemporaryDirectory();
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
        using var directory = new TemporaryDirectory();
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
    public void Validate_MissingPreset_ReportsError()
    {
        ManifestDocument manifest = CreateManifest(
            new WorkItemNode { Key = "root", Preset = "ghost", WorkItemType = "Task", Title = "Root" });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        report.Issues.ShouldContain(issue => issue.Code == ValidationCodes.MissingPreset);
    }

    [Fact]
    public void Validate_TagsFromPresetAndItem_DeduplicateCaseInsensitively()
    {
        var catalog = new PresetCatalog(
        [
            new PresetDocument { Name = "base", Tags = ["Alpha", "beta"] },
        ]);
        ManifestDocument manifest = CreateManifest(
            new WorkItemNode
            {
                Key = "root",
                Preset = "base",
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
        var catalog = new PresetCatalog(
        [
            new PresetDocument { Name = "base", WorkItemType = "Task", HtmlProfile = "inline-styled" },
        ]);
        ManifestDocument manifest = new()
        {
            Version = "1",
            Defaults = new ManifestDefaults { Project = "P", HtmlProfile = "plain" },
            Items = [new WorkItemNode { Key = "root", Preset = "base", Title = "Root" }],
        };

        ValidationReport report = ManifestValidator.Validate(manifest, new PresetResolver(catalog));

        report.HasErrors.ShouldBeFalse();
        report.Items[0].Spec.HtmlProfile.ShouldBe("inline-styled");
    }

    private static ValidationReport Validate(ManifestDocument manifest)
    {
        return ManifestValidator.Validate(manifest, new PresetResolver(new PresetCatalog([])));
    }

    private static ManifestDocument CreateManifest(params WorkItemNode[] items)
    {
        return CreateManifest(null, items);
    }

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
