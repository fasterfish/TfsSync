using System.Collections.Frozen;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using TfsSync.Core.Application.Api;
using TfsSync.Core.Application.Html;
using TfsSync.Core.Application.Sync;
using TfsSync.Core.Domain;
using TfsSync.Core.Infrastructure.Markdown;
using TfsSync.Core.Tests.TestSupport;

namespace TfsSync.Core.Tests.Application;

public sealed class OnlinePlanEvaluatorTests
{
    private const string Related = "System.LinkTypes.Related";
    private const string Priority = "Microsoft.VSTS.Common.Priority";
    private const string AssignedTo = "System.AssignedTo";

    private static readonly IDescriptionCanonicalizer Canonicalizer =
        new MarkdownCanonicalizer(new HtmlTransformer());

    [Fact]
    public async Task EvaluateAsync_Create_ReportsFieldsTagsParentAndLinksWithoutWriting()
    {
        ITfsClient client = Substitute.For<ITfsClient>();

        OnlinePlanEvaluation evaluation = await EvaluateAsync(
            client,
            Item("parent", title: "Parent"),
            Item(
                "child",
                title: "Child",
                tags: ["a"],
                tagsDeclared: true,
                parentLocalId: "parent",
                links: [Link(Related, targetId: 99)],
                linkTypes: [Related]));

        evaluation.CreateCount.ShouldBe(2);
        evaluation.HasErrors.ShouldBeFalse();

        OnlinePlanItem child = evaluation.Items[1];
        child.Action.ShouldBe(OnlinePlanAction.Create);
        child.CurrentRev.ShouldBeNull();
        child.ChangedFields.ShouldBe([WorkItemFields.Title, WorkItemFields.Tags]);
        child.ParentDiff.ShouldBe(new OnlineParentDiff(null, null, "parent", Detached: false));
        child.LinkChanges.ShouldBe([new OnlineLinkChange(Related, OnlineLinkChangeKind.Add, "#99")]);

        await client.DidNotReceive().CreateWorkItemAsync(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
            Arg.Any<CancellationToken>());
        await client.DidNotReceive().UpdateWorkItemAsync(
            Arg.Any<int>(),
            Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EvaluateAsync_Create_ReportsFieldChangesWithoutCurrentValues()
    {
        ITfsClient client = Substitute.For<ITfsClient>();

        OnlinePlanEvaluation evaluation = await EvaluateAsync(
            client,
            Item("child", title: "Child", tags: ["a", "b"], tagsDeclared: true));

        OnlinePlanItem item = evaluation.Items.ShouldHaveSingleItem();
        item.Action.ShouldBe(OnlinePlanAction.Create);
        item.FieldChanges.ShouldBe(
        [
            new OnlineFieldChange(WorkItemFields.Title, CurrentValue: null, DesiredValue: "Child"),
            new OnlineFieldChange(WorkItemFields.Tags, CurrentValue: null, DesiredValue: "a; b"),
        ]);
    }

    [Fact]
    public async Task EvaluateAsync_Update_ReportsFieldChangesForScalarAndTags()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        SetupGet(
            client,
            Existing(
                10,
                rev: 3,
                fields: Fields((WorkItemFields.Title, "Old"), (WorkItemFields.Tags, "a"))));

        OnlinePlanEvaluation evaluation = await EvaluateAsync(
            client,
            Item(10, title: "New", tags: ["b"], tagsDeclared: true));

        OnlinePlanItem item = evaluation.Items.ShouldHaveSingleItem();
        item.FieldChanges.ShouldBe(
        [
            new OnlineFieldChange(WorkItemFields.Title, "Old", "New"),
            new OnlineFieldChange(WorkItemFields.Tags, "a", "a; b"),
        ]);
    }

    [Fact]
    public async Task EvaluateAsync_Update_TagsReplaceClear_ReportsEmptyDesiredTags()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        SetupGet(client, Existing(10, fields: Fields((WorkItemFields.Tags, "a; b"))));

        OnlinePlanEvaluation evaluation = await EvaluateAsync(
            client,
            Item(
                10,
                tags: [],
                tagsDeclared: true,
                reconcile: Reconcile(fields: new Dictionary<string, ReconcileMode>(StringComparer.OrdinalIgnoreCase)
                {
                    [WorkItemFields.Tags] = ReconcileMode.Replace,
                })));

        OnlinePlanItem item = evaluation.Items.ShouldHaveSingleItem();
        item.FieldChanges.ShouldBe([new OnlineFieldChange(WorkItemFields.Tags, "a; b", string.Empty)]);
    }

