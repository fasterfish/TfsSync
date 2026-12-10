using TfsSync.Core.Application;
using TfsSync.Core.Application.Html;
using TfsSync.Core.Domain;
using TfsSync.Core.Infrastructure.Markdown;
using TfsSync.Core.Infrastructure.Yaml;

namespace TfsSync.Core.Tests.Infrastructure.Yaml;

public sealed class WorkItemManifestExporterTests
{
    [Fact]
    public void Export_EmitsV08IdentityDescriptionParentAndEditableFields()
    {
        string yaml = WorkItemManifestExporter.Export(CreateWorkItem());

        ManifestYaml document = YamlDocumentSupport.CreateDeserializer().Deserialize<ManifestYaml>(yaml);
        document.Version.ShouldBe("1");
        WorkItemYaml item = document.Items.ShouldNotBeNull().ShouldHaveSingleItem();
        item.Id.ShouldNotBeNull();
        item.Id.TfsId.ShouldBe(42);
        item.Type.ShouldBe("User Story");
        item.Title.ShouldBe("Hello");
        item.Description.ShouldNotBeNull().ShouldStartWith("<div>Hello</div>");
        WorkItemLinksYaml links = item.Links.ShouldNotBeNull();
        LinkValueYaml parent = links["parent"];
        parent.Target.ShouldNotBeNull();
        parent.Target.Id.ShouldBe(7);
        Dictionary<string, object?> fields = item.Fields.ShouldNotBeNull();
        fields["Custom.Notes"].ShouldBe("note");
        fields.ShouldNotContainKey(WorkItemFields.Title);
        fields.ShouldNotContainKey(WorkItemFields.Description);
        fields.ShouldNotContainKey("System.WorkItemType");
    }

    [Fact]
    public void Export_WithTags_WritesASequenceInTheFieldsBlock()
    {
        TfsWorkItem workItem = CreateWorkItem();
        string yaml = WorkItemManifestExporter.Export(workItem, workItem.Fields)
            .ReplaceLineEndings("\n");

        yaml.ShouldContain("      System.Tags:\n        - alpha\n        - beta");
    }

    [Fact]
    public void Export_WithBuiltInRelations_MapsAliasesAndKeepsComments()
    {
        TfsWorkItem workItem = CreateWorkItem(
        [
            CreateRelation(WorkItemFields.ParentRelation, 7),
            CreateRelation("System.LinkTypes.Related", 8, "blocks 8"),
            CreateRelation("System.LinkTypes.Dependency-Reverse", 9),
            CreateRelation("System.LinkTypes.Dependency-Forward", 10),
            CreateRelation("System.LinkTypes.Duplicate-Forward", 11),
            CreateRelation("System.LinkTypes.Duplicate-Reverse", 12),
            CreateRelation("Microsoft.VSTS.Common.TestedBy-Forward", 13),
            CreateRelation("Microsoft.VSTS.Common.TestedBy-Reverse", 14),
            CreateRelation("Custom.LinkTypes.Special", 15),
            CreateRelation("System.LinkTypes.Hierarchy-Forward", 16),
        ]);

        string yaml = WorkItemManifestExporter.Export(workItem).ReplaceLineEndings("\n");

        yaml.ShouldContain("      parent: 7");
        yaml.ShouldContain("      related:\n        - target: 8\n          comment: blocks 8");
        yaml.ShouldContain("      predecessor:\n        - target: 9");
        yaml.ShouldContain("      successor:\n        - target: 10");
        yaml.ShouldContain("      duplicate:\n        - target: 11");
        yaml.ShouldContain("      duplicateOf:\n        - target: 12");
        yaml.ShouldContain("      testedBy:\n        - target: 13");
        yaml.ShouldContain("      tests:\n        - target: 14");
        yaml.ShouldContain("      Custom.LinkTypes.Special:\n        - target: 15");
        yaml.ShouldNotContain("Hierarchy-Forward");
        yaml.ShouldNotContain("target: 16");
    }

    [Fact]
    public void Export_WithoutEditableFields_OmitsTheFieldsBlock()
    {
        string yaml = WorkItemManifestExporter.Export(
            CreateWorkItem(),
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                [WorkItemFields.Title] = "Hello",
                [WorkItemFields.Description] = "<div>Hello</div>",
                ["System.WorkItemType"] = "User Story",
            }).ReplaceLineEndings("\n");

