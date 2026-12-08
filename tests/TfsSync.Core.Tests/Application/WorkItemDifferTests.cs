using TfsSync.Core.Application.Sync;
using TfsSync.Core.Domain;

namespace TfsSync.Core.Tests.Application;

public sealed class WorkItemDifferTests
{
    private const string Related = "System.LinkTypes.Related";
    private const string Predecessor = "System.LinkTypes.Dependency-Reverse";

    [Fact]
    public void BuildTagsOperation_Omitted_IsUnmanaged()
    {
        WorkItemPatchOperation? operation = WorkItemDiffer.BuildTagsOperation(
            ["a"],
            declared: false,
            ReconcileMode.Append,
            Fields((WorkItemFields.Tags, "a; b")));

        operation.ShouldBeNull();
    }

    [Fact]
    public void BuildTagsOperation_AppendEmpty_IsNoOp()
    {
        WorkItemPatchOperation? operation = WorkItemDiffer.BuildTagsOperation(
            [],
            declared: true,
            ReconcileMode.Append,
            Fields((WorkItemFields.Tags, "a; b")));

        operation.ShouldBeNull();
    }

    [Fact]
    public void BuildTagsOperation_AppendSubset_IsUnchanged()
    {
        WorkItemPatchOperation? operation = WorkItemDiffer.BuildTagsOperation(
            ["B", "a"],
            declared: true,
            ReconcileMode.Append,
            Fields((WorkItemFields.Tags, "a; b; c")));

        operation.ShouldBeNull();
    }

    [Fact]
    public void BuildTagsOperation_AppendPartialOverlap_PreservesServerTagsAndAppendsMissing()
    {
        WorkItemPatchOperation? operation = WorkItemDiffer.BuildTagsOperation(
            ["b", "c"],
            declared: true,
            ReconcileMode.Append,
            Fields((WorkItemFields.Tags, "a; b")));

        operation.ShouldNotBeNull();
        operation.Path.ShouldBe("/fields/System.Tags");
        operation.Value.ShouldBe("a; b; c");
    }

    [Fact]
    public void BuildTagsOperation_ReplaceEmpty_ClearsExistingTags()
    {
        WorkItemPatchOperation? operation = WorkItemDiffer.BuildTagsOperation(
            [],
            declared: true,
            ReconcileMode.Replace,
            Fields((WorkItemFields.Tags, "a; b")));

        operation.ShouldNotBeNull();
        operation.Path.ShouldBe("/fields/System.Tags");
        operation.Value.ShouldBe(string.Empty);
    }

    [Fact]
    public void BuildTagsOperation_ReplaceEmptyWhenServerEmpty_IsUnchanged()
    {
        WorkItemPatchOperation? operation = WorkItemDiffer.BuildTagsOperation(
            [],
            declared: true,
            ReconcileMode.Replace,
            Fields());

        operation.ShouldBeNull();
    }

    [Fact]
    public void BuildTagsOperation_ReplaceSameSetDifferentOrderAndCase_IsUnchanged()
    {
        WorkItemPatchOperation? operation = WorkItemDiffer.BuildTagsOperation(
            ["a", "b"],
            declared: true,
            ReconcileMode.Replace,
            Fields((WorkItemFields.Tags, " B ; A ")));

        operation.ShouldBeNull();
    }

    [Fact]
    public void BuildTagsOperation_ReplaceMismatch_WritesExactDesiredTags()
    {
        WorkItemPatchOperation? operation = WorkItemDiffer.BuildTagsOperation(
            ["c", "d"],
            declared: true,
            ReconcileMode.Replace,
            Fields((WorkItemFields.Tags, "a; b")));

        operation.ShouldNotBeNull();
        operation.Value.ShouldBe("c; d");
    }

    [Fact]
    public void BuildTagsOperation_AppendAfterPatch_IsIdempotent()
    {
        WorkItemPatchOperation? operation = WorkItemDiffer.BuildTagsOperation(
            ["b", "c"],
            declared: true,
            ReconcileMode.Append,
            Fields((WorkItemFields.Tags, "a; b")));
        string applied = operation.ShouldNotBeNull().Value.ShouldBeOfType<string>();

        WorkItemDiffer.BuildTagsOperation(
            ["b", "c"],
            declared: true,
            ReconcileMode.Append,
            Fields((WorkItemFields.Tags, applied))).ShouldBeNull();
    }

    [Fact]
    public void DiffParent_SameParent_IsUnchanged()
    {
        TfsWorkItem existing = Item(Relation(WorkItemFields.ParentRelation, 5, index: 0));

        WorkItemDiffer.DiffParent(5, existing).IsEmpty.ShouldBeTrue();
    }

    [Fact]
    public void DiffParent_Reparent_RemovesOldAndAddsNew()
    {
        TfsWorkItem existing = Item(
            Relation(WorkItemFields.ParentRelation, 5, index: 0),
            Relation(Related, 9, index: 1));

        WorkItemDiffer.RelationDiff diff = WorkItemDiffer.DiffParent(7, existing);

        diff.RemoveIndexes.ShouldBe([0]);
        diff.AddTargets.ShouldBe([7]);
    }

    [Fact]
    public void DiffParent_NoExistingParent_AddsOnly()
    {
        WorkItemDiffer.RelationDiff diff = WorkItemDiffer.DiffParent(7, Item());

        diff.RemoveIndexes.ShouldBeEmpty();
        diff.AddTargets.ShouldBe([7]);
    }

