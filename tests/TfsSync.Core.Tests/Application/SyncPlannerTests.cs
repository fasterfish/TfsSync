using TfsSync.Core.Application;
using TfsSync.Core.Application.Html;
using TfsSync.Core.Application.Sync;
using TfsSync.Core.Domain;
using TfsSync.Core.Infrastructure.Markdown;
using TfsSync.Core.Tests.TestSupport;

namespace TfsSync.Core.Tests.Application;

public sealed class SyncPlannerTests
{
    private static readonly IDescriptionCanonicalizer Canonicalizer =
        new MarkdownCanonicalizer(new HtmlTransformer());

    [Fact]
    public void Create_ThreeLevelHierarchy_FlattensParentFirstAndCountsLinks()
    {
        Result<SyncPlan> result = SyncPlanner.Create(
            [
                Item("epic", type: "Epic", title: "Epic"),
                Item("feature", type: "Feature", title: "Feature", parentKey: "epic"),
                Item("task", type: "Task", title: "Task", parentKey: "feature"),
            ],
            project: null,
            Canonicalizer);

        result.IsSuccess.ShouldBeTrue();
        SyncPlan plan = result.Value;
        plan.Items.Select(static item => item.Reference).ShouldBe(["epic", "feature", "task"]);
        plan.Items.Select(static item => item.Depth).ShouldBe([0, 1, 2]);
        plan.Items.Select(static item => item.ParentReference).ShouldBe([null, "epic", "feature"]);
        plan.CreateCount.ShouldBe(3);
        plan.UpdateCount.ShouldBe(0);
        plan.LinkCount.ShouldBe(2);
    }

    [Fact]
    public void Create_OutOfOrderParentDeclaration_OrdersParentFirst()
    {
        Result<SyncPlan> result = SyncPlanner.Create(
            [
                Item("task", type: "Task", title: "Task", parentKey: "feature"),
                Item("epic", type: "Epic", title: "Epic"),
                Item("feature", type: "Feature", title: "Feature", parentKey: "epic"),
            ],
            "P",
            Canonicalizer);

        result.IsSuccess.ShouldBeTrue();
        SyncPlan plan = result.Value;
        plan.Items.Select(static item => item.Reference).ShouldBe(["epic", "feature", "task"]);
        plan.Items.Select(static item => item.Depth).ShouldBe([0, 1, 2]);
    }

    [Fact]
    public void Create_OutOfOrderSiblings_PreservesDeclarationOrderAsTieBreaker()
    {
        Result<SyncPlan> result = SyncPlanner.Create(
            [
                Item("task-b", type: "Task", title: "B", parentKey: "root"),
                Item("root", type: "Feature", title: "Root"),
                Item("task-a", type: "Task", title: "A", parentKey: "root"),
                Item("other", type: "Task", title: "Other"),
            ],
            "P",
            Canonicalizer);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Items.Select(static item => item.Reference)
            .ShouldBe(["root", "task-b", "task-a", "other"]);
    }

    [Fact]
    public void Create_ExternalParentId_SetsParentIdAndCountsLink()
    {
        Result<SyncPlan> result = SyncPlanner.Create(
            [Item("child", type: "Task", title: "Child", parentId: 42)],
            "P",
            Canonicalizer);

        result.IsSuccess.ShouldBeTrue();
        SyncPlanItem planned = result.Value.Items.ShouldHaveSingleItem();
        planned.ParentReference.ShouldBeNull();
        planned.ParentId.ShouldBe(42);
        planned.Depth.ShouldBe(0);
        planned.RequiresParentLink.ShouldBeTrue();
        result.Value.LinkCount.ShouldBe(1);
    }

    [Fact]
    public void Create_UpdateWithChild_PreparesUpsertAddOperations()
    {
        Result<SyncPlan> result = SyncPlanner.Create(
            [
                Item(id: 10, title: "Updated parent"),
                Item("child", type: "Task", title: "New child", parentId: 10),
            ],
            "P",
            Canonicalizer);

        result.IsSuccess.ShouldBeTrue();
        SyncPlan plan = result.Value;

        plan.Items[0].Operation.ShouldBe(SyncOperationKind.Update);
        plan.Items[0].TfsId.ShouldBe(10);
        plan.Items[0].Operations.ShouldAllBe(static operation => operation.Kind == PatchOperationKind.Add);
        plan.Items[0].Operations.ShouldContain(static operation => operation.Path == "/fields/System.Title");

        plan.Items[1].Operation.ShouldBe(SyncOperationKind.Create);
        plan.Items[1].ParentReference.ShouldBeNull();
        plan.Items[1].ParentId.ShouldBe(10);
        plan.Items[1].RequiresParentLink.ShouldBeTrue();
        plan.Items[1].Operations.ShouldAllBe(static operation => operation.Kind == PatchOperationKind.Add);
    }

