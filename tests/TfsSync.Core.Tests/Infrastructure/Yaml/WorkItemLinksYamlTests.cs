using TfsSync.Core.Domain;
using TfsSync.Core.Infrastructure.Yaml;

namespace TfsSync.Core.Tests.Infrastructure.Yaml;

public sealed class WorkItemLinksYamlTests
{
    private static readonly ManifestLoader Loader = new();

    [Fact]
    public void Parse_LinksMap_UnquotedIntegerBecomesExternalIdAndQuotedIntegerBecomesKey()
    {
        const string yaml = """
            version: "1"
            tfs:
              project: P
            items:
              - key: root
                id: 10
                links:
                  related: 1234
                  predecessor: [100, "200"]
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        WorkItemNode root = result.Value.Items.ShouldHaveSingleItem();
        WorkItemLinkTarget related = root.Links["related"].ShouldHaveSingleItem();
        related.Id.ShouldBe(1234);
        related.Key.ShouldBeNull();

        IReadOnlyList<WorkItemLinkTarget> predecessors = root.Links["predecessor"];
        predecessors.Count.ShouldBe(2);
        predecessors[0].Id.ShouldBe(100);
        predecessors[0].Key.ShouldBeNull();
        predecessors[1].Id.ShouldBeNull();
        predecessors[1].Key.ShouldBe("200");
    }

    [Fact]
    public void Parse_LinksScalarShorthand_StoresSingleTarget()
    {
        const string yaml = """
            version: "1"
            items:
              - key: root
                links:
                  testedBy: child-task
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        WorkItemLinkTarget target = result.Value.Items.ShouldHaveSingleItem()
            .Links["testedBy"].ShouldHaveSingleItem();
        target.Key.ShouldBe("child-task");
        target.Id.ShouldBeNull();
    }

    [Fact]
    public void Parse_LinksNegativeZeroAndSignedIntegers_PreserveNumericIdsForValidation()
    {
        const string yaml = """
            version: "1"
            items:
              - key: root
                links:
                  related: [-5, 0, +7]
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        IReadOnlyList<WorkItemLinkTarget> targets = result.Value.Items.ShouldHaveSingleItem().Links["related"];
        targets.Select(static target => target.Id).ShouldBe([-5, 0, 7]);
        targets.ShouldAllBe(static target => target.Key == null);
    }

    [Fact]
    public void Parse_LinksEmptyScalar_ReportsSchemaError()
    {
        const string yaml = """
            version: "1"
            items:
              - key: root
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
              - key: root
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
              - key: root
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
              - key: root
                links: ~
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
              - key: root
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
    public void Parse_LinksNestedMapping_ReportsSchemaError()
    {
        const string yaml = """
            version: "1"
            items:
              - key: root
                links:
                  related:
                    id: 7
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidSchema);
    }

    [Fact]
    public void Parse_LinksNestedSequence_ReportsSchemaError()
    {
        const string yaml = """
            version: "1"
            items:
              - key: root
                links:
                  related: [one, [two]]
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidSchema);
    }

    [Fact]
    public void Parse_LinksBlankLinkType_ReportsSchemaError()
    {
        const string yaml = """
            version: "1"
            items:
              - key: root
                links:
                  "": [root]
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidSchema);
    }
}
