using TfsSync.Core.Application;
using TfsSync.Core.Domain;

namespace TfsSync.Core.Tests.Application;

public sealed class WorkItemIdValidatorTests
{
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