    [Fact]
    public void Create_ResolvedFieldAlias_ProducesCanonicalPatchPath()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new Preset
            {
                Name = "base",
                Type = "Task",
                FieldAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["priority"] = "Microsoft.VSTS.Common.Priority",
                },
                Fields = new Dictionary<string, FieldValue>(StringComparer.OrdinalIgnoreCase)
                {
                    ["priority"] = FieldValue.FromScalar("2"),
                },
            },
        ]);
        ManifestDocument manifest = new()
        {
            Version = "1",
            Tfs = new TfsSettings { Project = "P" },
            Items =
            [
                new WorkItem
                {
                    Id = WorkItemId.FromLocalId("root"),
                    Presets = ["base"],
                    Title = "Root",
                    Fields = new Dictionary<string, FieldValue>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["priority"] = FieldValue.FromScalar("1"),
                    },
                },
            ],
        };

        ValidationReport report = ManifestValidator.Validate(manifest, new PresetResolver(catalog));
        report.HasErrors.ShouldBeFalse();

        Result<SyncPlan> result = SyncPlanner.Create(report.Items, project: null, Canonicalizer);

        result.IsSuccess.ShouldBeTrue();
        IReadOnlyList<WorkItemPatchOperation> operations = result.Value.Items[0].Operations;
        WorkItemPatchOperation priority = operations.Single(static operation =>
            operation.Path == "/fields/Microsoft.VSTS.Common.Priority");
        priority.Value.ShouldBe("1");
        operations.ShouldNotContain(static operation => operation.Path == "/fields/priority");
    }

    [Fact]
    public void Create_InlineDescription_RendersSelectedProfile()
    {
        ResolvedWorkItem item = Item(
            "root",
            type: "Task",
            title: "Root",
            markdown: "# Heading",
            profile: "inline-styled");

        Result<SyncPlan> result = SyncPlanner.Create([item], "P", Canonicalizer);

        result.IsSuccess.ShouldBeTrue();
        SyncPlanItem planned = result.Value.Items[0];
        planned.DescriptionHtml.ShouldNotBeNull();
        string description = planned.DescriptionHtml;
        description.ShouldContain("tfs-description-content");
        description.ShouldContain("<h1");

        WorkItemPatchOperation descriptionOperation =
            planned.Operations.Single(static operation => operation.Path == "/fields/System.Description");
        descriptionOperation.Value.ShouldBeOfType<string>().ShouldContain("tfs-description-content");
    }

    [Fact]
    public void Create_DescriptionFile_ReadsAndRendersMarkdown()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        string path = directory.WriteFile("description.md", "## From file\n\nbody");
        ResolvedWorkItem item = Item("root", type: "Task", title: "Root") with
        {
            Spec = new WorkItemSpec
            {
                WorkItemType = "Task",
                Title = "Root",
                DescriptionFile = path,
                HtmlProfile = "plain",
            },
        };

        Result<SyncPlan> result = SyncPlanner.Create([item], "P", Canonicalizer);

        result.IsSuccess.ShouldBeTrue();
        string? description = result.Value.Items[0].DescriptionHtml;
        description.ShouldNotBeNull();
        description.ShouldContain("From file");
    }

    [Fact]
    public void Create_MissingDescriptionFile_ReportsUnreadableFile()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        string path = directory.WriteFile("description.md", "body");
        File.Delete(path);
        ResolvedWorkItem item = Item("root", type: "Task", title: "Root") with
        {
            Spec = new WorkItemSpec
            {
                WorkItemType = "Task",
                Title = "Root",
                DescriptionFile = path,
            },
        };

        Result<SyncPlan> result = SyncPlanner.Create([item], "P", Canonicalizer);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.DescriptionFileUnreadable);
    }

    [Fact]
    public void Create_CreateWithoutProject_Fails()
    {
        ResolvedWorkItem item = Item("root", type: "Task", title: "Root", project: null);

        Result<SyncPlan> result = SyncPlanner.Create([item], project: null, Canonicalizer);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue =>
            issue.Code == ValidationCodes.MissingRequiredValue && issue.Location == "root.project");
    }

    [Fact]
    public void Create_UpdateWithoutProject_Succeeds()
    {
        ResolvedWorkItem item = Item(id: 5, title: "Root", project: null);

        Result<SyncPlan> result = SyncPlanner.Create([item], project: null, Canonicalizer);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Items[0].Project.ShouldBeNull();
        result.Value.Items[0].Operation.ShouldBe(SyncOperationKind.Update);
    }

    [Fact]
    public void Create_ProjectOverride_AppliesToEveryItem()
    {
        Result<SyncPlan> result = SyncPlanner.Create(
            [
                Item("root", type: "Task", title: "Root", project: "Manifest"),
                Item("child", type: "Task", title: "Child", project: "Manifest", parentKey: "root"),
            ],
            "Overridden",
            Canonicalizer);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Items.ShouldAllBe(static item => item.Project == "Overridden");
    }

    [Fact]
    public void Create_MultipleRoots_PreservesDeclarationOrder()
    {
        Result<SyncPlan> result = SyncPlanner.Create(
            [Item("first", type: "Task", title: "First"), Item("second", type: "Task", title: "Second")],
            "P",
            Canonicalizer);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Items.Select(static item => item.Reference).ShouldBe(["first", "second"]);
    }

    [Fact]
    public void Create_DuplicateKeys_Fails()
    {
        Result<SyncPlan> result = SyncPlanner.Create(
            [Item("same", type: "Task", title: "One"), Item("SAME", type: "Task", title: "Two")],
            "P",
            Canonicalizer);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.DuplicateWorkItemKey);
    }

    [Fact]
    public void Create_UnknownParent_Fails()
    {
        Result<SyncPlan> result = SyncPlanner.Create(
            [Item("child", type: "Task", title: "Child", parentKey: "ghost")],
            "P",
            Canonicalizer);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.UnknownParent);
    }

    [Fact]
    public void Create_ParentCycle_FailsWithClearChain()
    {
        Result<SyncPlan> result = SyncPlanner.Create(
            [
                Item("a", type: "Task", title: "A", parentKey: "b"),
                Item("b", type: "Task", title: "B", parentKey: "a"),
            ],
            "P",
            Canonicalizer);

        result.IsFailure.ShouldBeTrue();
        ValidationIssue issue = result.Issues.Single(candidate => candidate.Code == ValidationCodes.ParentCycle);
        issue.Message.ShouldContain("a -> b -> a");
    }

    [Fact]
    public void Create_NonParentLocalLink_OrdersTargetBeforeDependent()
    {
        Result<SyncPlan> result = SyncPlanner.Create(
            [
                Item("task-client", type: "Task", title: "Client", links:
                [
                    new WorkItemLink
                    {
                        RelationType = "System.LinkTypes.Dependency-Reverse",
                        TargetLocalId = "task-api",
                    },
                ]),
                Item("task-api", type: "Task", title: "Api"),
            ],
            "P",
            Canonicalizer);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Items.Select(static item => item.Reference).ShouldBe(["task-api", "task-client"]);
        result.Value.Items[1].Links.ShouldContain(link => link.TargetLocalId == "task-api");
    }

    [Fact]
    public void Create_MutualNonParentLinks_OrdersDeterministicallyWithoutFailing()
    {
        Result<SyncPlan> result = SyncPlanner.Create(
            [
                Item("left", type: "Task", title: "Left", links:
                [
                    new WorkItemLink
                    {
                        RelationType = "System.LinkTypes.Related",
                        TargetLocalId = "right",
                    },
                ]),
                Item("right", type: "Task", title: "Right", links:
                [
                    new WorkItemLink
                    {
                        RelationType = "System.LinkTypes.Related",
                        TargetLocalId = "left",
                    },
                ]),
            ],
            "P",
            Canonicalizer);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Items.Select(static item => item.Reference).ShouldBe(["left", "right"]);
    }

    [Fact]
    public void Create_NonParentCycleWithUnemittedParent_BreaksAfterEmittingParent()
    {
        Result<SyncPlan> result = SyncPlanner.Create(
            [
                Item("child", type: "Task", title: "Child", parentKey: "mid", links:
                [
                    new WorkItemLink
                    {
                        RelationType = "System.LinkTypes.Related",
                        TargetLocalId = "peer",
                    },
                ]),
                Item("mid", type: "Task", title: "Mid", links:
                [
                    new WorkItemLink
                    {
                        RelationType = "System.LinkTypes.Related",
                        TargetLocalId = "child",
                    },
                ]),
                Item("peer", type: "Task", title: "Peer", links:
                [
                    new WorkItemLink
                    {
                        RelationType = "System.LinkTypes.Related",
                        TargetLocalId = "child",
                    },
                ]),
            ],
            "P",
            Canonicalizer);

        result.IsSuccess.ShouldBeTrue();
        SyncPlan plan = result.Value;
        plan.Items.Select(static item => item.Reference).ShouldBe(["mid", "child", "peer"]);
        plan.Items[1].ParentReference.ShouldBe("mid");
    }

    private static ResolvedWorkItem Item(
        string? localId = null,
        int? id = null,
        string? type = "Task",
        string? title = null,
        string? markdown = null,
        string? profile = null,
        string? project = "P",
        string? parentKey = null,
        int? parentId = null,
        IReadOnlyList<WorkItemLink>? links = null) =>
        new()
        {
            Id = BuildId(localId, id),
            Project = project,
            Spec = new WorkItemSpec
            {
                WorkItemType = type,
                Title = title,
                Description = markdown,
                HtmlProfile = profile,
            },
            Parent = ParentLink(parentKey, parentId),
            Links = links ?? [],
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
}
