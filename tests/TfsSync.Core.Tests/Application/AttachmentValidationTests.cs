using TfsSync.Core.Application;
using TfsSync.Core.Domain;
using TfsSync.Core.Infrastructure.Yaml;
using TfsSync.Core.Tests.TestSupport;

namespace TfsSync.Core.Tests.Application;

public sealed class AttachmentValidationTests
{
    [Fact]
    public void ManifestLoader_ParsesScalarAndObjectAttachments()
    {
        const string yaml = """
            version: 1
            items:
              - id: root
                type: Task
                title: Root
                attachments:
                  - docs/a.pdf
                  - path: docs/b.pdf
                    name: custom.pdf
                    comment: Specification
            """;

        Result<ManifestDocument> result = new ManifestLoader().Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        IReadOnlyList<WorkItemAttachment> attachments = result.Value.Items[0].Attachments;
        attachments.Count.ShouldBe(2);
        attachments[0].Path.ShouldBe("docs/a.pdf");
        attachments[0].Name.ShouldBeNull();
        attachments[0].EffectiveFileName.ShouldBe("a.pdf");
        attachments[1].Path.ShouldBe("docs/b.pdf");
        attachments[1].Name.ShouldBe("custom.pdf");
        attachments[1].Comment.ShouldBe("Specification");
        attachments[1].EffectiveFileName.ShouldBe("custom.pdf");
    }

    [Fact]
    public void PresetLoader_ParsesAttachments()
    {
        const string yaml = """
            name: with-attachments
            attachments:
              - docs/base.pdf
              - path: docs/spec.pdf
                name: spec.pdf
                comment: Details
            """;

        Result<IReadOnlyList<Preset>> result = new PresetLoader().Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        IReadOnlyList<WorkItemAttachment> attachments = result.Value[0].Attachments;
        attachments.Count.ShouldBe(2);
        attachments[0].Path.ShouldBe("docs/base.pdf");
        attachments[1].Name.ShouldBe("spec.pdf");
        attachments[1].Comment.ShouldBe("Details");
    }

