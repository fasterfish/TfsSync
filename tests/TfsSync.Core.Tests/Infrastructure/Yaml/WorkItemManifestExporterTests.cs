using TfsSync.Core.Application;
using TfsSync.Core.Application.Html;
using TfsSync.Core.Application.Sync;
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

    [Fact]
    public void ExportMany_OrdersParentBeforeChildWhenInputIsChildFirst()
    {
        TfsWorkItem parent = CreateExportItem(1, "Parent", "parent-note", null);
        TfsWorkItem child = CreateExportItem(2, "Child", "child-note", null, parentId: 1);

        string yaml = WorkItemManifestExporter.ExportMany([child, parent]);

        ManifestYaml document = YamlDocumentSupport.CreateDeserializer().Deserialize<ManifestYaml>(yaml);
        List<WorkItemYaml> items = document.Items.ShouldNotBeNull();
        items.Count.ShouldBe(2);
        items[0].Id.ShouldNotBeNull().TfsId.ShouldBe(1);
        items[1].Id.ShouldNotBeNull().TfsId.ShouldBe(2);
        items[1].Links.ShouldNotBeNull()["parent"].Target.ShouldNotBeNull().Id.ShouldBe(1);
    }

    [Fact]
    public void ExportMany_ExtractsSharedScalarsAndTagsIntoDefaults()
    {
        TfsWorkItem parent = CreateExportItem(1, "Parent", "parent-note", null, tags: "alpha; beta");
        TfsWorkItem child = CreateExportItem(2, "Child", "child-note", null, parentId: 1, tags: "beta ;  ALPHA");

        string yaml = WorkItemManifestExporter.ExportMany([parent, child]).ReplaceLineEndings("\n");

        yaml.ShouldContain(
            "defaults:\n  fields:\n    Microsoft.VSTS.Common.Priority: '2'\n"
            + "    System.State: Active\n    System.Tags:\n      - alpha\n      - beta\nitems:");

        ManifestYaml document = YamlDocumentSupport.CreateDeserializer().Deserialize<ManifestYaml>(yaml);
        Dictionary<string, object?> defaults = document.Defaults.ShouldNotBeNull().Fields.ShouldNotBeNull();
        defaults.ShouldContainKey(WorkItemFields.Tags);
        defaults.ShouldContainKey("System.State");
        defaults.ShouldNotContainKey("Custom.Notes");

        List<WorkItemYaml> items = document.Items.ShouldNotBeNull();
        items.Count.ShouldBe(2);
        Dictionary<string, object?> parentFields = items[0].Fields.ShouldNotBeNull();
        parentFields.ShouldNotContainKey(WorkItemFields.Tags);
        parentFields.ShouldNotContainKey("System.State");
        parentFields["Custom.Notes"].ShouldBe("parent-note");
        Dictionary<string, object?> childFields = items[1].Fields.ShouldNotBeNull();
        childFields.ShouldNotContainKey(WorkItemFields.Tags);
        childFields["Custom.Notes"].ShouldBe("child-note");
    }

    [Fact]
    public void ExportMany_WithExtractDefaultsFalse_KeepsEveryFieldOnEachItem()
    {
        TfsWorkItem parent = CreateExportItem(1, "Parent", "parent-note", null);
        TfsWorkItem child = CreateExportItem(2, "Child", "child-note", null, parentId: 1);

        string yaml = WorkItemManifestExporter.ExportMany([parent, child], extractDefaults: false)
            .ReplaceLineEndings("\n");

        yaml.ShouldNotContain("defaults:");
        yaml.Split("System.State:").Length.ShouldBe(3);
        yaml.Split("System.Tags:").Length.ShouldBe(3);
    }

    [Fact]
    public void ExportMany_WithSharedProject_EmitsTfsProject()
    {
        TfsWorkItem parent = CreateExportItem(1, "Parent", "parent-note", "Demo");
        TfsWorkItem child = CreateExportItem(2, "Child", "child-note", "demo", parentId: 1);

        string yaml = WorkItemManifestExporter.ExportMany([parent, child]).ReplaceLineEndings("\n");

        yaml.ShouldStartWith("version: \"1\"\ntfs:\n  project: Demo\n");
    }

    [Fact]
    public void ExportMany_WithMixedProjects_OmitsTfsBlock()
    {
        TfsWorkItem parent = CreateExportItem(1, "Parent", "parent-note", "Demo");
        TfsWorkItem child = CreateExportItem(2, "Child", "child-note", "Other", parentId: 1);

        string yaml = WorkItemManifestExporter.ExportMany([parent, child]);

        yaml.ShouldNotContain("tfs:");
    }

    [Fact]
    public void ExportMany_WithoutProjects_OmitsTfsBlock()
    {
        TfsWorkItem parent = CreateExportItem(1, "Parent", "parent-note", null);
        TfsWorkItem child = CreateExportItem(2, "Child", "child-note", null, parentId: 1);

        string yaml = WorkItemManifestExporter.ExportMany([parent, child]);

        yaml.ShouldNotContain("tfs:");
    }

    [Fact]
    public void ExportMany_WithNoItems_EmitsEmptyItemsSequence()
    {
        string yaml = WorkItemManifestExporter.ExportMany([]);

        yaml.ShouldBe("version: \"1\"\nitems: []\n");
    }

    [Fact]
    public void ExportMany_WithSingleItem_MatchesSingleItemExport()
    {
        TfsWorkItem workItem = CreateExportItem(1, "Parent", "parent-note", "Demo");

        string many = WorkItemManifestExporter.ExportMany([workItem]);
        string single = WorkItemManifestExporter.Export(workItem);

        many.ShouldBe(single);
        many.ShouldNotContain("defaults:");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExportMany_RoundTripsThroughLoaderValidatorAndPlanner(bool useMarkdown)
    {
        const string parentDescription = "<div><p>Parent <strong>body</strong></p></div>";
        const string childDescription = "<div><p>Child <em>body</em></p><ul><li>a</li><li>b</li></ul></div>";
        TfsWorkItem parent = CreateExportItem(1, "Parent", "parent-note", "Demo", parentDescription, tags: "alpha; beta");
        TfsWorkItem child = CreateExportItem(
            2,
            "Child",
            "child-note",
            "Demo",
            childDescription,
            parentId: 1,
            tags: "beta; alpha");
        IHtmlToMarkdownConverter? converter = useMarkdown ? new HtmlToMarkdownConverter() : null;

        string yaml = WorkItemManifestExporter.ExportMany([child, parent], null, converter);
        yaml.ReplaceLineEndings("\n").ShouldContain("defaults:\n  fields:");

        Result<ManifestDocument> loaded = new ManifestLoader().Parse(yaml);
        loaded.IsSuccess.ShouldBeTrue();
        ValidationReport report = ManifestValidator.Validate(
            loaded.Value,
            new PresetResolver(new PresetCatalog([])));

        report.HasErrors.ShouldBeFalse();
        report.Issues.ShouldBeEmpty();
        report.Items.Count.ShouldBe(2);
        ResolvedWorkItem first = report.Items[0];
        first.Id.TfsId.ShouldBe(1);
        first.Spec.Tags.ShouldBe(["alpha", "beta"]);
        first.Spec.Fields["System.State"].ShouldBe("Active");
        first.Spec.Fields["Custom.Notes"].ShouldBe("parent-note");
        ResolvedWorkItem second = report.Items[1];
        second.Id.TfsId.ShouldBe(2);
        second.Parent.ShouldNotBeNull().Id.ShouldBe(1);
        second.Spec.Tags.ShouldBe(["alpha", "beta"]);
        second.Spec.Fields["System.State"].ShouldBe("Active");
        second.Spec.Fields["Custom.Notes"].ShouldBe("child-note");

        Result<SyncPlan> plan = SyncPlanner.Create(
            report.Items,
            null,
            new MarkdownCanonicalizer(new HtmlTransformer()));

        plan.IsSuccess.ShouldBeTrue();
        plan.Value.Items.Count.ShouldBe(2);
        plan.Value.Items[0].TfsId.ShouldBe(1);
        plan.Value.Items[1].TfsId.ShouldBe(2);
        plan.Value.Items[1].ParentId.ShouldBe(1);
        plan.Value.Items[1].Tags.ShouldBe(["alpha", "beta"]);
    }

    [Fact]
    public void Export_AsTemplate_EmitsWriteBackFalseAndDeterministicLocalId()
    {
        TfsWorkItem workItem = CreateWorkItem();

        string yaml = WorkItemManifestExporter.Export(workItem, asTemplate: true);

        yaml.ReplaceLineEndings("\n").ShouldStartWith("version: \"1\"\nwriteBack: false\nitems:");
        yaml.ShouldContain("  - id: user-story-hello");
        yaml.ReplaceLineEndings("\n").ShouldContain("      parent: 7");
        WorkItemManifestExporter.Export(workItem, asTemplate: true).ShouldBe(yaml);
    }

    [Fact]
    public void ExportMany_AsTemplate_RewritesInternalTargetsAndRoundTrips()
    {
        TfsWorkItem parent = CreateExportItem(1, "Auth Flow", "parent-note", "Demo");
        TfsWorkItem child = CreateExportItem(2, "Auth Flow", "child-note", "Demo", parentId: 1);
        child = child with
        {
            Relations =
            [
                .. child.Relations,
                CreateRelation("System.LinkTypes.Related", 1),
                CreateRelation("System.LinkTypes.Related", 99),
            ],
        };

        string yaml = WorkItemManifestExporter.ExportMany([child, parent], asTemplate: true);
        string normalized = yaml.ReplaceLineEndings("\n");

        normalized.ShouldStartWith("version: \"1\"\nwriteBack: false\n");
        normalized.ShouldContain("  - id: feature-auth-flow\n");
        normalized.ShouldContain("  - id: feature-auth-flow-2\n");
        normalized.ShouldContain("      parent: feature-auth-flow");
        normalized.ShouldContain("        - target: feature-auth-flow");
        normalized.ShouldContain("        - target: 99");
        WorkItemManifestExporter.ExportMany([child, parent], asTemplate: true).ShouldBe(yaml);

        Result<ManifestDocument> loaded = new ManifestLoader().Parse(yaml);
        loaded.IsSuccess.ShouldBeTrue();
        ValidationReport report = ManifestValidator.Validate(
            loaded.Value,
            new PresetResolver(new PresetCatalog([])));

        report.HasErrors.ShouldBeFalse();
        report.Items.Count.ShouldBe(2);
        ResolvedWorkItem root = report.Items[0];
        root.Id.LocalId.ShouldBe("feature-auth-flow");
        ResolvedWorkItem second = report.Items[1];
        second.Id.LocalId.ShouldBe("feature-auth-flow-2");
        second.Parent.ShouldNotBeNull().LocalId.ShouldBe("feature-auth-flow");
        second.Links.ShouldContain(link => link.TargetLocalId == "feature-auth-flow");
        second.Links.ShouldContain(link => link.TargetId == 99);

        Result<SyncPlan> plan = SyncPlanner.Create(
            report.Items,
            null,
            new MarkdownCanonicalizer(new HtmlTransformer()));

        plan.IsSuccess.ShouldBeTrue();
        plan.Value.Items.Count.ShouldBe(2);
    }

    private static TfsWorkItem CreateExportItem(
        int id,
        string title,
        string notes,
        string? project,
        string description = "<div>Description</div>",
        int? parentId = null,
        string tags = "alpha; beta")
    {
        Dictionary<string, string> fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["System.WorkItemType"] = "Feature",
            ["System.Title"] = title,
            ["System.Description"] = description,
            ["System.Tags"] = tags,
            ["System.State"] = "Active",
            ["Microsoft.VSTS.Common.Priority"] = "2",
            ["Custom.Notes"] = notes,
        };
        if (project is not null)
        {
            fields["System.TeamProject"] = project;
        }

        return new TfsWorkItem
        {
            Id = id,
            Fields = fields,
            Relations = parentId is { } parent
                ? [CreateRelation(WorkItemFields.ParentRelation, parent)]
                : [],
        };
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
