using TfsSync.Core.Application;
using TfsSync.Core.Domain;

namespace TfsSync.Core.Tests.Application;

public sealed class SchemaRefinementTests
{
    [Fact]
    public void Validate_ItemHtmlProfile_OverridesPresetAndManifestDefault()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new Preset { Name = "base", Type = "Task", HtmlProfile = "inline-styled" },
        ]);
        ManifestDocument manifest = CreateManifest(
            new WorkItem
            {
                Id = WorkItemId.FromLocalId("root"),
                Presets = ["base"],
                Title = "Root",
                HtmlProfile = "plain",
            }) with
        {
            Defaults = new WorkItemTemplate { HtmlProfile = "default" },
        };

        ValidationReport report = ManifestValidator.Validate(manifest, new PresetResolver(catalog));

        report.HasErrors.ShouldBeFalse();
        report.Items[0].Spec.HtmlProfile.ShouldBe("plain");
    }

    [Fact]
    public void Validate_ItemFieldsSystemTags_AreAllowedAndNormalized()
    {
        ManifestDocument manifest = CreateManifest(
            new WorkItem
            {
                Id = WorkItemId.FromTfsId(1),
                Fields = Fields(("System.Tags", FieldValue.FromList(["alpha", "Alpha", " beta "]))),
            });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeFalse();
        report.Items[0].Spec.Tags.ShouldBe(["alpha", "beta"], ignoreOrder: false);
        report.Items[0].Spec.Fields.ContainsKey("System.Tags").ShouldBeFalse();
    }

    [Fact]
    public void Validate_ItemFieldsShortTagsAlias_IsAllowed()
    {
        ManifestDocument manifest = CreateManifest(
            new WorkItem
            {
                Id = WorkItemId.FromTfsId(1),
                Fields = Fields(("Tags", FieldValue.FromList(["alpha"]))),
            });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeFalse();
        report.Items[0].Spec.Tags.ShouldBe(["alpha"], ignoreOrder: false);
    }

    [Fact]
    public void Validate_ReservedFieldInItemFields_ReportsReservedField()
    {
        ManifestDocument manifest = CreateManifest(
            new WorkItem
            {
                Id = WorkItemId.FromTfsId(1),
                Fields = Fields(("System.Title", FieldValue.FromScalar("Reserved"))),
            });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        ValidationIssue issue = report.Issues.Single(candidate => candidate.Code == ValidationCodes.ReservedField);
        issue.Location!.ShouldContain("fields");
        issue.Message.ShouldContain("System.Title");
    }

    [Fact]
    public void Validate_ReservedFieldInPresetFields_ReportsReservedField()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new Preset
            {
                Name = "base",
                Type = "Task",
                Fields = Fields(("system.title", FieldValue.FromScalar("Preset title"))),
            },
        ]);
        ManifestDocument manifest = CreateManifest(
            new WorkItem { Id = WorkItemId.FromLocalId("root"), Presets = ["base"], Title = "Root" });

        ValidationReport report = ManifestValidator.Validate(manifest, new PresetResolver(catalog));

        report.HasErrors.ShouldBeTrue();
        report.Issues.ShouldContain(issue => issue.Code == ValidationCodes.ReservedField);
    }

    [Fact]
    public void Validate_UnknownItemHtmlProfile_ReportsInvalidSchema()
    {
        ManifestDocument manifest = CreateManifest(
            new WorkItem
            {
                Id = WorkItemId.FromTfsId(1),
                HtmlProfile = "fancy",
            });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        ValidationIssue issue = report.Issues.Single(candidate => candidate.Code == ValidationCodes.InvalidSchema);
        issue.Location.ShouldBe("items[0].htmlProfile");
    }

    [Fact]
    public void Validate_UnknownDefaultsHtmlProfile_ReportsInvalidSchema()
    {
        ManifestDocument manifest = CreateManifest(
            new WorkItem { Id = WorkItemId.FromTfsId(1) }) with
        {
            Defaults = new WorkItemTemplate { HtmlProfile = "fancy" },
        };

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        ValidationIssue issue = report.Issues.Single(candidate => candidate.Code == ValidationCodes.InvalidSchema);
        issue.Location.ShouldBe("defaults.htmlProfile");
    }

    [Fact]
    public void Validate_UnknownPresetHtmlProfile_ReportsInvalidSchema()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new Preset { Name = "base", Type = "Task", HtmlProfile = "fancy" },
        ]);
        ManifestDocument manifest = CreateManifest(
            new WorkItem
            {
                Id = WorkItemId.FromLocalId("root"),
                Presets = ["base"],
                Title = "Root",
            });

        ValidationReport report = ManifestValidator.Validate(manifest, new PresetResolver(catalog));

        report.HasErrors.ShouldBeTrue();
        report.Issues.ShouldContain(issue =>
            issue.Code == ValidationCodes.InvalidSchema &&
            issue.Message.Contains("htmlProfile", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_KnownHtmlProfiles_AreAccepted()
    {
        ManifestDocument manifest = CreateManifest(
            new WorkItem
            {
                Id = WorkItemId.FromTfsId(1),
                HtmlProfile = "Inline-Styled",
            });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeFalse();
        report.Items[0].Spec.HtmlProfile.ShouldBe("Inline-Styled");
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

    private static ValidationReport Validate(ManifestDocument manifest) =>
        ManifestValidator.Validate(manifest, new PresetResolver(new PresetCatalog([])));

    private static ManifestDocument CreateManifest(params WorkItem[] items) =>
        new()
        {
            Version = "1",
            Tfs = new TfsSettings { Project = "TestProject" },
            Items = items,
        };
}
