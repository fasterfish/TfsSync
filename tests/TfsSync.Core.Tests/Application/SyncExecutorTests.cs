using System.Net;
using TfsSync.Core.Application.Api;
using TfsSync.Core.Application.Html;
using TfsSync.Core.Application.Sync;
using TfsSync.Core.Domain;
using TfsSync.Core.Infrastructure.Markdown;

namespace TfsSync.Core.Tests.Application;

public sealed class SyncExecutorTests
{
    private static readonly Uri BaseUrl = new("https://dev.azure.com/org/");
    private static readonly IDescriptionCanonicalizer Canonicalizer =
        new MarkdownCanonicalizer(new HtmlTransformer());

    [Fact]
    public async Task ExecuteAsync_ThreeLevelTree_CreatesParentFirstAndLinksChildren()
    {
        var client = Substitute.For<ITfsClient>();
        int nextId = 100;
        var creates = new List<CreateCall>();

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
            Item(
                "epic",
                type: "Epic",
                title: "Epic",
                children:
                [
                    Item(
                        "feature",
                        type: "Feature",
                        title: "Feature",
                        children: [Item("task", type: "Task", title: "Task")]),
                ]));

        var executor = new SyncExecutor(client, BaseUrl);
        SyncExecutionResult result = await executor.ExecuteAsync(plan, TestContext.Current.CancellationToken);

        creates.Count.ShouldBe(3);
        creates[0].Project.ShouldBe("P");
        creates[0].Type.ShouldBe("Epic");
        ParentLinkId(creates[0].Operations).ShouldBeNull();
        ParentLinkId(creates[1].Operations).ShouldBe(100);
        ParentLinkId(creates[2].Operations).ShouldBe(101);

