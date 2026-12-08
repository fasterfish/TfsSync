using TfsSync.Core.Domain;
using TfsSync.Core.Infrastructure.Yaml;

namespace TfsSync.Core.Tests.Infrastructure.Yaml;

public sealed class WorkItemLinksYamlTests
{
    private static readonly ManifestLoader Loader = new();

    [Fact]
    public void Parse_LinksMap_UnquotedIntegerBecomesExternalIdAndQuotedIntegerBecomesLocalId()
    {
        const string yaml = """
            version: "1"
            tfs:
              project: P
            items:
              - id: root
                links:
                  related: 1234
                  predecessor: [100, "200"]
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        WorkItem root = result.Value.Items.ShouldHaveSingleItem();
        LinkValue related = root.Links["related"];
        related.Kind.ShouldBe(LinkValueKind.Scalar);
        related.IsNull.ShouldBeFalse();
        related.Target.ShouldNotBeNull();
        related.Target.Id.ShouldBe(1234);
        related.Target.LocalId.ShouldBeNull();

        LinkValue predecessors = root.Links["predecessor"];
        predecessors.Kind.ShouldBe(LinkValueKind.Sequence);
        IReadOnlyList<LinkTarget> targets = predecessors.Targets;
        targets.Count.ShouldBe(2);
        targets[0].Id.ShouldBe(100);
        targets[0].LocalId.ShouldBeNull();
        targets[1].Id.ShouldBeNull();
        targets[1].LocalId.ShouldBe("200");
    }

    [Fact]
    public void Parse_LinksScalarShorthand_StoresSingleTarget()
    {
        const string yaml = """
            version: "1"
            items:
              - id: root
                links:
                  testedBy: child-task
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        LinkValue testedBy = result.Value.Items.ShouldHaveSingleItem().Links["testedBy"];
        testedBy.Kind.ShouldBe(LinkValueKind.Scalar);
        testedBy.IsNull.ShouldBeFalse();
        testedBy.Target.ShouldNotBeNull();
        testedBy.Target.LocalId.ShouldBe("child-task");
        testedBy.Target.Id.ShouldBeNull();
        testedBy.Target.Comment.ShouldBeNull();
    }

    [Fact]
    public void Parse_LinksMappingWithTargetAndComment_StoresScalarTargetAndComment()
    {
        const string yaml = """
            version: "1"
            items:
              - id: root
                links:
                  related: { target: story-2, comment: "Same goal" }
                  predecessor: { target: 100 }
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        IReadOnlyDictionary<string, LinkValue> links = result.Value.Items.ShouldHaveSingleItem().Links;

        LinkValue related = links["related"];
        related.Kind.ShouldBe(LinkValueKind.Scalar);
        related.Target.ShouldNotBeNull();
        related.Target.LocalId.ShouldBe("story-2");
        related.Target.Id.ShouldBeNull();
        related.Target.Comment.ShouldBe("Same goal");

        LinkValue predecessor = links["predecessor"];
        predecessor.Target.ShouldNotBeNull();
        predecessor.Target.Id.ShouldBe(100);
        predecessor.Target.Comment.ShouldBeNull();
    }

    [Fact]
    public void Parse_LinksSequence_IsSequenceDeclarations()
    {
        const string yaml = """
            version: "1"
            items:
              - id: root
                links:
                  related: [story-2, 100]
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        LinkValue related = result.Value.Items.ShouldHaveSingleItem().Links["related"];
        related.Kind.ShouldBe(LinkValueKind.Sequence);
        related.IsNull.ShouldBeFalse();
        related.Targets.Count.ShouldBe(2);
        related.Targets[0].LocalId.ShouldBe("story-2");
        related.Targets[0].Id.ShouldBeNull();
        related.Targets[1].Id.ShouldBe(100);
        related.Targets[1].LocalId.ShouldBeNull();
    }

    [Fact]
    public void Parse_LinksEmptySequence_IsAnExplicitEmptyCollection()
    {
        const string yaml = """
            version: "1"
            items:
              - id: root
                links:
                  related: []
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        LinkValue related = result.Value.Items.ShouldHaveSingleItem().Links["related"];
        related.Kind.ShouldBe(LinkValueKind.Sequence);
        related.Targets.ShouldBeEmpty();
        related.ToTargets().ShouldBeEmpty();
        related.IsNull.ShouldBeFalse();
    }

    [Fact]
    public void Parse_LinksParent_AcceptsScalarIdLocalIdAndExplicitNull()
    {
        const string yaml = """
            version: "1"
            items:
              - id: by-id
                links:
                  parent: 1234
              - id: by-local-id
                links:
                  parent: epic
              - id: cleared
                links:
                  parent: null
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        IReadOnlyList<WorkItem> items = result.Value.Items;
        items.Count.ShouldBe(3);

        LinkValue byId = items[0].Links["parent"];
        byId.Kind.ShouldBe(LinkValueKind.Scalar);
        byId.Target.ShouldNotBeNull();
        byId.Target.Id.ShouldBe(1234);
        byId.Target.LocalId.ShouldBeNull();

        LinkValue byLocalId = items[1].Links["parent"];
        byLocalId.Target.ShouldNotBeNull();
        byLocalId.Target.LocalId.ShouldBe("epic");
        byLocalId.Target.Id.ShouldBeNull();

        LinkValue cleared = items[2].Links["parent"];
        cleared.IsNull.ShouldBeTrue();
        cleared.Target.ShouldBeNull();
        cleared.ToTargets().ShouldBeEmpty();
    }

