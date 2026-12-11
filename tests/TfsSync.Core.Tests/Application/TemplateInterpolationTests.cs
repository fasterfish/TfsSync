using TfsSync.Core.Application;
using TfsSync.Core.Application.Html;
using TfsSync.Core.Application.Sync;
using TfsSync.Core.Domain;
using TfsSync.Core.Infrastructure.Markdown;
using TfsSync.Core.Infrastructure.Yaml;
using TfsSync.Core.Tests.TestSupport;

namespace TfsSync.Core.Tests.Application;

public sealed class TemplateInterpolationTests
{
    [Fact]
    public void Validate_VarsDefaults_AreOverriddenByCliVariables()
    {
        const string yaml = """
            version: 1
            vars:
              title: Default
              project: Demo
            tfs:
              project: "{{project}}"
            items:
              - id: root
                type: Task
                title: "{{title}}"
            """;

        Result<ManifestDocument> loaded = new ManifestLoader().Parse(yaml);
        loaded.IsSuccess.ShouldBeTrue();
        loaded.Value.Vars["title"].ShouldBe("Default");

        ValidationReport report = ManifestValidator.Validate(
            loaded.Value,
            new PresetResolver(new PresetCatalog([])),
            new Dictionary<string, string>(StringComparer.Ordinal) { ["title"] = "Override" });

        report.HasErrors.ShouldBeFalse();
        ResolvedWorkItem item = report.Items.ShouldHaveSingleItem();
        item.Project.ShouldBe("Demo");
        item.Spec.Title.ShouldBe("Override");
    }

    [Fact]
    public void Interpolate_EscapesDoubleBracesAndPreservesSingleBraces()
    {
        List<ValidationIssue> issues = [];

        string result = TemplateInterpolator.Interpolate(
            @"\{{name}} {single} {{name}}",
            new Dictionary<string, string>(StringComparer.Ordinal) { ["name"] = "value" },
            "text",
            issues);

        result.ShouldBe("{{name}} {single} value");
        issues.ShouldBeEmpty();
    }

    [Fact]
    public void Interpolate_DoesNotRescanVariableValues()
    {
        List<ValidationIssue> issues = [];

        string result = TemplateInterpolator.Interpolate(
            "{{outer}}",
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["outer"] = "{{inner}}",
                ["inner"] = "x",
            },
            "text",
            issues);

