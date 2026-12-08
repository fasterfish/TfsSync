using System.Collections.Frozen;
using TfsSync.Core.Application.Api;
using TfsSync.Core.Application.Html;
using TfsSync.Core.Application.Sync;
using TfsSync.Core.Domain;
using TfsSync.Core.Infrastructure.Markdown;

namespace TfsSync.Core.Tests.Application;

public sealed class SyncExecutorReconcileTests
{
    private const string Related = "System.LinkTypes.Related";
    private const string Predecessor = "System.LinkTypes.Dependency-Reverse";

    private static readonly Uri BaseUrl = new("https://dev.azure.com/org/");
    private static readonly IDescriptionCanonicalizer Canonicalizer =
        new MarkdownCanonicalizer(new HtmlTransformer());

    [Fact]
    public async Task ExecuteAsync_TagsAppendPartialOverlap_PatchesUnion()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        List<IReadOnlyList<WorkItemPatchOperation>> updates = [];
        SetupUpdate(client, Existing(10, fields: Fields((WorkItemFields.Tags, "a; b"))), updates);

        SyncExecutionResult result = await ExecuteAsync(
            client,
            Item(10, tags: ["b", "c"]));

        result.Items.ShouldHaveSingleItem().Outcome.ShouldBe(SyncItemOutcome.Updated);
        WorkItemPatchOperation operation = updates.ShouldHaveSingleItem().ShouldHaveSingleItem();
        operation.Path.ShouldBe("/fields/System.Tags");
        operation.Value.ShouldBe("a; b; c");
    }

    [Fact]
    public async Task ExecuteAsync_TagsReplaceEmpty_ClearsServerTags()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        List<IReadOnlyList<WorkItemPatchOperation>> updates = [];
        SetupUpdate(client, Existing(10, fields: Fields((WorkItemFields.Tags, "a; b"))), updates);

        SyncExecutionResult result = await ExecuteAsync(
            client,
            Item(
                10,
                tags: [],
                tagsDeclared: true,
                reconcile: Reconcile(fields: new Dictionary<string, ReconcileMode>(StringComparer.OrdinalIgnoreCase)
                {
                    [WorkItemFields.Tags] = ReconcileMode.Replace,
                })));

        result.Items.ShouldHaveSingleItem().Outcome.ShouldBe(SyncItemOutcome.Updated);
        WorkItemPatchOperation operation = updates.ShouldHaveSingleItem().ShouldHaveSingleItem();
        operation.Path.ShouldBe("/fields/System.Tags");
        operation.Value.ShouldBe(string.Empty);
    }

    [Fact]
    public async Task ExecuteAsync_TagsOmitted_LeavesServerTagsUntouched()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        List<IReadOnlyList<WorkItemPatchOperation>> updates = [];
        SetupUpdate(
            client,
            Existing(10, fields: Fields((WorkItemFields.Title, "Old"), (WorkItemFields.Tags, "a; b"))),
            updates);

        SyncExecutionResult result = await ExecuteAsync(client, Item(10, title: "New"));

        result.Items.ShouldHaveSingleItem().Outcome.ShouldBe(SyncItemOutcome.Updated);
        IReadOnlyList<WorkItemPatchOperation> operations = updates.ShouldHaveSingleItem();
        operations.ShouldHaveSingleItem().Path.ShouldBe("/fields/System.Title");
        operations.ShouldNotContain(static operation => operation.Path == "/fields/System.Tags");
    }

    [Fact]
    public async Task ExecuteAsync_TitleNumericLookingDifference_IsPatched()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        List<IReadOnlyList<WorkItemPatchOperation>> updates = [];
        SetupUpdate(client, Existing(10, fields: Fields((WorkItemFields.Title, "007"))), updates);

        SyncExecutionResult result = await ExecuteAsync(client, Item(10, title: "7"));

        result.Items.ShouldHaveSingleItem().Outcome.ShouldBe(SyncItemOutcome.Updated);
        updates.ShouldHaveSingleItem().ShouldContain(static operation => operation.Path == "/fields/System.Title");
    }

    [Fact]
    public async Task ExecuteAsync_ThousandsSeparatedNumericDifference_IsPatched()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        List<IReadOnlyList<WorkItemPatchOperation>> updates = [];
        SetupUpdate(client, Existing(10, fields: Fields(("Custom.Estimate", "1,000"))), updates);

        SyncExecutionResult result = await ExecuteAsync(
            client,
            Item(10, fields: Fields(("Custom.Estimate", "1000"))));

        result.Items.ShouldHaveSingleItem().Outcome.ShouldBe(SyncItemOutcome.Updated);
        updates.ShouldHaveSingleItem().ShouldContain(static operation => operation.Path == "/fields/Custom.Estimate");
    }

    [Fact]
    public async Task ExecuteAsync_DecimalEquivalentValue_RemainsUnchanged()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        List<IReadOnlyList<WorkItemPatchOperation>> updates = [];
        SetupUpdate(client, Existing(10, fields: Fields(("Custom.Estimate", "7"))), updates);

        SyncExecutionResult result = await ExecuteAsync(
            client,
            Item(10, fields: Fields(("Custom.Estimate", "7.0"))));

        result.Items.ShouldHaveSingleItem().Outcome.ShouldBe(SyncItemOutcome.Unchanged);
        updates.ShouldBeEmpty();
    }

    [Fact]
    public async Task ExecuteAsync_ParentReparent_RemovesOldIndexAndAddsNewParent()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        List<IReadOnlyList<WorkItemPatchOperation>> updates = [];
        SetupUpdate(
            client,
            Existing(
                10,
                relations:
                [
                    Relation(Related, 9, index: 0),
                    Relation(WorkItemFields.ParentRelation, 5, index: 1),
                ]),
            updates);

        SyncExecutionResult result = await ExecuteAsync(client, Item(10, parentId: 7));

        result.Items.ShouldHaveSingleItem().Outcome.ShouldBe(SyncItemOutcome.Updated);
        IReadOnlyList<WorkItemPatchOperation> operations = updates.ShouldHaveSingleItem();
        operations.Select(static operation => operation.Path).ShouldBe(["/relations/1", "/relations/-"]);
        operations[0].Kind.ShouldBe(PatchOperationKind.Remove);
        ParentTarget(operations[1]).ShouldBe(7);
    }

    [Fact]
    public async Task ExecuteAsync_ParentNull_DetachesOnlyTheParentRelation()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        List<IReadOnlyList<WorkItemPatchOperation>> updates = [];
        SetupUpdate(
            client,
            Existing(
                10,
                relations:
                [
                    Relation(WorkItemFields.ParentRelation, 5, index: 0),
                    Relation(Related, 9, index: 1),
                ]),
            updates);

        SyncExecutionResult result = await ExecuteAsync(client, Item(10, clearsParent: true));

        result.Items.ShouldHaveSingleItem().Outcome.ShouldBe(SyncItemOutcome.Updated);
        IReadOnlyList<WorkItemPatchOperation> operations = updates.ShouldHaveSingleItem();
        operations.ShouldHaveSingleItem().Path.ShouldBe("/relations/0");
        operations.ShouldAllBe(static operation => operation.Kind == PatchOperationKind.Remove);
    }

    [Fact]
    public async Task ExecuteAsync_MixedLinkPolicies_ManagesEachDeclaredTypeIndependently()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        List<IReadOnlyList<WorkItemPatchOperation>> updates = [];
        SetupUpdate(
            client,
            Existing(
                10,
                relations:
                [
                    Relation(WorkItemFields.ParentRelation, 1, index: 0),
                    Relation(Related, 2, index: 1),
                    Relation(Related, 9, index: 2),
                    Relation(Predecessor, 4, index: 3),
                    Relation(Predecessor, 8, index: 4),
                    Relation("System.LinkTypes.Hierarchy-Forward", 6, index: 5),
                ]),
            updates);

        SyncExecutionResult result = await ExecuteAsync(
            client,
            Item(
                10,
                links:
                [
                    Link(Related, targetId: 2),
                    Link(Related, targetId: 3),
                    Link(Predecessor, targetId: 4),
                ],
                linkTypes: [Related, Predecessor],
                reconcile: Reconcile(links: new Dictionary<string, ReconcileMode>(StringComparer.OrdinalIgnoreCase)
                {
                    [Related] = ReconcileMode.Append,
                    [Predecessor] = ReconcileMode.Replace,
                })));

        result.Items.ShouldHaveSingleItem().Outcome.ShouldBe(SyncItemOutcome.Updated);
        IReadOnlyList<WorkItemPatchOperation> operations = updates.ShouldHaveSingleItem();
        operations.Select(static operation => operation.Path).ShouldBe(["/relations/4", "/relations/-"]);
        RelationTarget(operations[1]).ShouldBe(3);
        operations[1].Value.ShouldBeOfType<WorkItemRelationReference>().Rel.ShouldBe(Related);
    }

    [Fact]
    public async Task ExecuteAsync_ReplaceEmpty_ClearsOnlyThatLinkType()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        List<IReadOnlyList<WorkItemPatchOperation>> updates = [];
        SetupUpdate(
            client,
            Existing(
                10,
                relations:
                [
                    Relation(WorkItemFields.ParentRelation, 1, index: 0),
                    Relation(Related, 2, index: 1),
                    Relation(Predecessor, 3, index: 2),
                ]),
            updates);

        SyncExecutionResult result = await ExecuteAsync(
            client,
            Item(
                10,
                linkTypes: [Related],
                reconcile: Reconcile(links: new Dictionary<string, ReconcileMode>(StringComparer.OrdinalIgnoreCase)
                {
                    [Related] = ReconcileMode.Replace,
                })));

        result.Items.ShouldHaveSingleItem().Outcome.ShouldBe(SyncItemOutcome.Updated);
        IReadOnlyList<WorkItemPatchOperation> operations = updates.ShouldHaveSingleItem();
        operations.ShouldHaveSingleItem().Path.ShouldBe("/relations/1");
    }

    [Fact]
    public async Task ExecuteAsync_MultipleRelationRemovals_AreEmittedInDescendingIndexOrder()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        List<IReadOnlyList<WorkItemPatchOperation>> updates = [];
        SetupUpdate(
            client,
            Existing(
                10,
                relations:
                [
                    Relation(WorkItemFields.ParentRelation, 5, index: 0),
                    Relation(Related, 9, index: 1),
                    Relation(Predecessor, 4, index: 2),
                    Relation(Predecessor, 8, index: 3),
                ]),
            updates);

        SyncExecutionResult result = await ExecuteAsync(
            client,
            Item(
                10,
                parentId: 7,
                linkTypes: [Predecessor],
                reconcile: Reconcile(links: new Dictionary<string, ReconcileMode>(StringComparer.OrdinalIgnoreCase)
                {
                    [Predecessor] = ReconcileMode.Replace,
                })));

        result.Items.ShouldHaveSingleItem().Outcome.ShouldBe(SyncItemOutcome.Updated);
        IReadOnlyList<WorkItemPatchOperation> operations = updates.ShouldHaveSingleItem();
        operations.Select(static operation => operation.Path).ShouldBe(
        [
            "/relations/3",
            "/relations/2",
            "/relations/0",
            "/relations/-",
        ]);
        operations.Take(3).ShouldAllBe(static operation => operation.Kind == PatchOperationKind.Remove);
        ParentTarget(operations[3]).ShouldBe(7);
    }

    [Fact]
    public async Task ExecuteAsync_AppendStateAlreadyApplied_IsUnchanged()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        List<IReadOnlyList<WorkItemPatchOperation>> updates = [];
        SetupUpdate(
            client,
            Existing(
                10,
                fields: Fields((WorkItemFields.Tags, "a; b")),
                relations:
                [
                    Relation(WorkItemFields.ParentRelation, 7, index: 0),
                    Relation(Related, 2, index: 1),
                    Relation(Related, 3, index: 2),
                ]),
            updates);

        SyncExecutionResult result = await ExecuteAsync(
            client,
            Item(
                10,
                tags: ["a"],
                links: [Link(Related, targetId: 2)],
                linkTypes: [Related],
                parentId: 7));

        result.Items.ShouldHaveSingleItem().Outcome.ShouldBe(SyncItemOutcome.Unchanged);
        updates.ShouldBeEmpty();
    }

    [Fact]
    public async Task ExecuteAsync_ReplaceStateAlreadyApplied_IsUnchanged()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        List<IReadOnlyList<WorkItemPatchOperation>> updates = [];
        SetupUpdate(
            client,
            Existing(
                10,
                fields: Fields((WorkItemFields.Tags, "b; A")),
                relations:
                [
                    Relation(WorkItemFields.ParentRelation, 7, index: 0),
                    Relation(Related, 3, index: 1),
                    Relation(Related, 2, index: 2),
                ]),
            updates);

        SyncExecutionResult result = await ExecuteAsync(
            client,
            Item(
                10,
                tags: ["a", "b"],
                tagsDeclared: true,
                links: [Link(Related, targetId: 2), Link(Related, targetId: 3)],
                linkTypes: [Related],
                parentId: 7,
                reconcile: Reconcile(
                    fields: new Dictionary<string, ReconcileMode>(StringComparer.OrdinalIgnoreCase)
                    {
                        [WorkItemFields.Tags] = ReconcileMode.Replace,
                    },
                    links: new Dictionary<string, ReconcileMode>(StringComparer.OrdinalIgnoreCase)
                    {
                        [Related] = ReconcileMode.Replace,
                    })));

        result.Items.ShouldHaveSingleItem().Outcome.ShouldBe(SyncItemOutcome.Unchanged);
        updates.ShouldBeEmpty();
    }

    [Fact]
    public async Task ExecuteAsync_PredecessorLocalTarget_CreatesTargetFirstAndResolvesNewId()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        List<IReadOnlyList<WorkItemPatchOperation>> creates = [];
        int nextId = 100;
        client.CreateWorkItemAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
                Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                creates.Add(call.ArgAt<IReadOnlyList<WorkItemPatchOperation>>(2));
                return Task.FromResult(new TfsWorkItem { Id = nextId++ });
            });

        SyncExecutionResult result = await ExecuteAsync(
            client,
            Item("client", links: [Link(Predecessor, targetLocalId: "api")]),
            Item("api"));

        result.Items.Select(static item => item.Reference).ShouldBe(["api", "client"]);
        Relations(creates[0]).ShouldBeEmpty();
        Relations(creates[1]).ShouldBe([new RelationCall(Predecessor, 100)]);
    }

    private static async Task<SyncExecutionResult> ExecuteAsync(ITfsClient client, params ResolvedWorkItem[] items)
    {
        Result<SyncPlan> result = SyncPlanner.Create(items, "P", Canonicalizer);
        result.IsSuccess.ShouldBeTrue();
        return await new SyncExecutor(client, BaseUrl).ExecuteAsync(result.Value, TestContext.Current.CancellationToken);
    }

    private static void SetupUpdate(
        ITfsClient client,
        TfsWorkItem existing,
        List<IReadOnlyList<WorkItemPatchOperation>> updates)
    {
        client.GetWorkItemAsync(existing.Id, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(existing));
        client.UpdateWorkItemAsync(
                existing.Id,
                Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
                Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                updates.Add(call.ArgAt<IReadOnlyList<WorkItemPatchOperation>>(1));
                return Task.FromResult(existing with { Rev = existing.Rev + 1 });
            });
    }

    private static ResolvedWorkItem Item(
        int id,
        string? title = null,
        IReadOnlyList<string>? tags = null,
        bool tagsDeclared = false,
        IReadOnlyList<WorkItemLink>? links = null,
        IReadOnlyList<string>? linkTypes = null,
        int? parentId = null,
        bool clearsParent = false,
        ReconcilePolicy? reconcile = null,
        IReadOnlyDictionary<string, string>? fields = null) =>
        CreateItem(
            WorkItemId.FromTfsId(id),
            title,
            tags,
            tagsDeclared,
            links,
            linkTypes,
            parentId,
            clearsParent,
            reconcile,
            fields);

    private static ResolvedWorkItem Item(
        string localId,
        string? title = null,
        IReadOnlyList<string>? tags = null,
        bool tagsDeclared = false,
        IReadOnlyList<WorkItemLink>? links = null,
        IReadOnlyList<string>? linkTypes = null,
        int? parentId = null,
        bool clearsParent = false,
        ReconcilePolicy? reconcile = null,
        IReadOnlyDictionary<string, string>? fields = null) =>
        CreateItem(
            WorkItemId.FromLocalId(localId),
            title,
            tags,
            tagsDeclared,
            links,
            linkTypes,
            parentId,
            clearsParent,
            reconcile,
            fields);

    private static ResolvedWorkItem CreateItem(
        WorkItemId id,
        string? title,
        IReadOnlyList<string>? tags,
        bool tagsDeclared,
        IReadOnlyList<WorkItemLink>? links,
        IReadOnlyList<string>? linkTypes,
        int? parentId,
        bool clearsParent,
        ReconcilePolicy? reconcile,
        IReadOnlyDictionary<string, string>? fields) =>
        new()
        {
            Id = id,
            Project = "P",
            Spec = new WorkItemSpec
            {
                WorkItemType = "Task",
                Title = title ?? id.LocalId,
                Tags = tags ?? [],
                Fields = fields ?? FrozenDictionary<string, string>.Empty,
            },
            Links = links ?? [],
            DeclaredLinkTypes = linkTypes?.ToFrozenSet(StringComparer.OrdinalIgnoreCase) ?? FrozenSet<string>.Empty,
            Parent = parentId is { } parent ? new LinkTarget { Id = parent } : null,
            ClearsParent = clearsParent,
            DeclaresTags = tagsDeclared,
            Reconcile = reconcile ?? new ReconcilePolicy(),
        };

    private static ReconcilePolicy Reconcile(
        IReadOnlyDictionary<string, ReconcileMode>? fields = null,
        IReadOnlyDictionary<string, ReconcileMode>? links = null) => new()
        {
            Fields = fields ?? FrozenDictionary<string, ReconcileMode>.Empty,
            Links = links ?? FrozenDictionary<string, ReconcileMode>.Empty,
        };

    private static TfsWorkItem Existing(
        int id,
        IReadOnlyDictionary<string, string>? fields = null,
        IReadOnlyList<TfsWorkItemRelation>? relations = null) => new()
        {
            Id = id,
            Rev = 1,
            Fields = fields ?? FrozenDictionary<string, string>.Empty,
            Relations = relations ?? [],
        };

    private static Dictionary<string, string> Fields(params (string Key, string Value)[] fields) =>
        fields.ToDictionary(
            static field => field.Key,
            static field => field.Value,
            StringComparer.OrdinalIgnoreCase);

    private static TfsWorkItemRelation Relation(string relationType, int targetId, int index) => new()
    {
        Index = index,
        Rel = relationType,
        Url = new Uri($"https://dev.azure.com/org/_apis/wit/workItems/{targetId}"),
        TargetId = targetId,
    };

    private static WorkItemLink Link(string relationType, string? targetLocalId = null, int? targetId = null) => new()
    {
        RelationType = relationType,
        TargetLocalId = targetLocalId,
        TargetId = targetId,
    };

    private static int ParentTarget(WorkItemPatchOperation operation) => RelationTarget(operation);

    private static int RelationTarget(WorkItemPatchOperation operation)
    {
        WorkItemRelationReference relation = operation.Value.ShouldBeOfType<WorkItemRelationReference>();
        string path = relation.Url.AbsolutePath.TrimEnd('/');
        int separator = path.LastIndexOf('/');
        return int.Parse(path[(separator + 1)..], System.Globalization.CultureInfo.InvariantCulture);
    }

    private static List<RelationCall> Relations(IReadOnlyList<WorkItemPatchOperation> operations)
    {
        List<RelationCall> relations = [];
        foreach (WorkItemPatchOperation operation in operations)
        {
            if (operation.Path != "/relations/-" || operation.Value is not WorkItemRelationReference relation)
            {
                continue;
            }

            relations.Add(new RelationCall(relation.Rel, RelationTarget(operation)));
        }

        return relations;
    }

    private sealed record RelationCall(string RelationType, int TargetId);
}