        result.Items.Select(static item => item.Outcome).ShouldBe(
        [
            SyncItemOutcome.Created,
            SyncItemOutcome.Created,
            SyncItemOutcome.Created,
        ]);
        result.Items.Select(static item => item.Id).ShouldBe([100, 101, 102]);
        result.CreatedCount.ShouldBe(3);
        result.HasFailures.ShouldBeFalse();
    }

    [Fact]
    public async Task ExecuteAsync_UpdateWithChild_UpdatesParentThenCreatesLinkedChild()
    {
        var client = Substitute.For<ITfsClient>();
        client.UpdateWorkItemAsync(
                Arg.Any<int>(),
                Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
                Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(new TfsWorkItem { Id = call.ArgAt<int>(0) }));
        client.CreateWorkItemAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TfsWorkItem { Id = 11 }));

        ResolvedWorkItem parent = Item("parent", id: 10, title: "Updated parent") with
        {
            Children = [Item("child", type: "Task", title: "New child")],
        };

        SyncPlan plan = CreatePlan(parent);
        var executor = new SyncExecutor(client, BaseUrl);
        SyncExecutionResult result = await executor.ExecuteAsync(plan, TestContext.Current.CancellationToken);

        result.Items[0].Outcome.ShouldBe(SyncItemOutcome.Updated);
        result.Items[0].Id.ShouldBe(10);
        result.Items[1].Outcome.ShouldBe(SyncItemOutcome.Created);
        result.Items[1].Id.ShouldBe(11);

        await client.Received(1).UpdateWorkItemAsync(
            10,
            Arg.Is<IReadOnlyList<WorkItemPatchOperation>>(operations =>
                operations.Any(static operation =>
                    operation.Path == "/fields/System.Title"
                    && operation.Kind == PatchOperationKind.Replace)),
            Arg.Any<CancellationToken>());
        await client.Received(1).CreateWorkItemAsync(
            "P",
            "Task",
            Arg.Is<IReadOnlyList<WorkItemPatchOperation>>(operations => ParentLinkId(operations) == 10),
            Arg.Any<CancellationToken>());
        await client.DidNotReceive().GetWorkItemAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_UpdateChildWithExistingParent_DoesNotAddDuplicateLink()
    {
        var client = Substitute.For<ITfsClient>();
        var updates = new Dictionary<int, IReadOnlyList<WorkItemPatchOperation>>();

        client.GetWorkItemAsync(6, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TfsWorkItem
            {
                Id = 6,
                Relations =
                [
                    new TfsWorkItemRelation
                    {
                        Rel = WorkItemFields.ParentRelation,
                        Url = new Uri("https://dev.azure.com/org/_apis/wit/workItems/5"),
                    },
                ],
            }));
        client.UpdateWorkItemAsync(
                Arg.Any<int>(),
                Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
                Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                updates[call.ArgAt<int>(0)] = (IReadOnlyList<WorkItemPatchOperation>)call[1];
                return Task.FromResult(new TfsWorkItem { Id = call.ArgAt<int>(0) });
            });

        ResolvedWorkItem parent = Item("parent", id: 5, title: "Parent") with
        {
            Children = [Item("child", id: 6, title: "Child")],
        };

        SyncExecutionResult result = await new SyncExecutor(client, BaseUrl).ExecuteAsync(CreatePlan(parent), TestContext.Current.CancellationToken);

        result.Items[1].Outcome.ShouldBe(SyncItemOutcome.Updated);
        updates[6].ShouldNotContain(static operation => operation.Path == "/relations/-");
        await client.Received(1).GetWorkItemAsync(6, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_UpdateChildWithMissingParent_AddsLink()
    {
        var client = Substitute.For<ITfsClient>();
        var updates = new Dictionary<int, IReadOnlyList<WorkItemPatchOperation>>();

        client.GetWorkItemAsync(6, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TfsWorkItem { Id = 6 }));
        client.UpdateWorkItemAsync(
                Arg.Any<int>(),
                Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
                Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                updates[call.ArgAt<int>(0)] = (IReadOnlyList<WorkItemPatchOperation>)call[1];
                return Task.FromResult(new TfsWorkItem { Id = call.ArgAt<int>(0) });
            });

        ResolvedWorkItem parent = Item("parent", id: 5, title: "Parent") with
        {
            Children = [Item("child", id: 6, title: "Child")],
        };

        SyncExecutionResult result = await new SyncExecutor(client, BaseUrl).ExecuteAsync(CreatePlan(parent), TestContext.Current.CancellationToken);

        result.Items[1].Outcome.ShouldBe(SyncItemOutcome.Updated);
        ParentLinkId(updates[6]).ShouldBe(5);
        result.Items[1].Message.ShouldBe("Parent link added.");
    }

    [Fact]
    public async Task ExecuteAsync_FailedBranch_SkipsChildrenAndContinuesSiblings()
    {
        var client = Substitute.For<ITfsClient>();
        int calls = 0;

        client.CreateWorkItemAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
                Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                calls++;
                return calls == 1
                    ? throw new TfsApiException("boom", HttpStatusCode.BadRequest, responseBody: null)
                    : Task.FromResult(new TfsWorkItem { Id = 200 });
            });

        ResolvedWorkItem failing = Item("a", type: "Task", title: "A") with
        {
            Children = [Item("a-child", type: "Task", title: "A child")],
        };

        SyncPlan plan = CreatePlan(failing, Item("b", type: "Task", title: "B"));
        SyncExecutionResult result = await new SyncExecutor(client, BaseUrl).ExecuteAsync(plan, TestContext.Current.CancellationToken);

        result.Items.Select(static item => item.Key).ShouldBe(["a", "a-child", "b"]);
        result.Items.Select(static item => item.Outcome).ShouldBe(
        [
            SyncItemOutcome.Failed,
            SyncItemOutcome.Skipped,
            SyncItemOutcome.Created,
        ]);
        result.Items[2].Id.ShouldBe(200);
        result.FailedCount.ShouldBe(1);
        result.SkippedCount.ShouldBe(1);
        result.CreatedCount.ShouldBe(1);

        await client.Received(2).CreateWorkItemAsync(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_UpdateWithoutChanges_DoesNotSendRequests()
    {
        var client = Substitute.For<ITfsClient>();
        SyncPlan plan = CreatePlan(Item("root", id: 3));

        SyncExecutionResult result = await new SyncExecutor(client, BaseUrl).ExecuteAsync(plan, TestContext.Current.CancellationToken);

        result.Items.ShouldHaveSingleItem().Outcome.ShouldBe(SyncItemOutcome.Unchanged);
        client.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task ExecuteAsync_WhenCancelled_PropagatesCancellation()
    {
        var client = Substitute.For<ITfsClient>();
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        client.CreateWorkItemAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
                Arg.Any<CancellationToken>())
            .Returns<Task<TfsWorkItem>>(_ => Task.FromCanceled<TfsWorkItem>(source.Token));

        SyncPlan plan = CreatePlan(Item("root", type: "Task", title: "Root"));

        await Should.ThrowAsync<OperationCanceledException>(
            () => new SyncExecutor(client, BaseUrl).ExecuteAsync(plan, source.Token));
    }

    private static SyncPlan CreatePlan(params ResolvedWorkItem[] roots)
    {
        Result<SyncPlan> result = SyncPlanner.Create(roots, "P", Canonicalizer);
        result.IsSuccess.ShouldBeTrue();
        return result.Value;
    }

    private static int? ParentLinkId(IReadOnlyList<WorkItemPatchOperation> operations)
    {
        foreach (WorkItemPatchOperation operation in operations)
        {
            if (operation.Path == "/relations/-"
                && operation.Value is WorkItemRelationReference relation)
            {
                string path = relation.Url.AbsolutePath.TrimEnd('/');
                int separator = path.LastIndexOf('/');
                if (separator >= 0 && int.TryParse(path.AsSpan(separator + 1), out int id))
                {
                    return id;
                }
            }
        }

        return null;
    }

    private static ResolvedWorkItem Item(
        string key,
        int? id = null,
        string? type = "Task",
        string? title = null,
        IReadOnlyList<ResolvedWorkItem>? children = null) =>
        new()
        {
            Key = key,
            Project = "P",
            Id = id,
            Spec = new WorkItemSpec
            {
                WorkItemType = type,
                Title = title,
            },
            Children = children ?? [],
        };

    private sealed record CreateCall(
        string Project,
        string Type,
        IReadOnlyList<WorkItemPatchOperation> Operations);
}
