using TfsSync.Core.Application.Api;
using TfsSync.Core.Domain;

namespace TfsSync.Core.Tests.Application;

public sealed class WorkItemPatchBuilderTests
{
    [Fact]
    public void BuildCreate_WithFullSpec_EmitsDeterministicOrderedOperations()
    {
        WorkItemSpec spec = new WorkItemSpec
        {
            Title = "Title",
            Description = "ignored in favour of rendered HTML",
            Fields = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["System.Title"] = "override",
                ["Microsoft.VSTS.Common.Priority"] = "2",
                ["Custom.Field"] = "value",
            },
            Tags = ["alpha", " beta ", "ALPHA", " "],
        };

        IReadOnlyList<WorkItemPatchOperation> operations = WorkItemPatchBuilder.BuildCreate(spec, "<p>Hello</p>");

        operations.Select(static operation => operation.Path).ShouldBe(
        [
            "/fields/System.Title",
            "/fields/System.Description",
            "/fields/System.Tags",
            "/fields/Custom.Field",
            "/fields/Microsoft.VSTS.Common.Priority",
        ]);
        operations.ShouldAllBe(static operation => operation.Kind == PatchOperationKind.Add);
        operations[0].Value.ShouldBe("Title");
        operations[1].Value.ShouldBe("<p>Hello</p>");
        operations[2].Value.ShouldBe("alpha; beta");
        operations[3].Value.ShouldBe("value");
    }

    [Fact]
    public void BuildUpdate_UsesUpsertAddOperations()
    {
        WorkItemSpec spec = new WorkItemSpec { Title = "Updated" };

        IReadOnlyList<WorkItemPatchOperation> operations = WorkItemPatchBuilder.BuildUpdate(spec, null);

        WorkItemPatchOperation operation = operations.ShouldHaveSingleItem();
        operation.Kind.ShouldBe(PatchOperationKind.Add);
        operation.Path.ShouldBe("/fields/System.Title");
        operation.Value.ShouldBe("Updated");
    }

    [Fact]
    public void BuildUpdate_WithUnsetField_EmitsAddSoTfsUpsertsTheValue()
    {
        WorkItemSpec spec = new WorkItemSpec
        {
            Title = "Updated",
            Fields = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["Microsoft.VSTS.Common.Priority"] = "2",
            },
        };

        IReadOnlyList<WorkItemPatchOperation> operations = WorkItemPatchBuilder.BuildUpdate(spec, "<p>Body</p>");

        operations.ShouldAllBe(static operation => operation.Kind == PatchOperationKind.Add);
    }

    [Fact]
    public void BuildCreate_WithoutTitleOrDescription_OmitsThoseOperations()
    {
        WorkItemSpec spec = new WorkItemSpec
        {
            Fields = new Dictionary<string, string>(StringComparer.Ordinal) { ["System.Tags"] = "ignored" },
        };

        IReadOnlyList<WorkItemPatchOperation> operations = WorkItemPatchBuilder.BuildCreate(spec, null);

        operations.ShouldBeEmpty();
    }

    [Fact]
    public void BuildCreate_WithDescriptionOnly_IncludesEmptyDescriptionValue()
    {
        WorkItemSpec spec = new WorkItemSpec();

        IReadOnlyList<WorkItemPatchOperation> operations = WorkItemPatchBuilder.BuildCreate(spec, string.Empty);

        WorkItemPatchOperation operation = operations.ShouldHaveSingleItem();
        operation.Path.ShouldBe("/fields/System.Description");
        operation.Value.ShouldBe(string.Empty);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Build_DuplicateFieldPathsDifferingOnlyByCase_EmitSingleOperationWithLastValue(bool create)
    {
        WorkItemSpec spec = new WorkItemSpec
        {
            Fields = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["Microsoft.VSTS.Common.Discipline"] = "Architecture",
                ["microsoft.vsts.common.discipline"] = "Frontend",
            },
        };

        IReadOnlyList<WorkItemPatchOperation> operations = create
            ? WorkItemPatchBuilder.BuildCreate(spec, null)
            : WorkItemPatchBuilder.BuildUpdate(spec, null);

        WorkItemPatchOperation operation = operations.ShouldHaveSingleItem();
        operation.Path.ShouldBe("/fields/microsoft.vsts.common.discipline");
        operation.Value.ShouldBe("Frontend");
    }

    [Fact]
    public void BuildCreate_WithNullSpec_ThrowsArgumentNullException() => Should.Throw<ArgumentNullException>(() => WorkItemPatchBuilder.BuildCreate(null!, null));

    [Fact]
    public void BuildParentLink_BuildsHierarchyReverseRelation()
    {
        WorkItemPatchOperation operation = WorkItemPatchBuilder.BuildParentLink(
            7,
            new Uri("https://dev.azure.com/org/"));

        operation.Kind.ShouldBe(PatchOperationKind.Add);
        operation.Path.ShouldBe("/relations/-");

        WorkItemRelationReference relation = operation.Value.ShouldBeOfType<WorkItemRelationReference>();
        relation.Rel.ShouldBe(WorkItemFields.ParentRelation);
        relation.Url.AbsoluteUri.ShouldBe("https://dev.azure.com/org/_apis/wit/workItems/7");
    }

    [Fact]
    public void BuildParentLink_WithBaseUrlWithoutTrailingSlash_NormalizesUrl()
    {
        WorkItemPatchOperation operation = WorkItemPatchBuilder.BuildParentLink(7, new Uri("https://tfs.local/tfs/DefaultCollection"));

        WorkItemRelationReference relation = operation.Value.ShouldBeOfType<WorkItemRelationReference>();
        relation.Url.AbsoluteUri.ShouldBe("https://tfs.local/tfs/DefaultCollection/_apis/wit/workItems/7");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void BuildParentLink_WithNonPositiveParentId_ThrowsArgumentOutOfRangeException(int parentId)
    {
        Should.Throw<ArgumentOutOfRangeException>(
            () => WorkItemPatchBuilder.BuildParentLink(parentId, new Uri("https://dev.azure.com/org/")));
    }

    [Fact]
    public void BuildParentLink_WithNullBaseUrl_ThrowsArgumentNullException() => Should.Throw<ArgumentNullException>(() => WorkItemPatchBuilder.BuildParentLink(1, null!));

    [Fact]
    public void BuildRelationLink_BuildsRequestedRelationTypeAndTarget()
    {
        WorkItemPatchOperation operation = WorkItemPatchBuilder.BuildRelationLink(
            "System.LinkTypes.Dependency-Forward",
            9,
            new Uri("https://dev.azure.com/org"));

        operation.Kind.ShouldBe(PatchOperationKind.Add);
        operation.Path.ShouldBe("/relations/-");

        WorkItemRelationReference relation = operation.Value.ShouldBeOfType<WorkItemRelationReference>();
        relation.Rel.ShouldBe("System.LinkTypes.Dependency-Forward");
        relation.Url.AbsoluteUri.ShouldBe("https://dev.azure.com/org/_apis/wit/workItems/9");
    }

    [Fact]
    public void BuildRelationLink_WithComment_AttachesCommentToRelation()
    {
        WorkItemPatchOperation operation = WorkItemPatchBuilder.BuildRelationLink(
            "System.LinkTypes.Related",
            9,
            new Uri("https://dev.azure.com/org/"),
            "Same goal");

        WorkItemRelationReference relation = operation.Value.ShouldBeOfType<WorkItemRelationReference>();
        relation.Comment.ShouldBe("Same goal");
    }

    [Fact]
    public void BuildRelationLink_WithBlankRelationType_ThrowsArgumentException()
    {
        Should.Throw<ArgumentException>(
            () => WorkItemPatchBuilder.BuildRelationLink(" ", 1, new Uri("https://dev.azure.com/org/")));
    }

    [Fact]
    public void AddRelation_WithNullRelation_ThrowsArgumentNullException() => Should.Throw<ArgumentNullException>(() => WorkItemPatchOperation.AddRelation(null!));
}