    [Fact]
    public async Task EvaluateAsync_Update_ReportsDescriptionFieldChange()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        SetupGet(client, Existing(10, fields: Fields((WorkItemFields.Description, "<p>Old</p>"))));

        OnlinePlanEvaluation evaluation = await EvaluateAsync(client, Item(10, description: "New"));

        OnlinePlanItem item = evaluation.Items.ShouldHaveSingleItem();
        OnlineFieldChange change = item.FieldChanges.ShouldHaveSingleItem();
        change.Field.ShouldBe(WorkItemFields.Description);
        change.CurrentValue.ShouldBe("<p>Old</p>");
        change.DesiredValue.ShouldNotBeNull();
        change.DesiredValue.ShouldContain("New");
    }

    [Fact]
    public async Task EvaluateAsync_Update_ReportsChangedFieldsAndTags()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        SetupGet(
            client,
            Existing(
                10,
                rev: 3,
                fields: Fields((WorkItemFields.Title, "Old"), (WorkItemFields.Tags, "a"))));

        OnlinePlanEvaluation evaluation = await EvaluateAsync(
            client,
            Item(10, title: "New", tags: ["b"], tagsDeclared: true));

        OnlinePlanItem item = evaluation.Items.ShouldHaveSingleItem();
        item.Action.ShouldBe(OnlinePlanAction.Update);
        item.CurrentRev.ShouldBe(3);
        item.ChangedFields.ShouldBe([WorkItemFields.Title, WorkItemFields.Tags]);
        item.ParentDiff.ShouldBeNull();
        item.LinkChanges.ShouldBeEmpty();

        await client.DidNotReceive().CreateWorkItemAsync(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
            Arg.Any<CancellationToken>());
        await client.DidNotReceive().UpdateWorkItemAsync(
            Arg.Any<int>(),
            Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EvaluateAsync_Update_TagsReplaceClearing_ReportsTags()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        SetupGet(client, Existing(10, fields: Fields((WorkItemFields.Tags, "a; b"))));

        OnlinePlanEvaluation evaluation = await EvaluateAsync(
            client,
            Item(
                10,
                tags: [],
                tagsDeclared: true,
                reconcile: Reconcile(fields: new Dictionary<string, ReconcileMode>(StringComparer.OrdinalIgnoreCase)
                {
                    [WorkItemFields.Tags] = ReconcileMode.Replace,
                })));

        OnlinePlanItem item = evaluation.Items.ShouldHaveSingleItem();
        item.Action.ShouldBe(OnlinePlanAction.Update);
        item.ChangedFields.ShouldBe([WorkItemFields.Tags]);
    }

    [Theory]
    [InlineData(WorkItemFields.Title, "Same", "Same")]
    [InlineData(Priority, "2", "2.0")]
    [InlineData(AssignedTo, @"Ivanov Ivan <DOMAIN\i.ivanov>", "Ivanov Ivan")]
    public async Task EvaluateAsync_Unchanged_WhenFieldIsRedundant(string field, string current, string desired)
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        SetupGet(client, Existing(10, fields: Fields((field, current))));

        ResolvedWorkItem item = string.Equals(field, WorkItemFields.Title, StringComparison.Ordinal)
            ? Item(10, title: desired)
            : Item(10, fields: Fields((field, desired)));

        OnlinePlanEvaluation evaluation = await EvaluateAsync(client, item);

        OnlinePlanItem result = evaluation.Items.ShouldHaveSingleItem();
        result.Action.ShouldBe(OnlinePlanAction.Unchanged);
        result.ChangedFields.ShouldBeEmpty();
        await client.Received(1).GetWorkItemAsync(10, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EvaluateAsync_Unchanged_WhenDescriptionHtmlIsServerNormalized()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        Result<SyncPlan> plan = CreatePlan(Item(10, description: "Text"));
        plan.IsSuccess.ShouldBeTrue();
        string canonical = plan.Value.Items[0].Operations
            .Single(static operation => operation.Path.EndsWith("System.Description", StringComparison.Ordinal))
            .Value.ShouldBeOfType<string>();

        string serverValue = canonical
            .Replace("class=\"tfs-description-content\"", "class=tfs-description-content", StringComparison.Ordinal)
            .Replace("<p>Text</p>", "<p>Text </p>", StringComparison.Ordinal);
        SetupGet(client, Existing(10, fields: Fields((WorkItemFields.Description, serverValue))));

        OnlinePlanEvaluation evaluation = await new OnlinePlanEvaluator(client)
            .EvaluateAsync(plan.Value, TestContext.Current.CancellationToken);

        OnlinePlanItem result = evaluation.Items.ShouldHaveSingleItem();
        result.Action.ShouldBe(OnlinePlanAction.Unchanged);
        result.ChangedFields.ShouldBeEmpty();
    }

    [Fact]
    public async Task EvaluateAsync_Unchanged_WithoutServerCallWhenNothingIsManaged()
    {
        ITfsClient client = Substitute.For<ITfsClient>();

        OnlinePlanEvaluation evaluation = await EvaluateAsync(client, Item(10));

        evaluation.Items.ShouldHaveSingleItem().Action.ShouldBe(OnlinePlanAction.Unchanged);
        await client.DidNotReceive().GetWorkItemAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EvaluateAsync_Unchanged_WhenTagsParentAndLinksAlreadyMatch()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        SetupGet(
            client,
            Existing(
                10,
                fields: Fields((WorkItemFields.Tags, "a; b")),
                relations: [Relation(WorkItemFields.ParentRelation, 5, 0), Relation(Related, 77, 1)]));

        OnlinePlanEvaluation evaluation = await EvaluateAsync(
            client,
            Item(
                10,
                tags: ["a"],
                tagsDeclared: true,
                parentId: 5,
                links: [Link(Related, targetId: 77)],
                linkTypes: [Related]));

        OnlinePlanItem result = evaluation.Items.ShouldHaveSingleItem();
        result.Action.ShouldBe(OnlinePlanAction.Unchanged);
        result.ChangedFields.ShouldBeEmpty();
        result.ParentDiff.ShouldBeNull();
        result.LinkChanges.ShouldBeEmpty();
    }

    [Fact]
    public async Task EvaluateAsync_Update_ReportsParentAttach()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        SetupGet(client, Existing(10));

        OnlinePlanEvaluation evaluation = await EvaluateAsync(client, Item(10, parentId: 20));

        OnlinePlanItem result = evaluation.Items.ShouldHaveSingleItem();
        result.Action.ShouldBe(OnlinePlanAction.Update);
        result.ParentDiff.ShouldBe(new OnlineParentDiff(null, 20, null, Detached: false));
    }

    [Fact]
    public async Task EvaluateAsync_Update_ReportsParentReparent()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        SetupGet(client, Existing(10, relations: [Relation(WorkItemFields.ParentRelation, 5, 0)]));

        OnlinePlanEvaluation evaluation = await EvaluateAsync(client, Item(10, parentId: 20));

        OnlinePlanItem result = evaluation.Items.ShouldHaveSingleItem();
        result.Action.ShouldBe(OnlinePlanAction.Update);
        result.ParentDiff.ShouldBe(new OnlineParentDiff(5, 20, null, Detached: false));
    }

    [Fact]
    public async Task EvaluateAsync_Update_ReportsParentDetach()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        SetupGet(client, Existing(10, relations: [Relation(WorkItemFields.ParentRelation, 5, 0)]));

        OnlinePlanEvaluation evaluation = await EvaluateAsync(client, Item(10, clearsParent: true));

        OnlinePlanItem result = evaluation.Items.ShouldHaveSingleItem();
        result.Action.ShouldBe(OnlinePlanAction.Update);
        result.ParentDiff.ShouldBe(new OnlineParentDiff(5, null, null, Detached: true));
    }

    [Fact]
    public async Task EvaluateAsync_Update_ReportsLocalParent()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        SetupGet(client, Existing(10, relations: [Relation(WorkItemFields.ParentRelation, 5, 0)]));

        OnlinePlanEvaluation evaluation = await EvaluateAsync(
            client,
            Item("new-parent", title: "New parent"),
            Item(10, parentLocalId: "new-parent"));

        OnlinePlanItem result = evaluation.Items[1];
        result.Action.ShouldBe(OnlinePlanAction.Update);
        result.ParentDiff.ShouldBe(new OnlineParentDiff(5, null, "new-parent", Detached: false));
    }

    [Fact]
    public async Task EvaluateAsync_Update_ReportsLinkAdd()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        SetupGet(client, Existing(10));

        OnlinePlanEvaluation evaluation = await EvaluateAsync(
            client,
            Item(10, links: [Link(Related, targetId: 99)], linkTypes: [Related]));

        OnlinePlanItem result = evaluation.Items.ShouldHaveSingleItem();
        result.Action.ShouldBe(OnlinePlanAction.Update);
        result.LinkChanges.ShouldBe([new OnlineLinkChange(Related, OnlineLinkChangeKind.Add, "#99")]);
    }

    [Fact]
    public async Task EvaluateAsync_Update_ReportsLinkRemoveUnderReplace()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        SetupGet(client, Existing(10, relations: [Relation(Related, 88, 0)]));

        OnlinePlanEvaluation evaluation = await EvaluateAsync(
            client,
            Item(
                10,
                links: [],
                linkTypes: [Related],
                reconcile: Reconcile(links: new Dictionary<string, ReconcileMode>(StringComparer.OrdinalIgnoreCase)
                {
                    [Related] = ReconcileMode.Replace,
                })));

        OnlinePlanItem result = evaluation.Items.ShouldHaveSingleItem();
        result.Action.ShouldBe(OnlinePlanAction.Update);
        result.LinkChanges.ShouldBe([new OnlineLinkChange(Related, OnlineLinkChangeKind.Remove, "#88")]);
    }

    [Fact]
    public async Task EvaluateAsync_Update_ReportsLinkReplace()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        SetupGet(client, Existing(10, relations: [Relation(Related, 88, 0)]));

        OnlinePlanEvaluation evaluation = await EvaluateAsync(
            client,
            Item(
                10,
                links: [Link(Related, targetId: 99)],
                linkTypes: [Related],
                reconcile: Reconcile(links: new Dictionary<string, ReconcileMode>(StringComparer.OrdinalIgnoreCase)
                {
                    [Related] = ReconcileMode.Replace,
                })));

        OnlinePlanItem result = evaluation.Items.ShouldHaveSingleItem();
        result.Action.ShouldBe(OnlinePlanAction.Update);
        result.LinkChanges.ShouldBe(
        [
            new OnlineLinkChange(Related, OnlineLinkChangeKind.Remove, "#88"),
            new OnlineLinkChange(Related, OnlineLinkChangeKind.Add, "#99"),
        ]);
    }

    [Fact]
    public async Task EvaluateAsync_Update_ReportsLocalLinkTarget()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        SetupGet(client, Existing(10));

        OnlinePlanEvaluation evaluation = await EvaluateAsync(
            client,
            Item("beta", title: "Beta"),
            Item(10, links: [Link(Related, targetLocalId: "beta")], linkTypes: [Related]));

        OnlinePlanItem result = evaluation.Items[1];
        result.Action.ShouldBe(OnlinePlanAction.Update);
        result.LinkChanges.ShouldBe([new OnlineLinkChange(Related, OnlineLinkChangeKind.Add, "beta")]);
    }

    [Fact]
    public async Task EvaluateAsync_ApiFailure_IsIsolatedToTheItem()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        client.GetWorkItemAsync(10, Arg.Any<CancellationToken>())
            .Returns<TfsWorkItem>(_ => throw new TfsApiException("404 Not Found", HttpStatusCode.NotFound, null));
        SetupGet(client, Existing(20, fields: Fields((WorkItemFields.Title, "Same"))));

        OnlinePlanEvaluation evaluation = await EvaluateAsync(
            client,
            Item(10, title: "New"),
            Item(20, title: "Same"));

        evaluation.ErrorCount.ShouldBe(1);
        evaluation.HasErrors.ShouldBeTrue();

        OnlinePlanItem failed = evaluation.Items[0];
        failed.Action.ShouldBe(OnlinePlanAction.Error);
        failed.ErrorMessage.ShouldBe("404 Not Found");
        failed.ChangedFields.ShouldBeEmpty();
        failed.CurrentRev.ShouldBeNull();

        evaluation.Items[1].Action.ShouldBe(OnlinePlanAction.Unchanged);

        await client.DidNotReceive().UpdateWorkItemAsync(
            Arg.Any<int>(),
            Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EvaluateAsync_HttpFailure_IsReportedAsError()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        client.GetWorkItemAsync(10, Arg.Any<CancellationToken>())
            .Returns<TfsWorkItem>(_ => throw new HttpRequestException("Connection refused"));

        OnlinePlanEvaluation evaluation = await EvaluateAsync(client, Item(10, title: "New"));

        OnlinePlanItem result = evaluation.Items.ShouldHaveSingleItem();
        result.Action.ShouldBe(OnlinePlanAction.Error);
        result.ErrorMessage.ShouldBe("Connection refused");
    }

    [Fact]
    public async Task EvaluateAsync_MultipleUpdates_UsesBatchReadWithoutPerItemGets()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        SetupBatch(
            client,
            Existing(10, rev: 2, fields: Fields((WorkItemFields.Title, "Old 10"))),
            Existing(20, rev: 3, fields: Fields((WorkItemFields.Title, "Old 20"))),
            Existing(30, rev: 4, fields: Fields((WorkItemFields.Title, "Old 30"))));

        OnlinePlanEvaluation evaluation = await EvaluateAsync(
            client,
            Item(10, title: "New 10"),
            Item(20, title: "New 20"),
            Item(30, title: "New 30"));

        evaluation.UpdateCount.ShouldBe(3);
        evaluation.Items[0].Action.ShouldBe(OnlinePlanAction.Update);
        evaluation.Items[0].CurrentRev.ShouldBe(2);
        evaluation.Items[0].FieldChanges.ShouldBe(
            [new OnlineFieldChange(WorkItemFields.Title, "Old 10", "New 10")]);
        evaluation.Items[1].FieldChanges.ShouldBe(
            [new OnlineFieldChange(WorkItemFields.Title, "Old 20", "New 20")]);
        evaluation.Items[2].FieldChanges.ShouldBe(
            [new OnlineFieldChange(WorkItemFields.Title, "Old 30", "New 30")]);

        await client.Received(1).GetWorkItemsBatchAsync(
            Arg.Is<IReadOnlyList<int>>(ids => ids.SequenceEqual(new[] { 10, 20, 30 })),
            Arg.Any<CancellationToken>());
        await client.DidNotReceive().GetWorkItemAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EvaluateAsync_SingleUpdate_UsesGetWorkItemWithoutBatch()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        SetupGet(client, Existing(10, rev: 5, fields: Fields((WorkItemFields.Title, "Old"))));

        OnlinePlanEvaluation evaluation = await EvaluateAsync(client, Item(10, title: "New"));

        evaluation.Items.ShouldHaveSingleItem().Action.ShouldBe(OnlinePlanAction.Update);
        await client.Received(1).GetWorkItemAsync(10, Arg.Any<CancellationToken>());
        await client.DidNotReceive().GetWorkItemsBatchAsync(
            Arg.Any<IReadOnlyList<int>>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EvaluateAsync_MultipleUpdatesWithUnmanagedItem_ExcludesUnmanagedFromBatch()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        SetupBatch(
            client,
            Existing(10, fields: Fields((WorkItemFields.Title, "Old 10"))),
            Existing(20, fields: Fields((WorkItemFields.Title, "Old 20"))));

        OnlinePlanEvaluation evaluation = await EvaluateAsync(
            client,
            Item(10, title: "New 10"),
            Item(20, title: "New 20"),
            Item(40),
            Item("new-task", title: "Brand new"));

        evaluation.UpdateCount.ShouldBe(2);
        evaluation.UnchangedCount.ShouldBe(1);
        evaluation.CreateCount.ShouldBe(1);

        await client.Received(1).GetWorkItemsBatchAsync(
            Arg.Is<IReadOnlyList<int>>(ids => ids.SequenceEqual(new[] { 10, 20 })),
            Arg.Any<CancellationToken>());
        await client.DidNotReceive().GetWorkItemAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EvaluateAsync_PartialBatchResponse_FallsBackOnlyForMissingItems()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        SetupBatch(client, Existing(10, rev: 2, fields: Fields((WorkItemFields.Title, "Old 10"))));
        client.GetWorkItemAsync(20, Arg.Any<CancellationToken>())
            .Returns<TfsWorkItem>(_ => throw new TfsApiException(
                "404 Not Found",
                HttpStatusCode.NotFound,
                responseBody: null));

        OnlinePlanEvaluation evaluation = await EvaluateAsync(
            client,
            Item(10, title: "New 10"),
            Item(20, title: "New 20"));

        evaluation.Items[0].Action.ShouldBe(OnlinePlanAction.Update);
        evaluation.Items[0].CurrentRev.ShouldBe(2);
        evaluation.Items[0].FieldChanges.ShouldBe(
            [new OnlineFieldChange(WorkItemFields.Title, "Old 10", "New 10")]);

        evaluation.Items[1].Action.ShouldBe(OnlinePlanAction.Error);
        evaluation.Items[1].ErrorMessage.ShouldBe("404 Not Found");

        await client.Received(1).GetWorkItemAsync(20, Arg.Any<CancellationToken>());
        await client.DidNotReceive().GetWorkItemAsync(10, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EvaluateAsync_BatchFailure_FallsBackToPerItemReadsAndIsolatesErrors()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        client.GetWorkItemsBatchAsync(Arg.Any<IReadOnlyList<int>>(), Arg.Any<CancellationToken>())
            .Returns<IReadOnlyList<TfsWorkItem>>(_ => throw new TfsApiException(
                "500 Server Error",
                HttpStatusCode.InternalServerError,
                responseBody: null));
        client.GetWorkItemAsync(10, Arg.Any<CancellationToken>())
            .Returns<TfsWorkItem>(_ => throw new TfsApiException(
                "404 Not Found",
                HttpStatusCode.NotFound,
                responseBody: null));
        SetupGet(client, Existing(20, fields: Fields((WorkItemFields.Title, "Same"))));

        OnlinePlanEvaluation evaluation = await EvaluateAsync(
            client,
            Item(10, title: "New 10"),
            Item(20, title: "Same"));

        evaluation.Items[0].Action.ShouldBe(OnlinePlanAction.Error);
        evaluation.Items[0].ErrorMessage.ShouldBe("404 Not Found");
        evaluation.Items[1].Action.ShouldBe(OnlinePlanAction.Unchanged);

        await client.Received(1).GetWorkItemsBatchAsync(
            Arg.Any<IReadOnlyList<int>>(),
            Arg.Any<CancellationToken>());
        await client.Received(1).GetWorkItemAsync(10, Arg.Any<CancellationToken>());
        await client.Received(1).GetWorkItemAsync(20, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EvaluateAsync_Create_ReportsAttachmentsToAdd()
    {
        ITfsClient client = Substitute.For<ITfsClient>();

        OnlinePlanEvaluation evaluation = await EvaluateAsync(
            client,
            Item(
                "task",
                title: "Task",
                attachments:
                [
                    Attachment("docs/spec.pdf", "Spec"),
                    Attachment("arch.png"),
                ]));

        OnlinePlanItem result = evaluation.Items.ShouldHaveSingleItem();
        result.Action.ShouldBe(OnlinePlanAction.Create);
        result.AttachmentsToAdd.ShouldBe(["spec.pdf", "arch.png"]);
        await client.DidNotReceive().UploadAttachmentAsync(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<Stream>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EvaluateAsync_Update_ReportsMissingAttachmentAsUpdate()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        SetupGet(client, Existing(10));

        OnlinePlanEvaluation evaluation = await EvaluateAsync(
            client,
            Item(10, attachments: [Attachment("docs/spec.pdf")]));

        OnlinePlanItem result = evaluation.Items.ShouldHaveSingleItem();
        result.Action.ShouldBe(OnlinePlanAction.Update);
        result.ChangedFields.ShouldBeEmpty();
        result.AttachmentsToAdd.ShouldBe(["spec.pdf"]);
        await client.DidNotReceive().UploadAttachmentAsync(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<Stream>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EvaluateAsync_Update_WhenAttachmentAlreadyExists_IsUnchanged()
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        SetupGet(
            client,
            Existing(10, relations: [AttachmentRelation("spec.pdf", "Spec")]));

        OnlinePlanEvaluation evaluation = await EvaluateAsync(
            client,
            Item(10, attachments: [Attachment("docs/spec.pdf", "Spec")]));

        OnlinePlanItem result = evaluation.Items.ShouldHaveSingleItem();
        result.Action.ShouldBe(OnlinePlanAction.Unchanged);
        result.AttachmentsToAdd.ShouldBeEmpty();
        await client.DidNotReceive().UploadAttachmentAsync(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<Stream>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Evaluate_UpdateWithUnchangedLocalMarkdownImage_ReturnsUnchangedWithoutUploading()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        directory.WriteFile("arch.png", "png-bytes");

        Result<SyncPlan> plan = CreatePlan(directory, Item(10, description: "![arch](./arch.png)"));
        plan.IsSuccess.ShouldBeTrue();
        string existingUrl = ExistingImageUrl(ContentAddressedName("arch.png", "png-bytes"));
        string existingDescription = WithImageUrl(plan.Value.Items[0].DescriptionHtml!, existingUrl)
            .Replace(" />", "> ", StringComparison.Ordinal);
        existingDescription.ShouldNotContain("/>");

        ITfsClient client = Substitute.For<ITfsClient>();
        SetupGet(client, Existing(10, fields: Fields((WorkItemFields.Description, existingDescription))));

        OnlinePlanEvaluation evaluation = await new OnlinePlanEvaluator(client)
            .EvaluateAsync(plan.Value, TestContext.Current.CancellationToken);

        OnlinePlanItem result = evaluation.Items.ShouldHaveSingleItem();
        result.Action.ShouldBe(OnlinePlanAction.Unchanged);
        result.ChangedFields.ShouldBeEmpty();
        await client.DidNotReceive().UploadAttachmentAsync(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<Stream>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Evaluate_UpdateWithModifiedLocalMarkdownImage_ReportsDescriptionChangeWithoutUploading()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        directory.WriteFile("arch.png", "old-bytes");

        Result<SyncPlan> plan = CreatePlan(directory, Item(10, description: "![arch](./arch.png)"));
        plan.IsSuccess.ShouldBeTrue();
        string oldUrl = ExistingImageUrl(ContentAddressedName("arch.png", "old-bytes"));
        string existingDescription = WithImageUrl(plan.Value.Items[0].DescriptionHtml!, oldUrl);
        directory.WriteFile("arch.png", "new-bytes");

        ITfsClient client = Substitute.For<ITfsClient>();
        SetupGet(client, Existing(10, fields: Fields((WorkItemFields.Description, existingDescription))));

        OnlinePlanEvaluation evaluation = await new OnlinePlanEvaluator(client)
            .EvaluateAsync(plan.Value, TestContext.Current.CancellationToken);

        OnlinePlanItem result = evaluation.Items.ShouldHaveSingleItem();
        result.Action.ShouldBe(OnlinePlanAction.Update);
        result.ChangedFields.ShouldBe([WorkItemFields.Description]);
        await client.DidNotReceive().UploadAttachmentAsync(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<Stream>(),
            Arg.Any<CancellationToken>());
    }

    private static string ContentAddressedName(string fileName, string content)
    {
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(content)))[..8].ToLowerInvariant();
        string extension = Path.GetExtension(fileName);
        return extension.Length == 0
            ? $"{fileName}.{hash}"
            : $"{fileName[..^extension.Length]}.{hash}{extension}";
    }

    private static string ExistingImageUrl(string fileName) =>
        $"https://dev.azure.com/org/_apis/wit/attachments/{Guid.NewGuid():N}?fileName={Uri.EscapeDataString(fileName)}";

    private static string WithImageUrl(string html, string url) =>
        html.Replace("./arch.png", url, StringComparison.Ordinal);

    private static async Task<OnlinePlanEvaluation> EvaluateAsync(ITfsClient client, params ResolvedWorkItem[] items)
    {
        Result<SyncPlan> plan = CreatePlan(items);
        plan.IsSuccess.ShouldBeTrue();
        return await new OnlinePlanEvaluator(client)
            .EvaluateAsync(plan.Value, TestContext.Current.CancellationToken);
    }

    private static Result<SyncPlan> CreatePlan(params ResolvedWorkItem[] items) =>
        SyncPlanner.Create(items, "P", Canonicalizer);

    private static Result<SyncPlan> CreatePlan(TemporaryDirectory directory, params ResolvedWorkItem[] items) =>
        SyncPlanner.Create(items, "P", Canonicalizer, manifestDirectory: directory.Path);

    private static void SetupGet(ITfsClient client, TfsWorkItem existing)
    {
        client.GetWorkItemAsync(existing.Id, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(existing));
    }

    private static void SetupBatch(ITfsClient client, params TfsWorkItem[] items)
    {
        client.GetWorkItemsBatchAsync(Arg.Any<IReadOnlyList<int>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<TfsWorkItem>>(items));
    }

    private static ResolvedWorkItem Item(
        int id,
        string? title = null,
        IReadOnlyList<string>? tags = null,
        bool tagsDeclared = false,
        IReadOnlyList<WorkItemLink>? links = null,
        IReadOnlyList<string>? linkTypes = null,
        int? parentId = null,
        string? parentLocalId = null,
        bool clearsParent = false,
        ReconcilePolicy? reconcile = null,
        IReadOnlyDictionary<string, string>? fields = null,
        string? description = null,
        IReadOnlyList<WorkItemAttachment>? attachments = null) =>
        CreateItem(
            WorkItemId.FromTfsId(id),
            title,
            tags,
            tagsDeclared,
            links,
            linkTypes,
            parentId,
            parentLocalId,
            clearsParent,
            reconcile,
            fields,
            description,
            attachments);

    private static ResolvedWorkItem Item(
        string localId,
        string? title = null,
        IReadOnlyList<string>? tags = null,
        bool tagsDeclared = false,
        IReadOnlyList<WorkItemLink>? links = null,
        IReadOnlyList<string>? linkTypes = null,
        int? parentId = null,
        string? parentLocalId = null,
        bool clearsParent = false,
        ReconcilePolicy? reconcile = null,
        IReadOnlyDictionary<string, string>? fields = null,
        string? description = null,
        IReadOnlyList<WorkItemAttachment>? attachments = null) =>
        CreateItem(
            WorkItemId.FromLocalId(localId),
            title,
            tags,
            tagsDeclared,
            links,
            linkTypes,
            parentId,
            parentLocalId,
            clearsParent,
            reconcile,
            fields,
            description,
            attachments);

    private static ResolvedWorkItem CreateItem(
        WorkItemId id,
        string? title,
        IReadOnlyList<string>? tags,
        bool tagsDeclared,
        IReadOnlyList<WorkItemLink>? links,
        IReadOnlyList<string>? linkTypes,
        int? parentId,
        string? parentLocalId,
        bool clearsParent,
        ReconcilePolicy? reconcile,
        IReadOnlyDictionary<string, string>? fields,
        string? description,
        IReadOnlyList<WorkItemAttachment>? attachments)
    {
        LinkTarget? parent = null;
        if (parentId is { } externalParent)
        {
            parent = new LinkTarget { Id = externalParent };
        }
        else if (parentLocalId is { } localParent)
        {
            parent = new LinkTarget { LocalId = localParent };
        }

        return new ResolvedWorkItem
        {
            Id = id,
            Project = "P",
            Spec = new WorkItemSpec
            {
                WorkItemType = "Task",
                Title = title ?? id.LocalId,
                Description = description,
                Tags = tags ?? [],
                Fields = fields ?? FrozenDictionary<string, string>.Empty,
                Attachments = attachments ?? [],
            },
            Links = links ?? [],
            DeclaredLinkTypes = linkTypes?.ToFrozenSet(StringComparer.OrdinalIgnoreCase) ?? FrozenSet<string>.Empty,
            Parent = parent,
            ClearsParent = clearsParent,
            DeclaresTags = tagsDeclared,
            Reconcile = reconcile ?? new ReconcilePolicy(),
        };
    }

    private static ReconcilePolicy Reconcile(
        IReadOnlyDictionary<string, ReconcileMode>? fields = null,
        IReadOnlyDictionary<string, ReconcileMode>? links = null) => new()
        {
            Fields = fields ?? FrozenDictionary<string, ReconcileMode>.Empty,
            Links = links ?? FrozenDictionary<string, ReconcileMode>.Empty,
        };

    private static TfsWorkItem Existing(
        int id,
        int rev = 1,
        IReadOnlyDictionary<string, string>? fields = null,
        IReadOnlyList<TfsWorkItemRelation>? relations = null) => new()
        {
            Id = id,
            Rev = rev,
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

    private static WorkItemAttachment Attachment(string path, string? comment = null) => new()
    {
        Path = path,
        Comment = comment,
    };

    private static TfsWorkItemRelation AttachmentRelation(string name, string? comment = null)
    {
        Dictionary<string, string> attributes = new(StringComparer.OrdinalIgnoreCase)
        {
            ["name"] = name,
        };
        if (comment is not null)
        {
            attributes["comment"] = comment;
        }

        return new TfsWorkItemRelation
        {
            Rel = AttachmentSyncCoordinator.AttachedFileRelation,
            Url = new Uri($"https://dev.azure.com/org/_apis/wit/attachments/{Guid.NewGuid():N}?fileName={name}"),
            Attributes = attributes,
        };
    }

    private static WorkItemLink Link(
        string relationType,
        string? targetLocalId = null,
        int? targetId = null) => new()
        {
            RelationType = relationType,
            TargetLocalId = targetLocalId,
            TargetId = targetId,
        };
}
