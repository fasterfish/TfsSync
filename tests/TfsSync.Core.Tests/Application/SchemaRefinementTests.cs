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
            new PresetDocument { Name = "base", WorkItemType = "Task", HtmlProfile = "inline-styled" },
        ]);
        ManifestDocument manifest = CreateManifest(
            new WorkItemNode { Key = "root", Preset = "base", Title = "Root", HtmlProfile = "plain" }) with
        {
            Defaults = new ManifestDefaults { Project = "P", HtmlProfile = "default" },
        };

        ValidationReport report = ManifestValidator.Validate(manifest, new PresetResolver(catalog));

        report.HasErrors.ShouldBeFalse();
        report.Items[0].Spec.HtmlProfile.ShouldBe("plain");
    }

    [Fact]
    public void Validate_ReservedFieldInItemFields_ReportsReservedField()
    {
        ManifestDocument manifest = CreateManifest(
            new WorkItemNode
            {
                Key = "root",
                Id = 1,
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["System.Tags"] = "alpha; beta",
                },
            });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        ValidationIssue issue = report.Issues.Single(candidate => candidate.Code == ValidationCodes.ReservedField);
        issue.Location!.ShouldContain("fields");
        issue.Message.ShouldContain("System.Tags");
    }

    [Fact]
    public void Validate_ReservedFieldInPresetFields_ReportsReservedField()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new PresetDocument
            {
                Name = "base",
                WorkItemType = "Task",
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["system.title"] = "Preset title",
                },
            },
        ]);
        ManifestDocument manifest = CreateManifest(
            new WorkItemNode { Key = "root", Preset = "base", Title = "Root" });

        ValidationReport report = ManifestValidator.Validate(manifest, new PresetResolver(catalog));

        report.HasErrors.ShouldBeTrue();
        report.Issues.ShouldContain(issue => issue.Code == ValidationCodes.ReservedField);
    }

    private static ValidationReport Validate(ManifestDocument manifest) =>
        ManifestValidator.Validate(manifest, new PresetResolver(new PresetCatalog([])));

    private static ManifestDocument CreateManifest(params WorkItemNode[] items) =>
        new()
        {
            Version = "1",
            Defaults = new ManifestDefaults { Project = "TestProject" },
            Items = items,
        };
}