    [Fact]
    public void Parse_LinksParentSequence_ReportsParentLinkSequence()
    {
        const string yaml = """
            version: "1"
            items:
              - id: child
                links:
                  parent: [one, two]
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue =>
            issue.Code == ValidationCodes.ParentLinkSequence &&
            issue.Location!.Contains("items[0].links.parent", StringComparison.Ordinal));
    }

    [Fact]
    public void Parse_LinksParentReferenceNameSequence_ReportsParentLinkSequence()
    {
        const string yaml = """
            version: "1"
            items:
              - id: child
                links:
                  System.LinkTypes.Hierarchy-Reverse: [one]
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.ParentLinkSequence);
    }

    [Fact]
    public void Parse_LinksParentMapping_ReportsSchemaError()
    {
        const string yaml = """
            version: "1"
            items:
              - id: child
                links:
                  parent: { target: 7, comment: "Not supported" }
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue =>
            issue.Code == ValidationCodes.InvalidSchema &&
            issue.Location!.Contains("items[0].links.parent", StringComparison.Ordinal));
    }

    [Fact]
    public void Parse_LinksNegativeZeroAndSignedIntegers_PreserveNumericIdsForValidation()
    {
        const string yaml = """
            version: "1"
            items:
              - id: root
                links:
                  related: [-5, 0, +7]
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        IReadOnlyList<LinkTarget> targets = result.Value.Items.ShouldHaveSingleItem().Links["related"].Targets;
        targets.Count.ShouldBe(3);
        targets[0].Id.ShouldBe(-5);
        targets[1].Id.ShouldBe(0);
        targets[2].Id.ShouldBe(7);
        targets.ShouldAllBe(static target => target.LocalId == null);
    }

    [Fact]
    public void Parse_LinksEmptyScalar_ReportsSchemaError()
    {
        const string yaml = """
            version: "1"
            items:
              - id: root
                links:
                  related: ""
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidSchema);
    }

    [Fact]
    public void Parse_LinksNull_SucceedsWithNoLinks()
    {
        const string yaml = """
            version: "1"
            items:
              - id: root
                links: null
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Items.ShouldHaveSingleItem().Links.ShouldBeEmpty();
    }

    [Fact]
    public void Parse_LinksEmptyPlainScalar_SucceedsWithNoLinks()
    {
        const string yaml = """
            version: "1"
            items:
              - id: root
                links:
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Items.ShouldHaveSingleItem().Links.ShouldBeEmpty();
    }

    [Fact]
    public void Parse_LinksTilde_SucceedsWithNoLinks()
    {
        const string yaml = """
            version: "1"
            items:
              - id: root
                links: ~
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Items.ShouldHaveSingleItem().Links.ShouldBeEmpty();
    }

    [Fact]
    public void Parse_LinksEmptyMapping_SucceedsWithNoLinks()
    {
        const string yaml = """
            version: "1"
            items:
              - id: root
                links: {}
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Items.ShouldHaveSingleItem().Links.ShouldBeEmpty();
    }

    [Fact]
    public void Parse_LinksDuplicateKeysCaseInsensitive_ReportsParseError()
    {
        const string yaml = """
            version: "1"
            items:
              - id: root
                links:
                  related: root
                  Related: root
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidYaml);
        result.Issues.ShouldContain(
            issue => issue.Message.Contains("Duplicate key 'Related' in links.", StringComparison.Ordinal));
    }

    [Fact]
    public void Parse_LinksMappingWithoutTarget_ReportsSchemaError()
    {
        const string yaml = """
            version: "1"
            items:
              - id: root
                links:
                  related:
                    comment: "Orphaned comment"
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue =>
            issue.Code == ValidationCodes.InvalidSchema &&
            issue.Location!.Contains("items[0].links.related", StringComparison.Ordinal));
    }

    [Fact]
    public void Parse_LinksNestedSequence_IsRejected()
    {
        const string yaml = """
            version: "1"
            items:
              - id: root
                links:
                  related: [one, [two]]
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue =>
            issue.Code == ValidationCodes.InvalidYaml || issue.Code == ValidationCodes.InvalidSchema);
    }

    [Fact]
    public void Parse_InvalidMappingInsideSequence_StaysInSyncAndReportsSchemaError()
    {
        const string yaml = """
            version: "1"
            items:
              - id: root
                links:
                  related:
                    - 5
                    - unknown: nested
                    - 6
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue =>
            issue.Code == ValidationCodes.InvalidSchema &&
            issue.Location!.Contains("items[0].links.related", StringComparison.Ordinal));
        result.Issues.ShouldNotContain(issue => issue.Code == ValidationCodes.InvalidYaml);
    }

    [Fact]
    public void Parse_InvalidFlowMappingTargetInsideSequence_StaysInSyncAndReportsSchemaError()
    {
        const string yaml = """
            version: "1"
            items:
              - id: root
                links:
                  related:
                    - { target: "", comment: "bad" }
                    - 6
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue =>
            issue.Code == ValidationCodes.InvalidSchema &&
            issue.Location!.Contains("items[0].links.related", StringComparison.Ordinal));
        result.Issues.ShouldNotContain(issue => issue.Code == ValidationCodes.InvalidYaml);
    }

    [Fact]
    public void Parse_LinksBlankLinkType_ReportsSchemaError()
    {
        const string yaml = """
            version: "1"
            items:
              - id: root
                links:
                  "": [root]
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidSchema);
    }
}