    [Fact]
    public void DiffParent_Detach_RemovesExistingParent()
    {
        TfsWorkItem existing = Item(Relation(WorkItemFields.ParentRelation, 5, index: 0));

        WorkItemDiffer.RelationDiff diff = WorkItemDiffer.DiffParent(null, existing);

        diff.RemoveIndexes.ShouldBe([0]);
        diff.AddTargets.ShouldBeEmpty();
    }

    [Fact]
    public void DiffParent_DetachWithoutParent_IsUnchanged()
    {
        WorkItemDiffer.DiffParent(null, Item()).IsEmpty.ShouldBeTrue();
    }

    [Fact]
    public void DiffLinkType_Append_AddsOnlyMissingAndKeepsServerExtras()
    {
        TfsWorkItem existing = Item(
            Relation(Related, 1, index: 0),
            Relation(Related, 2, index: 1));

        WorkItemDiffer.RelationDiff diff = WorkItemDiffer.DiffLinkType(Related, ReconcileMode.Append, [2, 3], existing);

        diff.RemoveIndexes.ShouldBeEmpty();
        diff.AddTargets.ShouldBe([3]);
    }

    [Fact]
    public void DiffLinkType_AppendSubset_IsUnchanged()
    {
        TfsWorkItem existing = Item(
            Relation(Related, 1, index: 0),
            Relation(Related, 2, index: 1));

        WorkItemDiffer.DiffLinkType(Related, ReconcileMode.Append, [2], existing).IsEmpty.ShouldBeTrue();
    }

    [Fact]
    public void DiffLinkType_ReplaceEmpty_RemovesOnlyThatLinkType()
    {
        TfsWorkItem existing = Item(
            Relation(WorkItemFields.ParentRelation, 1, index: 0),
            Relation(Related, 2, index: 1),
            Relation(Predecessor, 3, index: 2));

        WorkItemDiffer.RelationDiff diff = WorkItemDiffer.DiffLinkType(Related, ReconcileMode.Replace, [], existing);

        diff.RemoveIndexes.ShouldBe([1]);
        diff.AddTargets.ShouldBeEmpty();
    }

    [Fact]
    public void DiffLinkType_ReplaceMismatch_RemovesMissingAndAddsNew()
    {
        TfsWorkItem existing = Item(
            Relation(Related, 1, index: 0),
            Relation(Related, 2, index: 1));

        WorkItemDiffer.RelationDiff diff = WorkItemDiffer.DiffLinkType(Related, ReconcileMode.Replace, [2, 3], existing);

        diff.RemoveIndexes.ShouldBe([0]);
        diff.AddTargets.ShouldBe([3]);
    }

    [Fact]
    public void DiffLinkType_ReplaceSameSet_IsUnchanged()
    {
        TfsWorkItem existing = Item(
            Relation(Related, 1, index: 0),
            Relation(Related, 2, index: 1));

        WorkItemDiffer.DiffLinkType(Related, ReconcileMode.Replace, [2, 1], existing).IsEmpty.ShouldBeTrue();
    }

    [Fact]
    public void DiffLinkType_ReplaceAfterPatch_IsIdempotent()
    {
        TfsWorkItem existing = Item(
            Relation(Related, 1, index: 0),
            Relation(Related, 2, index: 1));
        WorkItemDiffer.RelationDiff diff = WorkItemDiffer.DiffLinkType(Related, ReconcileMode.Replace, [2, 3], existing);
        diff.RemoveIndexes.ShouldBe([0]);
        diff.AddTargets.ShouldBe([3]);

        TfsWorkItem applied = Item(
            Relation(Related, 2, index: 0),
            Relation(Related, 3, index: 1));

        WorkItemDiffer.DiffLinkType(Related, ReconcileMode.Replace, [3, 2], applied).IsEmpty.ShouldBeTrue();
    }

    [Fact]
    public void BuildRelationOperations_SortsEveryRelationRemovalByDescendingIndexBeforeAdds()
    {
        IReadOnlyList<WorkItemPatchOperation> operations = WorkItemDiffer.BuildRelationOperations(
            [1, 4, 2],
            [(WorkItemFields.ParentRelation, 9, null), (Related, 7, null)],
            new Uri("https://dev.azure.com/org/"));

        operations.Select(static operation => operation.Path).ShouldBe(
        [
            "/relations/4",
            "/relations/2",
            "/relations/1",
            "/relations/-",
            "/relations/-",
        ]);
        operations.Take(3).ShouldAllBe(static operation => operation.Kind == PatchOperationKind.Remove);
        operations.Skip(3).ShouldAllBe(static operation => operation.Kind == PatchOperationKind.Add);
    }

    [Fact]
    public void BuildRelationOperations_WithComments_PropagatesComments()
    {
        IReadOnlyList<WorkItemPatchOperation> operations = WorkItemDiffer.BuildRelationOperations(
            [],
            [(Related, 7, "same goal"), (Related, 8, null)],
            new Uri("https://dev.azure.com/org/"));

        operations.Select(static operation =>
                ((WorkItemRelationReference)operation.Value!).Comment)
            .ShouldBe(["same goal", null]);
    }

    private static TfsWorkItem Item(params TfsWorkItemRelation[] relations) => new()
    {
        Id = 10,
        Relations = relations,
    };

    private static TfsWorkItemRelation Relation(string relationType, int targetId, int index) => new()
    {
        Index = index,
        Rel = relationType,
        Url = new Uri($"https://dev.azure.com/org/_apis/wit/workItems/{targetId}"),
    };

    private static Dictionary<string, string> Fields(params (string Key, string Value)[] fields) =>
        fields.ToDictionary(
            static field => field.Key,
            static field => field.Value,
            StringComparer.OrdinalIgnoreCase);
}