        result.ShouldBe("{{inner}}");
        issues.ShouldBeEmpty();
    }

    [Fact]
    public void Interpolate_ReportsUndefinedAndMalformedPlaceholders()
    {
        List<ValidationIssue> issues = [];

        string undefined = TemplateInterpolator.Interpolate(
            "{{missing}}",
            new Dictionary<string, string>(StringComparer.Ordinal),
            "items[0].title",
            issues);
        undefined.ShouldBe(string.Empty);
        ValidationIssue issue = issues.ShouldHaveSingleItem();
        issue.Code.ShouldBe(ValidationCodes.UndefinedVariable);
        issue.Location.ShouldBe("items[0].title");

        issues.Clear();
        TemplateInterpolator.Interpolate("{{bad name}}{{unclosed", new Dictionary<string, string>(StringComparer.Ordinal), "text", issues);
        issues.Count.ShouldBe(2);
        issues.ShouldAllBe(candidate => candidate.Code == ValidationCodes.InvalidVariable);
    }

    [Theory]
    [InlineData("version: 1\nvars:\n  \"bad name\": x\nitems: []")]
    [InlineData("version: 1\nvars:\n  tags:\n    - a\nitems: []")]
    [InlineData("version: 1\nvars:\n  empty:\nitems: []")]
    public void ManifestLoader_InvalidVars_ReportInvalidVariable(string yaml)
    {
        Result<ManifestDocument> result = new ManifestLoader().Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidVariable);
    }

    [Fact]
    public void Validate_InvalidOverrideKey_ReportsInvalidVariable()
    {
        ManifestDocument manifest = CreateManifest(new WorkItem { Id = WorkItemId.FromTfsId(1) });

        ValidationReport report = ManifestValidator.Validate(
            manifest,
            new PresetResolver(new PresetCatalog([])),
            new Dictionary<string, string>(StringComparer.Ordinal) { ["bad name"] = "x" });

        report.HasErrors.ShouldBeTrue();
        ValidationIssue issue = report.Issues.ShouldHaveSingleItem();
        issue.Code.ShouldBe(ValidationCodes.InvalidVariable);
        issue.Location.ShouldBe("--var.bad name");
    }

    [Fact]
    public void Validate_InterpolatesManifestFieldsPresetsAndDescriptionFile()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        directory.WriteFile("docs/notes/body.md", "# {{title}}\n![diagram]({{image}})");
        directory.WriteFile("docs/notes/image.png", "png");
        directory.WriteFile("docs/notes/item.txt", "item");
        directory.WriteFile("docs/notes/base.txt", "base");

        Dictionary<string, string> variables = new(StringComparer.Ordinal)
        {
            ["project"] = "Demo",
            ["url"] = "https://tfs.local/tfs/DefaultCollection/",
            ["type"] = "Feature",
            ["title"] = "Auth Flow",
            ["tag"] = "sprint",
            ["folder"] = "notes",
            ["file"] = "item.txt",
            ["name"] = "spec",
            ["image"] = "image.png",
        };

        PresetCatalog catalog = new(
        [
            new Preset
            {
                Name = "base",
                Type = "{{type}}",
                Title = "{{title}}",
                Fields = Fields(
                    ("Custom.Preset", FieldValue.FromScalar("{{title}}")),
                    ("System.Tags", FieldValue.FromList(["preset-{{tag}}"]))),
                Attachments =
                [
                    new WorkItemAttachment
                    {
                        Path = "docs/{{folder}}/base.txt",
                        Name = "base.txt",
                        Comment = "{{title}}",
                    },
                ],
            },
        ]);

        ManifestDocument manifest = new()
        {
            Version = "1",
            SourcePath = Path.Combine(directory.Path, "manifest.yaml"),
            Vars = variables,
            Tfs = new TfsSettings
            {
                Project = "{{project}}",
                Url = "{{url}}",
                Auth = "pat",
                ApiVersion = "6.0",
            },
            PresetPaths = ["presets/{{folder}}"],
            Defaults = new WorkItemTemplate
            {
                HtmlProfile = "plain",
                Fields = Fields(("System.AreaPath", FieldValue.FromScalar("Area/{{project}}"))),
            },
            InlinePresets = [new Preset { Name = "inline", Title = "{{title}}" }],
            Items =
            [
                new WorkItem
                {
                    Id = WorkItemId.FromLocalId("root"),
                    Presets = ["base"],
                    DescriptionFile = "docs/{{folder}}/body.md",
                    Fields = Fields(
                        ("Custom.Item", FieldValue.FromScalar("{{title}}")),
                        ("System.Tags", FieldValue.FromList(["{{tag}}"]))),
                    Links = new Dictionary<string, LinkValue>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["related"] = LinkValue.FromScalar(new LinkTarget { Id = 7, Comment = "see {{title}}" }),
                    },
                    Attachments =
                    [
                        new WorkItemAttachment
                        {
                            Path = "docs/{{folder}}/{{file}}",
                            Name = "{{name}}.txt",
                            Comment = "{{title}} doc",
                        },
                    ],
                },
            ],
        };

        ValidationReport report = ManifestValidator.Validate(manifest, new PresetResolver(catalog));

        report.HasErrors.ShouldBeFalse();
        report.Issues.ShouldBeEmpty();
        ResolvedWorkItem item = report.Items.ShouldHaveSingleItem();
        item.Project.ShouldBe("Demo");
        WorkItemSpec spec = item.Spec;
        spec.WorkItemType.ShouldBe("Feature");
        spec.Title.ShouldBe("Auth Flow");
        spec.HtmlProfile.ShouldBe("plain");
        spec.DescriptionFile.ShouldNotBeNull().ShouldEndWith(Path.Combine("docs", "notes", "body.md"));
        spec.DescriptionFileContent.ShouldNotBeNull();
        spec.DescriptionFileContent.ShouldContain("# Auth Flow");
        spec.DescriptionFileContent.ShouldContain("![diagram](image.png)");
        spec.EffectiveDescription.ShouldBe(spec.DescriptionFileContent);
        spec.Fields["Custom.Preset"].ShouldBe("Auth Flow");
        spec.Fields["Custom.Item"].ShouldBe("Auth Flow");
        spec.Fields["System.AreaPath"].ShouldBe("Area/Demo");
        spec.Tags.ShouldContain(tag => string.Equals(tag, "preset-sprint", StringComparison.Ordinal));
        spec.Tags.ShouldContain(tag => string.Equals(tag, "sprint", StringComparison.Ordinal));
        spec.Attachments.Count.ShouldBe(2);
        spec.Attachments.ShouldContain(attachment => attachment.Name == "spec.txt" && attachment.Comment == "Auth Flow doc");
        spec.Attachments.ShouldContain(attachment => string.Equals(
            attachment.Path,
            "docs/notes/base.txt",
            StringComparison.Ordinal));
        item.Links.ShouldHaveSingleItem().Comment.ShouldBe("see Auth Flow");
    }

    [Fact]
    public void Validate_InterpolatedDescriptionFile_ReportsMissingImages()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        directory.WriteFile("docs/body.md", "![diagram]({{image}})");
        ManifestDocument manifest = CreateManifest(
            Path.Combine(directory.Path, "manifest.yaml"),
            new WorkItem
            {
                Id = WorkItemId.FromTfsId(1),
                DescriptionFile = "docs/body.md",
            }) with
        {
            Vars = new Dictionary<string, string>(StringComparer.Ordinal) { ["image"] = "missing.png" },
        };

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        ValidationIssue issue = report.Issues.ShouldHaveSingleItem();
        issue.Code.ShouldBe(ValidationCodes.AttachmentFileNotFound);
        issue.Location.ShouldBe("items[0].descriptionFile");
        issue.Message.ShouldContain("missing.png");
    }

    [Fact]
    public void SyncPlanner_RendersInterpolatedDescriptionFileContent()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        directory.WriteFile("docs/body.md", "# {{title}}");
        ManifestDocument manifest = CreateManifest(
            Path.Combine(directory.Path, "manifest.yaml"),
            new WorkItem
            {
                Id = WorkItemId.FromTfsId(1),
                DescriptionFile = "docs/body.md",
            }) with
        {
            Vars = new Dictionary<string, string>(StringComparer.Ordinal) { ["title"] = "Auth Flow" },
        };

        ValidationReport report = Validate(manifest);
        report.HasErrors.ShouldBeFalse();

        Result<SyncPlan> plan = SyncPlanner.Create(
            report.Items,
            null,
            new MarkdownCanonicalizer(new HtmlTransformer()));

        plan.IsSuccess.ShouldBeTrue();
        plan.Value.Items.ShouldHaveSingleItem().DescriptionHtml.ShouldNotBeNull().ShouldContain("Auth Flow");
    }

    private static Dictionary<string, FieldValue> Fields(params (string Key, FieldValue Value)[] fields)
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

    private static ManifestDocument CreateManifest(params WorkItem[] items) => CreateManifest(null, items);

    private static ManifestDocument CreateManifest(string? sourcePath, params WorkItem[] items) => new()
    {
        Version = "1",
        Tfs = new TfsSettings { Project = "TestProject" },
        SourcePath = sourcePath,
        Items = items,
    };
}