    [Theory]
    [InlineData("version: 1\nitems:\n  - id: root\n    attachments: docs/a.pdf")]
    [InlineData("version: 1\nitems:\n  - id: root\n    attachments:\n      - path: a.pdf\n        bogus: x")]
    [InlineData("version: 1\nitems:\n  - id: root\n    attachments:\n      - path: a.pdf\n        name: nested/a.pdf")]
    [InlineData("version: 1\nitems:\n  - id: root\n    attachments:\n      - path:\n          nested: x")]
    public void ManifestLoader_InvalidAttachments_ReportInvalidSchema(string yaml)
    {
        Result<ManifestDocument> result = new ManifestLoader().Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidSchema);
    }

    [Fact]
    public void Validate_MergesPresetDefaultsAndItemAttachments()
    {
        PresetCatalog catalog = new(
        [
            new Preset
            {
                Name = "base",
                Attachments = [new WorkItemAttachment { Path = "base.txt" }],
            },
            new Preset
            {
                Name = "leaf",
                Attachments =
                [
                    new WorkItemAttachment { Path = "leaf.txt" },
                    new WorkItemAttachment { Path = "shared.txt", Comment = "preset" },
                ],
            },
        ]);
        ManifestDocument manifest = new()
        {
            Version = "1",
            Tfs = new TfsSettings { Project = "P" },
            Defaults = new WorkItemTemplate
            {
                Presets = ["base"],
                Attachments =
                [
                    new WorkItemAttachment { Path = "defaults.txt" },
                    new WorkItemAttachment { Path = "shared.txt", Comment = "defaults" },
                ],
            },
            Items =
            [
                new WorkItem
                {
                    Id = WorkItemId.FromLocalId("root"),
                    Type = "Task",
                    Title = "Root",
                    Presets = ["leaf"],
                    Attachments =
                    [
                        new WorkItemAttachment { Path = "item.txt" },
                        new WorkItemAttachment { Path = "SHARED.txt", Comment = "item" },
                    ],
                },
            ],
        };

        ValidationReport report = ManifestValidator.Validate(manifest, new PresetResolver(catalog));

        report.HasErrors.ShouldBeFalse();
        IReadOnlyList<WorkItemAttachment> attachments = report.Items[0].Spec.Attachments;
        attachments.Select(static attachment => attachment.Path).ShouldBe(
            ["base.txt", "defaults.txt", "SHARED.txt", "leaf.txt", "item.txt"],
            ignoreOrder: false);
        attachments.Single(attachment => string.Equals(attachment.Path, "shared.txt", StringComparison.OrdinalIgnoreCase))
            .Comment.ShouldBe("item");
    }

    [Fact]
    public void Validate_MissingAttachmentFile_ReportsAttachmentFileNotFound()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        ManifestDocument manifest = CreateManifest(
            Path.Combine(directory.Path, "manifest.yaml"),
            new WorkItem
            {
                Id = WorkItemId.FromTfsId(1),
                Attachments = [new WorkItemAttachment { Path = "docs/missing.pdf" }],
            });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        report.Issues.ShouldContain(issue =>
            issue.Code == ValidationCodes.AttachmentFileNotFound
            && issue.Location == "items[0].attachments");
    }

    [Fact]
    public void Validate_AbsoluteAttachmentPath_ReportsAttachmentPathOutOfBounds()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        string absolutePath = Path.GetFullPath(Path.Combine(directory.Path, "outside.pdf"));
        ManifestDocument manifest = CreateManifest(
            Path.Combine(directory.Path, "manifest.yaml"),
            new WorkItem
            {
                Id = WorkItemId.FromTfsId(1),
                Attachments = [new WorkItemAttachment { Path = absolutePath }],
            });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        report.Issues.ShouldContain(issue =>
            issue.Code == ValidationCodes.AttachmentPathOutOfBounds
            && issue.Location == "items[0].attachments");
    }

    [Fact]
    public void Validate_MissingInlineDescriptionImage_ReportsAttachmentFileNotFound()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        ManifestDocument manifest = CreateManifest(
            Path.Combine(directory.Path, "manifest.yaml"),
            new WorkItem
            {
                Id = WorkItemId.FromTfsId(1),
                Description = "![diagram](images/missing.png)",
            });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        report.Issues.ShouldContain(issue =>
            issue.Code == ValidationCodes.AttachmentFileNotFound
            && issue.Location == "items[0].description");
    }

    [Fact]
    public void Validate_TraversingInlineDescriptionImage_ReportsAttachmentPathOutOfBounds()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        ManifestDocument manifest = CreateManifest(
            Path.Combine(directory.Path, "manifest.yaml"),
            new WorkItem
            {
                Id = WorkItemId.FromTfsId(1),
                Description = "![diagram](../outside.png)",
            });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        report.Issues.ShouldContain(issue =>
            issue.Code == ValidationCodes.AttachmentPathOutOfBounds
            && issue.Location == "items[0].description");
    }

    [Fact]
    public void Validate_DescriptionFileImage_ResolvesFromDescriptionDirectory()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        directory.WriteFile("docs/body.md", "![diagram](images/missing.png)");
        ManifestDocument manifest = CreateManifest(
            Path.Combine(directory.Path, "manifest.yaml"),
            new WorkItem
            {
                Id = WorkItemId.FromTfsId(1),
                DescriptionFile = "docs/body.md",
            });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        ValidationIssue issue = report.Issues.Single(candidate =>
            candidate.Code == ValidationCodes.AttachmentFileNotFound);
        issue.Location.ShouldBe("items[0].descriptionFile");
        issue.Message.ShouldContain("images/missing.png");
    }

    [Fact]
    public void Validate_DescriptionFileImageEscapingManifest_ReportsAttachmentPathOutOfBounds()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        directory.WriteFile("docs/body.md", "![diagram](../../outside.png)");
        ManifestDocument manifest = CreateManifest(
            Path.Combine(directory.Path, "manifest.yaml"),
            new WorkItem
            {
                Id = WorkItemId.FromTfsId(1),
                DescriptionFile = "docs/body.md",
            });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        report.Issues.ShouldContain(issue =>
            issue.Code == ValidationCodes.AttachmentPathOutOfBounds
            && issue.Location == "items[0].descriptionFile");
    }

    private static ManifestDocument CreateManifest(string sourcePath, params WorkItem[] items) => new()
    {
        Version = "1",
        Tfs = new TfsSettings { Project = "P" },
        SourcePath = sourcePath,
        Items = items,
    };

    private static ValidationReport Validate(ManifestDocument manifest) =>
        ManifestValidator.Validate(manifest, new PresetResolver(new PresetCatalog([])));
}
