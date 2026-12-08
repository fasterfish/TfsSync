using System.Net;
using System.Text.RegularExpressions;
using TfsSync.Core.Application.Api;
using TfsSync.Core.Application.Html;
using TfsSync.Core.Application.Sync;
using TfsSync.Core.Domain;
using TfsSync.Core.Infrastructure.Markdown;
using TfsSync.Core.Tests.TestSupport;

namespace TfsSync.Core.Tests.Application;

public sealed partial class SyncExecutorTests
{
    private static readonly Uri BaseUrl = new("https://dev.azure.com/org/");
    private static readonly MarkdownCanonicalizer Canonicalizer =
        new(new HtmlTransformer());

    [Fact]
    public async Task ExecuteAsync_ThreeLevelHierarchy_CreatesParentFirstAndLinksChildren()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        int nextId = 100;
        List<CreateCall> creates = [];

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
            Item("epic", type: "Epic", title: "Epic"),
            Item("feature", type: "Feature", title: "Feature", parentKey: "epic"),
            Item("task", type: "Task", title: "Task", parentKey: "feature"));

        SyncExecutor executor = new SyncExecutor(client, BaseUrl);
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
        ITfsClient client = Substitute.For<ITfsClient>();
        client.GetWorkItemAsync(10, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TfsWorkItem { Id = 10, Rev = 1 }));
        client.UpdateWorkItemAsync(
                Arg.Any<int>(),
                Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
                Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(new TfsWorkItem { Id = call.ArgAt<int>(0), Rev = 2 }));
        client.CreateWorkItemAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TfsWorkItem { Id = 11 }));

        SyncPlan plan = CreatePlan(
            Item(id: 10, title: "Updated parent"),
            Item("child", type: "Task", title: "New child", parentId: 10));

        SyncExecutor executor = new SyncExecutor(client, BaseUrl);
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
                    && operation.Kind == PatchOperationKind.Add)),
            Arg.Any<CancellationToken>());
        await client.Received(1).CreateWorkItemAsync(
            "P",
            "Task",
            Arg.Is<IReadOnlyList<WorkItemPatchOperation>>(operations => ParentLinkId(operations) == 10),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_CreateWithExternalParentId_LinksDirectly()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        List<CreateCall> creates = [];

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
                return Task.FromResult(new TfsWorkItem { Id = 300 });
            });

        SyncPlan plan = CreatePlan(Item("child", type: "Task", title: "Child", parentId: 42));
        SyncExecutionResult result = await new SyncExecutor(client, BaseUrl)
            .ExecuteAsync(plan, TestContext.Current.CancellationToken);

        creates.ShouldHaveSingleItem();
        ParentLinkId(creates[0].Operations).ShouldBe(42);
        result.Items.ShouldHaveSingleItem().Outcome.ShouldBe(SyncItemOutcome.Created);
        result.Items[0].Message.ShouldBe("Task, linked to #42");
    }

    [Fact]
    public async Task ExecuteAsync_UpdateWithExternalParentId_AddsLink()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        Dictionary<int, IReadOnlyList<WorkItemPatchOperation>> updates = new Dictionary<int, IReadOnlyList<WorkItemPatchOperation>>();

        client.GetWorkItemAsync(6, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TfsWorkItem
            {
                Id = 6,
                Rev = 1,
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    [WorkItemFields.Title] = "Child",
                },
            }));
        client.UpdateWorkItemAsync(
                Arg.Any<int>(),
                Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
                Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                updates[call.ArgAt<int>(0)] = (IReadOnlyList<WorkItemPatchOperation>)call[1];
                return Task.FromResult(new TfsWorkItem { Id = call.ArgAt<int>(0), Rev = 2 });
            });

        SyncPlan plan = CreatePlan(Item(id: 6, title: "Child", parentId: 42));
        SyncExecutionResult result = await new SyncExecutor(client, BaseUrl)
            .ExecuteAsync(plan, TestContext.Current.CancellationToken);

        result.Items[0].Outcome.ShouldBe(SyncItemOutcome.Updated);
        ParentLinkId(updates[6]).ShouldBe(42);
        result.Items[0].Message.ShouldBe("rev 1 -> 2: parent link added");
    }

    [Fact]
    public async Task ExecuteAsync_UpdateChildWithExistingExternalParent_DoesNotAddDuplicateLink()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        Dictionary<int, IReadOnlyList<WorkItemPatchOperation>> updates = new Dictionary<int, IReadOnlyList<WorkItemPatchOperation>>();

        client.GetWorkItemAsync(6, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TfsWorkItem
            {
                Id = 6,
                Relations =
                [
                    new TfsWorkItemRelation
                    {
                        Rel = WorkItemFields.ParentRelation,
                        Url = new Uri("https://dev.azure.com/org/_apis/wit/workItems/42"),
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

        SyncPlan plan = CreatePlan(Item(id: 6, parentId: 42));
        SyncExecutionResult result = await new SyncExecutor(client, BaseUrl)
            .ExecuteAsync(plan, TestContext.Current.CancellationToken);

        result.Items[0].Outcome.ShouldBe(SyncItemOutcome.Unchanged);
        updates.ShouldBeEmpty();
        await client.Received(1).GetWorkItemAsync(6, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_UpdateChildWithExistingParent_DoesNotAddDuplicateLink()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        Dictionary<int, IReadOnlyList<WorkItemPatchOperation>> updates = new Dictionary<int, IReadOnlyList<WorkItemPatchOperation>>();

        client.GetWorkItemAsync(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(new TfsWorkItem { Id = call.ArgAt<int>(0), Rev = 1 }));
        client.GetWorkItemAsync(6, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TfsWorkItem
            {
                Id = 6,
                Rev = 1,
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
                return Task.FromResult(new TfsWorkItem { Id = call.ArgAt<int>(0), Rev = 2 });
            });

        SyncPlan plan = CreatePlan(
            Item(id: 5, title: "Parent"),
            Item(id: 6, title: "Child", parentId: 5));

        SyncExecutionResult result = await new SyncExecutor(client, BaseUrl)
            .ExecuteAsync(plan, TestContext.Current.CancellationToken);

        result.Items[1].Outcome.ShouldBe(SyncItemOutcome.Updated);
        updates[6].ShouldNotContain(static operation => operation.Path == "/relations/-");
        await client.Received(1).GetWorkItemAsync(6, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_UpdateChildWithMissingParent_AddsLink()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        Dictionary<int, IReadOnlyList<WorkItemPatchOperation>> updates = new Dictionary<int, IReadOnlyList<WorkItemPatchOperation>>();

        client.GetWorkItemAsync(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(new TfsWorkItem { Id = call.ArgAt<int>(0), Rev = 1 }));
        client.GetWorkItemAsync(6, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TfsWorkItem
            {
                Id = 6,
                Rev = 1,
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    [WorkItemFields.Title] = "Child",
                },
            }));
        client.UpdateWorkItemAsync(
                Arg.Any<int>(),
                Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
                Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                updates[call.ArgAt<int>(0)] = (IReadOnlyList<WorkItemPatchOperation>)call[1];
                return Task.FromResult(new TfsWorkItem { Id = call.ArgAt<int>(0), Rev = 2 });
            });

        SyncPlan plan = CreatePlan(
            Item(id: 5, title: "Parent"),
            Item(id: 6, title: "Child", parentId: 5));

        SyncExecutionResult result = await new SyncExecutor(client, BaseUrl)
            .ExecuteAsync(plan, TestContext.Current.CancellationToken);

        result.Items[1].Outcome.ShouldBe(SyncItemOutcome.Updated);
        ParentLinkId(updates[6]).ShouldBe(5);
        result.Items[1].Message.ShouldBe("rev 1 -> 2: parent link added");
    }

    [Fact]
    public async Task ExecuteAsync_FailedBranch_SkipsChildrenAndContinuesSiblings()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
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

        SyncPlan plan = CreatePlan(
            Item("a", type: "Task", title: "A"),
            Item("a-child", type: "Task", title: "A child", parentKey: "a"),
            Item("b", type: "Task", title: "B"));

        SyncExecutionResult result = await new SyncExecutor(client, BaseUrl)
            .ExecuteAsync(plan, TestContext.Current.CancellationToken);

        result.Items.Select(static item => item.Reference).ShouldBe(["a", "a-child", "b"]);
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
        ITfsClient client = Substitute.For<ITfsClient>();
        SyncPlan plan = CreatePlan(Item(id: 3));

        SyncExecutionResult result = await new SyncExecutor(client, BaseUrl)
            .ExecuteAsync(plan, TestContext.Current.CancellationToken);

        result.Items.ShouldHaveSingleItem().Outcome.ShouldBe(SyncItemOutcome.Unchanged);
        result.Items[0].Message.ShouldBe("No changes");
        client.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task ExecuteAsync_UpdateWithMatchingFields_ReturnsUnchangedWithoutPatch()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        client.GetWorkItemAsync(3, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TfsWorkItem
            {
                Id = 3,
                Rev = 1,
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    [WorkItemFields.Title] = "Same",
                },
            }));

        SyncPlan plan = CreatePlan(Item(id: 3, title: "Same"));
        SyncExecutionResult result = await new SyncExecutor(client, BaseUrl)
            .ExecuteAsync(plan, TestContext.Current.CancellationToken);

        result.Items.ShouldHaveSingleItem().Outcome.ShouldBe(SyncItemOutcome.Unchanged);
        result.Items[0].Message.ShouldBe("Up to date (rev 1)");
        await client.DidNotReceive().UpdateWorkItemAsync(
            Arg.Any<int>(),
            Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_UpdateWithReorderedTags_ReturnsUnchangedWithoutPatch()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        client.GetWorkItemAsync(3, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TfsWorkItem
            {
                Id = 3,
                Rev = 1,
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    [WorkItemFields.Tags] = "B; A",
                },
            }));

        SyncPlan plan = CreatePlan(Item(id: 3, tags: ["a", "b"]));
        SyncExecutionResult result = await new SyncExecutor(client, BaseUrl)
            .ExecuteAsync(plan, TestContext.Current.CancellationToken);

        result.Items.ShouldHaveSingleItem().Outcome.ShouldBe(SyncItemOutcome.Unchanged);
        await client.DidNotReceive().UpdateWorkItemAsync(
            Arg.Any<int>(),
            Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_UpdateWithEquivalentNumbers_ReturnsUnchangedWithoutPatch()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        client.GetWorkItemAsync(3, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TfsWorkItem
            {
                Id = 3,
                Rev = 1,
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["Microsoft.VSTS.Common.Priority"] = "3.0",
                },
            }));

        SyncPlan plan = CreatePlan(Item(id: 3, fields: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Microsoft.VSTS.Common.Priority"] = "3",
        }));
        SyncExecutionResult result = await new SyncExecutor(client, BaseUrl)
            .ExecuteAsync(plan, TestContext.Current.CancellationToken);

        result.Items.ShouldHaveSingleItem().Outcome.ShouldBe(SyncItemOutcome.Unchanged);
        await client.DidNotReceive().UpdateWorkItemAsync(
            Arg.Any<int>(),
            Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("plain")]
    [InlineData("default")]
    [InlineData("inline-styled")]
    public async Task ExecuteAsync_UpdateWithTfsNormalizedDescription_ReturnsUnchanged(string htmlProfile)
    {
        const string Markdown =
            "# Overview\n\nIntro paragraph.\n\n| Key | Value |\n| --- | --- |\n| Alpha | One |\n\n```csharp\nvar x = 1;\n```";
        HtmlStyleProfile profile = HtmlStyleProfileParser.ParseOrDefault(htmlProfile);
        string desired = Canonicalizer.Canonicalize(Markdown, profile);
        string current = TfsNormalize(desired);

        ITfsClient client = Substitute.For<ITfsClient>();
        client.GetWorkItemAsync(3, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TfsWorkItem
            {
                Id = 3,
                Rev = 1,
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    [WorkItemFields.Description] = current,
                },
            }));

        SyncPlan plan = CreatePlan(Item(id: 3, description: Markdown, htmlProfile: htmlProfile));
        SyncExecutionResult result = await new SyncExecutor(client, BaseUrl)
            .ExecuteAsync(plan, TestContext.Current.CancellationToken);

        result.Items.ShouldHaveSingleItem().Outcome.ShouldBe(SyncItemOutcome.Unchanged);
        await client.DidNotReceive().UpdateWorkItemAsync(
            Arg.Any<int>(),
            Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("Intro paragraph.", "Intro paragraph changed.")]
    [InlineData("Alpha", "Alpha changed")]
    [InlineData("var x = 1;", "var x = 2;")]
    public async Task ExecuteAsync_UpdateWithRealDescriptionChange_ReturnsUpdated(string original, string replacement)
    {
        const string Markdown =
            "# Overview\n\nIntro paragraph.\n\n| Key | Value |\n| --- | --- |\n| Alpha | One |\n\n```csharp\nvar x = 1;\n```";
        string desired = Canonicalizer.Canonicalize(Markdown, HtmlStyleProfile.Default);
        string current = TfsNormalize(desired);
        current.Contains(original, StringComparison.Ordinal).ShouldBeTrue();
        current = current.Replace(original, replacement, StringComparison.Ordinal);

        ITfsClient client = Substitute.For<ITfsClient>();
        client.GetWorkItemAsync(3, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TfsWorkItem
            {
                Id = 3,
                Rev = 1,
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    [WorkItemFields.Description] = current,
                },
            }));
        client.UpdateWorkItemAsync(
                Arg.Any<int>(),
                Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TfsWorkItem { Id = 3, Rev = 2 }));

        SyncPlan plan = CreatePlan(Item(id: 3, description: Markdown));
        SyncExecutionResult result = await new SyncExecutor(client, BaseUrl)
            .ExecuteAsync(plan, TestContext.Current.CancellationToken);

        result.Items.ShouldHaveSingleItem().Outcome.ShouldBe(SyncItemOutcome.Updated);
        await client.Received(1).UpdateWorkItemAsync(
            3,
            Arg.Is<IReadOnlyList<WorkItemPatchOperation>>(operations =>
                operations.Any(static operation => operation.Path == "/fields/System.Description")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_UpdateWithPartialFieldChange_SendsOnlyChangedFields()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        List<IReadOnlyList<WorkItemPatchOperation>> updates = [];

        client.GetWorkItemAsync(3, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TfsWorkItem
            {
                Id = 3,
                Rev = 1,
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    [WorkItemFields.Title] = "Old",
                    [WorkItemFields.Tags] = "A; B",
                },
            }));
        client.UpdateWorkItemAsync(
                Arg.Any<int>(),
                Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
                Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                updates.Add((IReadOnlyList<WorkItemPatchOperation>)call[1]);
                return Task.FromResult(new TfsWorkItem { Id = 3, Rev = 2 });
            });

        SyncPlan plan = CreatePlan(Item(id: 3, title: "New", tags: ["a", "b"]));
        SyncExecutionResult result = await new SyncExecutor(client, BaseUrl)
            .ExecuteAsync(plan, TestContext.Current.CancellationToken);

        result.Items.ShouldHaveSingleItem().Outcome.ShouldBe(SyncItemOutcome.Updated);
        updates.ShouldHaveSingleItem().ShouldHaveSingleItem().Path.ShouldBe("/fields/System.Title");
    }

    [Fact]
    public async Task ExecuteAsync_UpdateWhenServerRevisionDoesNotChange_ReturnsUnchanged()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        client.GetWorkItemAsync(3, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TfsWorkItem
            {
                Id = 3,
                Rev = 5,
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    [WorkItemFields.Title] = "Old",
                },
            }));
        client.UpdateWorkItemAsync(
                Arg.Any<int>(),
                Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TfsWorkItem { Id = 3, Rev = 5 }));

        SyncPlan plan = CreatePlan(Item(id: 3, title: "New"));
        SyncExecutionResult result = await new SyncExecutor(client, BaseUrl)
            .ExecuteAsync(plan, TestContext.Current.CancellationToken);

        result.Items.ShouldHaveSingleItem().Outcome.ShouldBe(SyncItemOutcome.Unchanged);
        result.Items[0].Message.ShouldBe("Up to date (rev 5, no-op)");
        await client.Received(1).UpdateWorkItemAsync(
            3,
            Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_Create_ReportsTypeRevisionAndParentInDetails()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        int nextId = 100;
        client.CreateWorkItemAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
                Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(new TfsWorkItem { Id = nextId++, Rev = 1 }));

        SyncPlan plan = CreatePlan(
            Item("parent", type: "Feature", title: "Parent"),
            Item("child", type: "Task", title: "Child", parentKey: "parent"));

        SyncExecutionResult result = await new SyncExecutor(client, BaseUrl)
            .ExecuteAsync(plan, TestContext.Current.CancellationToken);

        result.Items[0].Message.ShouldBe("Feature (rev 1)");
        result.Items[1].Message.ShouldBe("Task (rev 1), linked to parent 'parent'");
    }

    [Fact]
    public async Task ExecuteAsync_CreateWithoutRevision_OmitsRevisionFromDetails()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        client.CreateWorkItemAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TfsWorkItem { Id = 77 }));

        SyncExecutionResult result = await new SyncExecutor(client, BaseUrl)
            .ExecuteAsync(CreatePlan(Item("root", type: "Task", title: "Root")), TestContext.Current.CancellationToken);

        result.Items.ShouldHaveSingleItem().Message.ShouldBe("Task");
    }

    [Fact]
    public async Task ExecuteAsync_Update_ReportsRevisionAndShortFieldNames()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        client.GetWorkItemAsync(3, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TfsWorkItem
            {
                Id = 3,
                Rev = 4,
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    [WorkItemFields.Title] = "Old",
                    ["Microsoft.VSTS.Common.Priority"] = "3",
                },
            }));
        client.UpdateWorkItemAsync(
                Arg.Any<int>(),
                Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TfsWorkItem { Id = 3, Rev = 5 }));

        SyncPlan plan = CreatePlan(Item(
            id: 3,
            title: "New",
            fields: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Microsoft.VSTS.Common.Priority"] = "2",
            }));

        SyncExecutionResult result = await new SyncExecutor(client, BaseUrl)
            .ExecuteAsync(plan, TestContext.Current.CancellationToken);

        result.Items.ShouldHaveSingleItem().Message.ShouldBe("rev 4 -> 5: Title, Priority");
    }

    [Fact]
    public async Task ExecuteAsync_UpdateWithManyFields_ListsFirstThreeAndRemainder()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        client.GetWorkItemAsync(3, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TfsWorkItem
            {
                Id = 3,
                Rev = 1,
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["Custom.A"] = "0",
                    ["Custom.B"] = "0",
                    ["Custom.C"] = "0",
                    ["Custom.D"] = "0",
                },
            }));
        client.UpdateWorkItemAsync(
                Arg.Any<int>(),
                Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TfsWorkItem { Id = 3, Rev = 2 }));

        SyncPlan plan = CreatePlan(Item(
            id: 3,
            fields: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Custom.A"] = "1",
                ["Custom.B"] = "1",
                ["Custom.C"] = "1",
                ["Custom.D"] = "1",
            }));

        SyncExecutionResult result = await new SyncExecutor(client, BaseUrl)
            .ExecuteAsync(plan, TestContext.Current.CancellationToken);

        result.Items.ShouldHaveSingleItem().Message.ShouldBe("rev 1 -> 2: A, B, C, +1 more");
    }

    [Fact]
    public async Task ExecuteAsync_WithLogger_WritesProgressDiffAndOutcomes()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        client.GetWorkItemAsync(3, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TfsWorkItem
            {
                Id = 3,
                Rev = 1,
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    [WorkItemFields.Title] = "Old",
                },
            }));
        client.UpdateWorkItemAsync(
                Arg.Any<int>(),
                Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TfsWorkItem { Id = 3, Rev = 2 }));
        client.CreateWorkItemAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TfsWorkItem { Id = 100, Rev = 1 }));

        SyncPlan plan = CreatePlan(
            Item(id: 3, title: "New"),
            Item("feat", type: "Feature", title: "Feature"));

        RecordingDiagnosticLogger logger = new();
        await new SyncExecutor(client, BaseUrl, logger)
            .ExecuteAsync(plan, TestContext.Current.CancellationToken);

        logger.Entries.ShouldAllBe(static entry => entry.Stage == "sync");
        logger.Entries.ShouldContain(static entry =>
            entry.Message == "[1/2] #3: UPDATE #3 — fetching current state");
        logger.Entries.ShouldContain(static entry =>
            entry.Message == "[1/2] #3: diff -> 1 field(s) changed [System.Title], parent link needed: false");
        logger.Entries.ShouldContain(static entry =>
            entry.Message == "[1/2] #3: UPDATED #3 — rev 1 -> 2: Title");
        logger.Entries.ShouldContain(static entry => entry.Message == "[2/2] feat: CREATE Feature in P");
        logger.Entries.ShouldContain(static entry =>
            entry.Message == "[2/2] feat: CREATED #100 — Feature (rev 1)");
    }

    [Fact]
    public async Task ExecuteAsync_WhenCancelled_PropagatesCancellation()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        using CancellationTokenSource source = new CancellationTokenSource();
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

    private static SyncPlan CreatePlan(params ResolvedWorkItem[] items)
    {
        Result<SyncPlan> result = SyncPlanner.Create(items, "P", Canonicalizer);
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
        string? localId = null,
        int? id = null,
        string? type = "Task",
        string? title = null,
        string? parentKey = null,
        int? parentId = null,
        IReadOnlyList<string>? tags = null,
        IReadOnlyDictionary<string, string>? fields = null,
        string? description = null,
        string? htmlProfile = null) =>
        new()
        {
            Id = BuildId(localId, id),
            Project = "P",
            Spec = new WorkItemSpec
            {
                WorkItemType = type,
                Title = title,
                Tags = tags ?? [],
                Fields = fields ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
                Description = description,
                HtmlProfile = htmlProfile,
            },
            Parent = ParentLink(parentKey, parentId),
        };

    private static WorkItemId BuildId(string? localId, int? id)
    {
        if (id is { } tfsId)
        {
            return WorkItemId.FromTfsId(tfsId);
        }

        return localId is { } local ? WorkItemId.FromLocalId(local) : WorkItemId.None;
    }

    private static LinkTarget? ParentLink(string? parentKey, int? parentId)
    {
        if (parentKey is { } localId)
        {
            return new LinkTarget { LocalId = localId };
        }

        return parentId is { } externalId ? new LinkTarget { Id = externalId } : null;
    }

    private static string TfsNormalize(string html)
    {
        string normalized = SimpleAttributeRegex().Replace(
            html,
            static match => $"{match.Groups["name"].Value}={match.Groups["value"].Value}");
        normalized = ClosingTagRegex().Replace(
            normalized,
            static match => $" </{match.Groups["name"].Value}>");
        return $"  {normalized.Replace("\n", "\r\n", StringComparison.Ordinal)}\r\n  ";
    }

    [GeneratedRegex(@"(?<=\s)(?<name>class|id)=""(?<value>[^""\s]+)""", RegexOptions.None, 1000)]
    private static partial Regex SimpleAttributeRegex();

    [GeneratedRegex(@"</(?<name>h[1-6]|td|th|p)>", RegexOptions.None, 1000)]
    private static partial Regex ClosingTagRegex();

    private sealed record CreateCall(
        string Project,
        string Type,
        IReadOnlyList<WorkItemPatchOperation> Operations);
}