        yaml.ShouldNotContain("    fields:");
    }

    [Fact]
    public void Export_QuotesValuesThatWouldChangeTypeWhenParsed()
    {
        TfsWorkItem workItem = CreateWorkItem();
        IReadOnlyDictionary<string, string> fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Custom.Number"] = "42",
            ["Custom.Yes"] = "yes",
        };

        string yaml = WorkItemManifestExporter.Export(workItem, fields).ReplaceLineEndings("\n");

        yaml.ShouldContain("      Custom.Number: '42'");
        yaml.ShouldContain("      Custom.Yes: 'yes'");
    }

    [Fact]
    public void Export_WithAwkwardContent_RoundTripsThroughLoaderAndValidator()
    {
        const string description = "    <div>\n      <p>Indented &amp; HTML</p>\n    </div>";
        TfsWorkItem workItem = new()
        {
            Id = 42,
            Rev = 5,
            Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["System.WorkItemType"] = "User Story",
                ["System.Title"] = "Hello",
                ["System.Description"] = description,
                ["System.Tags"] = "alpha; beta",
                ["Custom.TrailingColon"] = "value:",
                ["Custom.Control"] = "line\u0001break",
                ["Custom.Notes"] = "note",
            },
            Relations =
            [
                CreateRelation(WorkItemFields.ParentRelation, 7),
                CreateRelation("System.LinkTypes.Related", 8, "blocks 8"),
                CreateRelation("ArtifactLink", 999),
            ],
        };

        string yaml = WorkItemManifestExporter.Export(workItem);
        yaml.ReplaceLineEndings("\n").ShouldContain("    description: |2");
        yaml.ShouldNotContain("ArtifactLink");

        Result<ManifestDocument> loaded = new ManifestLoader().Parse(yaml);
        loaded.IsSuccess.ShouldBeTrue();
        ValidationReport report = ManifestValidator.Validate(
            loaded.Value,
            new PresetResolver(new PresetCatalog([])));

        report.HasErrors.ShouldBeFalse();
        ResolvedWorkItem item = report.Items.ShouldHaveSingleItem();
        item.Spec.Description.ShouldBe(description + "\n");
        item.Spec.Tags.ShouldBe(["alpha", "beta"]);
        item.Spec.Fields["Custom.TrailingColon"].ShouldBe("value:");
        item.Spec.Fields["Custom.Control"].ShouldBe("line\u0001break");
        item.Parent.ShouldNotBeNull().Id.ShouldBe(7);
        WorkItemLink related = item.Links.ShouldHaveSingleItem();
        related.RelationType.ShouldBe("System.LinkTypes.Related");
        related.TargetId.ShouldBe(8);
        related.Comment.ShouldBe("blocks 8");
    }

    [Fact]
    public void Export_WithTeamProject_EmitsTfsProject()
    {
        TfsWorkItem workItem = CreateWorkItem() with
        {
            Fields = WithField(CreateWorkItem().Fields, "System.TeamProject", "Demo"),
        };

        string yaml = WorkItemManifestExporter.Export(workItem).ReplaceLineEndings("\n");

        yaml.ShouldStartWith("version: \"1\"\ntfs:\n  project: Demo\nitems:");
    }

    [Fact]
    public void Export_WithoutTeamProject_OmitsTfsBlock()
    {
        string yaml = WorkItemManifestExporter.Export(CreateWorkItem()).ReplaceLineEndings("\n");

        yaml.ShouldNotContain("tfs:");
    }

    [Fact]
    public void Export_WithDescription_EmitsPlainHtmlProfile()
    {
        string yaml = WorkItemManifestExporter.Export(CreateWorkItem()).ReplaceLineEndings("\n");

        yaml.ShouldContain("    htmlProfile: plain\n    description: |");
    }

    [Fact]
    public void Export_WithoutDescription_OmitsHtmlProfile()
    {
        TfsWorkItem workItem = CreateWorkItem();
        IReadOnlyDictionary<string, string> fields = workItem.Fields
            .Where(static pair => pair.Key != WorkItemFields.Description)
            .ToDictionary(static pair => pair.Key, static pair => pair.Value, StringComparer.OrdinalIgnoreCase);
        TfsWorkItem withoutDescription = workItem with { Fields = fields };

        string yaml = WorkItemManifestExporter.Export(withoutDescription);

        yaml.ShouldNotContain("htmlProfile");
    }

    [Fact]
    public void Export_WithTeamProjectAndRawHtmlDescription_RoundTripsWithoutDoubleWrapping()
    {
        const string description = "<div class=tfs-description-content>\n<p>DoD</p>\n</div>";
        TfsWorkItem workItem = CreateWorkItem() with
        {
            Fields = WithField(
                WithField(CreateWorkItem().Fields, "System.Description", description),
                "System.TeamProject",
                "Demo"),
        };

        string yaml = WorkItemManifestExporter.Export(workItem);
        yaml.ReplaceLineEndings("\n").ShouldContain("    htmlProfile: plain\n    description: |");

        Result<ManifestDocument> loaded = new ManifestLoader().Parse(yaml);
        loaded.IsSuccess.ShouldBeTrue();
        ValidationReport report = ManifestValidator.Validate(
            loaded.Value,
            new PresetResolver(new PresetCatalog([])));

        report.HasErrors.ShouldBeFalse();
        report.Issues.ShouldNotContain(issue => issue.Code == ValidationCodes.MissingProject);
        ResolvedWorkItem item = report.Items.ShouldHaveSingleItem();
        item.Project.ShouldBe("Demo");
        item.Spec.HtmlProfile.ShouldBe("plain");

        MarkdownCanonicalizer canonicalizer = new(new HtmlTransformer());
        string rendered = canonicalizer.Canonicalize(
            item.Spec.Description,
            HtmlStyleProfileParser.ParseOrDefault(item.Spec.HtmlProfile));

        rendered.ShouldNotContain("<div class=\"tfs-description-content\">");
        rendered.Split("tfs-description-content", StringSplitOptions.None).Length.ShouldBe(2);
    }

    [Fact]
    public void Export_WithMarkdownConverter_EmitsMarkdownDescriptionAndOmitsPlainProfile()
    {
        const string description = "<div><p>Hello <strong>world</strong></p><ul><li>a</li><li>b</li></ul></div>";
        TfsWorkItem workItem = CreateWorkItem() with
        {
            Fields = WithField(CreateWorkItem().Fields, WorkItemFields.Description, description),
        };

        string yaml = WorkItemManifestExporter.Export(workItem, null, new HtmlToMarkdownConverter())
            .ReplaceLineEndings("\n");

        yaml.ShouldContain("    description: |\n      Hello **world**\n\n      - a\n      - b");
        yaml.ShouldNotContain("htmlProfile");
    }

    [Fact]
    public void Export_WithMarkdownConverterAndEmptyMarkup_OmitsDescriptionAndProfile()
    {
        TfsWorkItem workItem = CreateWorkItem() with
        {
            Fields = WithField(CreateWorkItem().Fields, WorkItemFields.Description, "<div>   </div>"),
        };

        string yaml = WorkItemManifestExporter.Export(workItem, null, new HtmlToMarkdownConverter());

        yaml.ShouldNotContain("htmlProfile");
        yaml.ShouldNotContain("    description:");
    }

    [Fact]
    public void Export_WithNullMarkdownConverter_KeepsRawHtmlAndPlainProfile()
    {
        string yaml = WorkItemManifestExporter.Export(CreateWorkItem(), null, null)
            .ReplaceLineEndings("\n");

        yaml.ShouldContain("    htmlProfile: plain\n    description: |\n      <div>Hello</div>");
    }

    [Fact]
    public void Export_WithMarkdownConverter_RoundTripsToCanonicalTfsHtml()
    {
        const string description = """
            <div class=tfs-description-content>
            <p><strong>DoD</strong></p>
            <ul>
            <li>Reviewed</li>
            <li>Tested with <a href="https://example.com">link</a></li>
            </ul>
            </div>
            """;
        TfsWorkItem workItem = CreateWorkItem() with
        {
            Fields = WithField(
                WithField(CreateWorkItem().Fields, WorkItemFields.Description, description),
                "System.TeamProject",
                "Demo"),
        };

        string yaml = WorkItemManifestExporter.Export(workItem, null, new HtmlToMarkdownConverter());
        yaml.ReplaceLineEndings("\n").ShouldNotContain("htmlProfile");

        Result<ManifestDocument> loaded = new ManifestLoader().Parse(yaml);
        loaded.IsSuccess.ShouldBeTrue();
        ValidationReport report = ManifestValidator.Validate(
            loaded.Value,
            new PresetResolver(new PresetCatalog([])));

        report.HasErrors.ShouldBeFalse();
        report.Issues.ShouldBeEmpty();
        ResolvedWorkItem item = report.Items.ShouldHaveSingleItem();
        item.Project.ShouldBe("Demo");

        MarkdownCanonicalizer canonicalizer = new(new HtmlTransformer());
        string rendered = canonicalizer.Canonicalize(
            item.Spec.Description,
            HtmlStyleProfileParser.ParseOrDefault(item.Spec.HtmlProfile));

        rendered.ShouldStartWith("<div class=\"tfs-description-content\">");
        rendered.Split("tfs-description-content", StringSplitOptions.None).Length.ShouldBe(2);
        rendered.ShouldContain("<strong>DoD</strong>");
        rendered.ShouldContain("<li>Reviewed</li>");
        rendered.ShouldContain("<a href=\"https://example.com\">link</a>");
    }

    private static Dictionary<string, string> WithField(
        IReadOnlyDictionary<string, string> fields,
        string name,
        string value)
    {
        Dictionary<string, string> copy = new(fields, StringComparer.OrdinalIgnoreCase)
        {
            [name] = value,
        };
        return copy;
    }

    private static TfsWorkItem CreateWorkItem(IReadOnlyList<TfsWorkItemRelation>? relations = null) =>
        new()
        {
            Id = 42,
            Rev = 5,
            Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["System.WorkItemType"] = "User Story",
                ["System.Title"] = "Hello",
                ["System.Description"] = "<div>Hello</div>",
                ["System.Tags"] = "alpha; beta; alpha",
                ["System.State"] = "Active",
                ["Custom.Notes"] = "note",
                ["Microsoft.VSTS.Common.Priority"] = "2",
            },
            Relations = relations ?? [CreateRelation(WorkItemFields.ParentRelation, 7)],
        };

    private static TfsWorkItemRelation CreateRelation(string rel, int targetId, string? comment = null) =>
        new()
        {
            Rel = rel,
            TargetId = targetId,
            Attributes = CreateAttributes(comment),
        };

    private static Dictionary<string, string> CreateAttributes(string? comment) =>
        comment is null
            ? new Dictionary<string, string>(StringComparer.Ordinal)
            : new Dictionary<string, string>(StringComparer.Ordinal) { ["comment"] = comment };
}
