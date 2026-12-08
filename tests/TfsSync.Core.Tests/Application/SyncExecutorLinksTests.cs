using System.Collections.Frozen;
using System.Net;
using TfsSync.Core.Application.Api;
using TfsSync.Core.Application.Html;
using TfsSync.Core.Application.Sync;
using TfsSync.Core.Domain;
using TfsSync.Core.Infrastructure.Markdown;

namespace TfsSync.Core.Tests.Application;

public sealed class SyncExecutorLinksTests
{
    private const string Related = "System.LinkTypes.Related";

    private static readonly Uri BaseUrl = new("https://dev.azure.com/org/");
    private static readonly IDescriptionCanonicalizer Canonicalizer =
        new MarkdownCanonicalizer(new HtmlTransformer());

    [Fact]
    public async Task ExecuteAsync_LinksToEarlierKey_AttachesRelationInTheSameCreate()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        List<CreateCall> creates = [];
        int nextId = 100;
        client.CreateWorkItemAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
                Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                creates.Add(new CreateCall(
                    call.ArgAt<string>(0),
                    call.ArgAt<string>(1),
                    call.ArgAt<IReadOnlyList<WorkItemPatchOperation>>(2)));
                return Task.FromResult(new TfsWorkItem { Id = nextId++ });
            });

        SyncPlan plan = CreatePlan(
            Item("a"),
            Item("b", links: [Link(Related, targetLocalId: "a")]));

        SyncExecutionResult result = await new SyncExecutor(client, BaseUrl)
            .ExecuteAsync(plan, TestContext.Current.CancellationToken);

        creates.Count.ShouldBe(2);
        Relations(creates[0].Operations).ShouldBeEmpty();
        Relations(creates[1].Operations).ShouldBe([new RelationCall(Related, 100)]);
        result.Items.Select(static item => item.Outcome).ShouldBe(
        [
            SyncItemOutcome.Created,
            SyncItemOutcome.Created,
        ]);
        result.Items[1].Message.ShouldBe("Task, 1 relation link added");
    }

    [Fact]
    public async Task ExecuteAsync_ExternalTargetId_VerifiesOncePerRunAndAttachesRelation()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        List<CreateCall> creates = [];
        int nextId = 100;
        client.CreateWorkItemAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
                Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                creates.Add(new CreateCall(
                    call.ArgAt<string>(0),
                    call.ArgAt<string>(1),
                    call.ArgAt<IReadOnlyList<WorkItemPatchOperation>>(2)));
                return Task.FromResult(new TfsWorkItem { Id = nextId++ });
            });
        client.GetWorkItemAsync(1234, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TfsWorkItem { Id = 1234 }));

        SyncPlan plan = CreatePlan(
            Item("a", links: [Link(Related, targetId: 1234)]),
            Item("b", links: [Link(Related, targetId: 1234)]));

        SyncExecutionResult result = await new SyncExecutor(client, BaseUrl)
            .ExecuteAsync(plan, TestContext.Current.CancellationToken);

        Relations(creates[0].Operations).ShouldBe([new RelationCall(Related, 1234)]);
        Relations(creates[1].Operations).ShouldBe([new RelationCall(Related, 1234)]);
        result.Items.ShouldAllBe(static item => item.Outcome == SyncItemOutcome.Created);
        await client.Received(1).GetWorkItemAsync(1234, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_MissingExternalTarget_FailsItemAndIsolatesUnrelatedItem()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        client.CreateWorkItemAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TfsWorkItem { Id = 200 }));
        client.GetWorkItemAsync(999, Arg.Any<CancellationToken>())
            .Returns(Task.FromException<TfsWorkItem>(
                new TfsApiException("missing", HttpStatusCode.NotFound, responseBody: null)));

        SyncPlan plan = CreatePlan(
            Item("bad", links: [Link(Related, targetId: 999)]),
            Item("good"));

        SyncExecutionResult result = await new SyncExecutor(client, BaseUrl)
            .ExecuteAsync(plan, TestContext.Current.CancellationToken);

        result.Items.Select(static item => item.Outcome).ShouldBe(
        [
            SyncItemOutcome.Failed,
            SyncItemOutcome.Created,
        ]);
        result.Items[0].Message.ShouldBe("Link target #999 does not exist.");
        result.Items[1].Id.ShouldBe(200);
        await client.Received(1).CreateWorkItemAsync(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_ForwardLink_IsAppliedInASecondPassPatch()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        List<CreateCall> creates = [];
        List<UpdateCall> updates = [];
        int nextId = 100;
        client.CreateWorkItemAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
                Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                creates.Add(new CreateCall(
                    call.ArgAt<string>(0),
                    call.ArgAt<string>(1),
                    call.ArgAt<IReadOnlyList<WorkItemPatchOperation>>(2)));
                return Task.FromResult(new TfsWorkItem { Id = nextId++ });
            });
        client.GetWorkItemAsync(100, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TfsWorkItem { Id = 100, Rev = 1 }));
        client.UpdateWorkItemAsync(
                Arg.Any<int>(),
                Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
                Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                updates.Add(new UpdateCall(
                    call.ArgAt<int>(0),
                    call.ArgAt<IReadOnlyList<WorkItemPatchOperation>>(1)));
                return Task.FromResult(new TfsWorkItem { Id = call.ArgAt<int>(0), Rev = 2 });
            });

        SyncPlan plan = CreatePlan(
            Item("a", links: [Link(Related, targetLocalId: "b")]),
            Item("b"));

        SyncExecutionResult result = await new SyncExecutor(client, BaseUrl)
            .ExecuteAsync(plan, TestContext.Current.CancellationToken);

        Relations(creates[0].Operations).ShouldBeEmpty();
        Relations(creates[1].Operations).ShouldBe([new RelationCall(Related, 100)]);
        updates.ShouldBeEmpty();
        result.Items.Select(static item => item.Outcome).ShouldBe(
        [
            SyncItemOutcome.Created,
            SyncItemOutcome.Created,
        ]);
        result.Items[1].Message.ShouldBe("Task, 1 relation link added");
    }

    [Fact]
    public async Task ExecuteAsync_MutualLinks_SkipRelationsAlreadyPresent()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        List<CreateCall> creates = [];
        int nextId = 100;
        client.CreateWorkItemAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
                Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                creates.Add(new CreateCall(
                    call.ArgAt<string>(0),
                    call.ArgAt<string>(1),
                    call.ArgAt<IReadOnlyList<WorkItemPatchOperation>>(2)));
                return Task.FromResult(new TfsWorkItem { Id = nextId++ });
            });
        client.GetWorkItemAsync(100, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TfsWorkItem
            {
                Id = 100,
                Rev = 1,
                Relations =
                [
                    new TfsWorkItemRelation
                    {
                        Rel = Related,
                        Url = new Uri("https://dev.azure.com/org/_apis/wit/workItems/101"),
                    },
                ],
            }));

        SyncPlan plan = CreatePlan(
            Item("a", links: [Link(Related, targetLocalId: "b")]),
            Item("b", links: [Link(Related, targetLocalId: "a")]));

        SyncExecutionResult result = await new SyncExecutor(client, BaseUrl)
            .ExecuteAsync(plan, TestContext.Current.CancellationToken);

        Relations(creates[1].Operations).ShouldBe([new RelationCall(Related, 100)]);
        await client.DidNotReceive().UpdateWorkItemAsync(
            Arg.Any<int>(),
            Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
            Arg.Any<CancellationToken>());
        result.Items.Select(static item => item.Outcome).ShouldBe(
        [
            SyncItemOutcome.Created,
            SyncItemOutcome.Created,
        ]);
    }

    [Fact]
    public async Task ExecuteAsync_UpdateWithExistingRelation_SkipsDuplicateRelation()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        List<UpdateCall> updates = [];
        client.GetWorkItemAsync(10, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TfsWorkItem
            {
                Id = 10,
                Rev = 1,
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    [WorkItemFields.Title] = "Old",
                },
                Relations =
                [
                    new TfsWorkItemRelation
                    {
                        Rel = Related,
                        Url = new Uri("https://dev.azure.com/org/_apis/wit/workItems/42"),
                    },
                ],
            }));
        client.GetWorkItemAsync(42, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TfsWorkItem { Id = 42 }));
        client.UpdateWorkItemAsync(
                Arg.Any<int>(),
                Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
                Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                updates.Add(new UpdateCall(
                    call.ArgAt<int>(0),
                    call.ArgAt<IReadOnlyList<WorkItemPatchOperation>>(1)));
                return Task.FromResult(new TfsWorkItem { Id = 10, Rev = 2 });
            });

        SyncPlan plan = CreatePlan(Item(id: 10, title: "New", links: [Link(Related, targetId: 42)]));

        SyncExecutionResult result = await new SyncExecutor(client, BaseUrl)
            .ExecuteAsync(plan, TestContext.Current.CancellationToken);

        Relations(updates.ShouldHaveSingleItem().Operations).ShouldBeEmpty();
        result.Items.ShouldHaveSingleItem().Outcome.ShouldBe(SyncItemOutcome.Updated);
        result.Items[0].Message.ShouldBe("rev 1 -> 2: Title");
        await client.Received(1).GetWorkItemAsync(42, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_CreatedItemWithDeferredLink_StaysCreated()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        List<UpdateCall> updates = [];
        int nextId = 100;
        client.GetWorkItemAsync(100, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TfsWorkItem { Id = 100, Rev = 1 }));
        client.UpdateWorkItemAsync(
                Arg.Any<int>(),
                Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
                Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                updates.Add(new UpdateCall(
                    call.ArgAt<int>(0),
                    call.ArgAt<IReadOnlyList<WorkItemPatchOperation>>(1)));
                return Task.FromResult(new TfsWorkItem { Id = call.ArgAt<int>(0), Rev = 2 });
            });
        client.CreateWorkItemAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
                Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(new TfsWorkItem { Id = nextId++ }));

        SyncPlan plan = CreatePlan(
            Item("a", links: [Link(Related, targetLocalId: "b")]),
            Item("b", links: [Link(Related, targetLocalId: "a")]));

        SyncExecutionResult result = await new SyncExecutor(client, BaseUrl)
            .ExecuteAsync(plan, TestContext.Current.CancellationToken);

        result.Items.ShouldAllBe(static item => item.Outcome == SyncItemOutcome.Created);
        result.Items[0].Message.ShouldBe("Task; 1 relation link added");
        Relations(updates.ShouldHaveSingleItem().Operations).ShouldBe([new RelationCall(Related, 101)]);
        await client.Received(1).GetWorkItemAsync(100, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_DeferredTargetFailed_MarksLinkingItemFailed()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        int calls = 0;
        client.CreateWorkItemAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
                Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                calls++;
                return calls == 1
                    ? throw new TfsApiException("boom", HttpStatusCode.BadRequest, responseBody: null)
                    : Task.FromResult(new TfsWorkItem { Id = 200 });
            });

        SyncPlan plan = CreatePlan(
            Item("a", links: [Link(Related, targetLocalId: "b")]),
            Item("b"));

        SyncExecutionResult result = await new SyncExecutor(client, BaseUrl)
            .ExecuteAsync(plan, TestContext.Current.CancellationToken);

        result.Items.Select(static item => item.Outcome).ShouldBe(
        [
            SyncItemOutcome.Failed,
            SyncItemOutcome.Failed,
        ]);
        result.Items[1].Message.ShouldBe("Link target 'b' did not complete successfully.");
        await client.DidNotReceive().UpdateWorkItemAsync(
            Arg.Any<int>(),
            Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_CreateWithMixedResolvedAndForwardLink_DefersEntireRelationType()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        List<CreateCall> creates = [];
        List<UpdateCall> updates = [];
        int nextId = 100;
        client.CreateWorkItemAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
                Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                creates.Add(new CreateCall(
                    call.ArgAt<string>(0),
                    call.ArgAt<string>(1),
                    call.ArgAt<IReadOnlyList<WorkItemPatchOperation>>(2)));
                return Task.FromResult(new TfsWorkItem { Id = nextId++ });
            });
        client.GetWorkItemAsync(1234, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TfsWorkItem { Id = 1234 }));
        client.GetWorkItemAsync(100, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TfsWorkItem { Id = 100, Rev = 1 }));
        client.UpdateWorkItemAsync(
                Arg.Any<int>(),
                Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
                Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                updates.Add(new UpdateCall(
                    call.ArgAt<int>(0),
                    call.ArgAt<IReadOnlyList<WorkItemPatchOperation>>(1)));
                return Task.FromResult(new TfsWorkItem { Id = call.ArgAt<int>(0), Rev = 2 });
            });

        SyncPlan plan = CreatePlan(
            Item("a", links: [Link(Related, targetId: 1234), Link(Related, targetLocalId: "b")]),
            Item("b", links: [Link(Related, targetLocalId: "a")]));

        SyncExecutionResult result = await new SyncExecutor(client, BaseUrl)
            .ExecuteAsync(plan, TestContext.Current.CancellationToken);

        Relations(creates[0].Operations).ShouldBeEmpty();
        Relations(updates.ShouldHaveSingleItem().Operations).ShouldBe(
            [new RelationCall(Related, 1234), new RelationCall(Related, 101)]);
        result.Items[0].Outcome.ShouldBe(SyncItemOutcome.Created);
        result.Items[0].Message.ShouldBe("Task; 2 relation links added");
    }

    [Fact]
    public async Task ExecuteAsync_UpdateWithMixedResolvedAndForwardLink_DefersEntireRelationType()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        List<CreateCall> creates = [];
        List<UpdateCall> updates = [];
        int nextId = 100;
        client.CreateWorkItemAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
                Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                creates.Add(new CreateCall(
                    call.ArgAt<string>(0),
                    call.ArgAt<string>(1),
                    call.ArgAt<IReadOnlyList<WorkItemPatchOperation>>(2)));
                return Task.FromResult(new TfsWorkItem { Id = nextId++ });
            });
        client.GetWorkItemAsync(1234, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TfsWorkItem { Id = 1234 }));
        client.GetWorkItemAsync(10, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TfsWorkItem { Id = 10, Rev = 1 }));
        client.GetWorkItemAsync(100, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TfsWorkItem { Id = 100, Rev = 1 }));
        client.UpdateWorkItemAsync(
                Arg.Any<int>(),
                Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
                Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                updates.Add(new UpdateCall(
                    call.ArgAt<int>(0),
                    call.ArgAt<IReadOnlyList<WorkItemPatchOperation>>(1)));
                return Task.FromResult(new TfsWorkItem { Id = call.ArgAt<int>(0), Rev = 2 });
            });

        SyncPlan plan = CreatePlan(
            Item(
                id: 10,
                links:
                [
                    Link(Related, targetId: 1234, comment: "external"),
                    Link(Related, targetLocalId: "b", comment: "forward"),
                ],
                linkTypes: [Related]),
            Item("b", links: [Link(Related, targetLocalId: "c")], linkTypes: [Related]),
            Item("c", links: [Link(Related, targetLocalId: "b")], linkTypes: [Related]));

        SyncExecutionResult result = await new SyncExecutor(client, BaseUrl)
            .ExecuteAsync(plan, TestContext.Current.CancellationToken);

        UpdateCall update = updates[0];
        update.Id.ShouldBe(10);
        Relations(update.Operations).ShouldBe(
            [new RelationCall(Related, 1234), new RelationCall(Related, 100)]);
        RelationComments(update.Operations).ShouldBe(["external", "forward"]);
        result.Items[0].Outcome.ShouldBe(SyncItemOutcome.Updated);
    }

    [Fact]
    public async Task ExecuteAsync_LinkComment_PropagatesToRelation()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        List<CreateCall> creates = [];
        int nextId = 100;
        client.CreateWorkItemAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
                Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                creates.Add(new CreateCall(
                    call.ArgAt<string>(0),
                    call.ArgAt<string>(1),
                    call.ArgAt<IReadOnlyList<WorkItemPatchOperation>>(2)));
                return Task.FromResult(new TfsWorkItem { Id = nextId++ });
            });

        SyncPlan plan = CreatePlan(
            Item("a", links: [Link(Related, targetLocalId: "b", comment: "same goal")]),
            Item("b"));

        await new SyncExecutor(client, BaseUrl)
            .ExecuteAsync(plan, TestContext.Current.CancellationToken);

        RelationComments(creates[1].Operations).ShouldBe(["same goal"]);
    }

    private static SyncPlan CreatePlan(params ResolvedWorkItem[] items)
    {
        Result<SyncPlan> result = SyncPlanner.Create(items, "P", Canonicalizer);
        result.IsSuccess.ShouldBeTrue();
        return result.Value;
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

            string path = relation.Url.AbsolutePath.TrimEnd('/');
            int separator = path.LastIndexOf('/');
            int id = separator >= 0 && int.TryParse(path.AsSpan(separator + 1), out int parsed) ? parsed : 0;
            relations.Add(new RelationCall(relation.Rel, id));
        }

        return relations;
    }

    private static List<string?> RelationComments(IReadOnlyList<WorkItemPatchOperation> operations)
    {
        List<string?> comments = [];
        foreach (WorkItemPatchOperation operation in operations)
        {
            if (operation.Path == "/relations/-" && operation.Value is WorkItemRelationReference relation)
            {
                comments.Add(relation.Comment);
            }
        }

        return comments;
    }

    private static ResolvedWorkItem Item(
        string? localId = null,
        int? id = null,
        string? title = null,
        string? parentKey = null,
        IReadOnlyList<WorkItemLink>? links = null,
        IReadOnlyList<string>? linkTypes = null) =>
        new()
        {
            Id = BuildId(localId, id),
            Project = "P",
            Spec = new WorkItemSpec
            {
                WorkItemType = "Task",
                Title = title ?? localId,
            },
            Parent = parentKey is null ? null : new LinkTarget { LocalId = parentKey },
            Links = links ?? [],
            DeclaredLinkTypes = linkTypes?.ToFrozenSet(StringComparer.OrdinalIgnoreCase) ?? FrozenSet<string>.Empty,
        };

    private static WorkItemId BuildId(string? localId, int? id)
    {
        if (id is { } tfsId)
        {
            return WorkItemId.FromTfsId(tfsId);
        }

        return localId is { } local ? WorkItemId.FromLocalId(local) : WorkItemId.None;
    }

    private static WorkItemLink Link(
        string relationType,
        string? targetLocalId = null,
        int? targetId = null,
        string? comment = null) =>
        new()
        {
            RelationType = relationType,
            TargetLocalId = targetLocalId,
            TargetId = targetId,
            Comment = comment,
        };

    private sealed record CreateCall(
        string Project,
        string Type,
        IReadOnlyList<WorkItemPatchOperation> Operations);

    private sealed record UpdateCall(int Id, IReadOnlyList<WorkItemPatchOperation> Operations);

    private sealed record RelationCall(string RelationType, int TargetId);
}
