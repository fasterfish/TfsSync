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
    public void Create_ThreeLevelTree_FlattensParentFirstAndCountsLinks()
    {
        ResolvedWorkItem tree = Item(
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
            ]);

        Result<SyncPlan> result = SyncPlanner.Create([tree], project: null, Canonicalizer);

        result.IsSuccess.ShouldBeTrue();
        SyncPlan plan = result.Value;
        plan.Items.Select(static item => item.Key).ShouldBe(["epic", "feature", "task"]);
        plan.Items.Select(static item => item.Depth).ShouldBe([0, 1, 2]);
        plan.Items.Select(static item => item.ParentKey).ShouldBe([null, "epic", "feature"]);
        plan.CreateCount.ShouldBe(3);
        plan.UpdateCount.ShouldBe(0);
        plan.LinkCount.ShouldBe(2);
    }

    [Fact]
    public void Create_UpdateWithChild_PreparesReplaceAndAddOperations()
    {
        ResolvedWorkItem parent = Item("parent", id: 10, title: "Updated parent");
        ResolvedWorkItem child = Item("child", type: "Task", title: "New child", children: []);
        parent = parent with { Children = [child] };

        Result<SyncPlan> result = SyncPlanner.Create([parent], "P", Canonicalizer);

        result.IsSuccess.ShouldBeTrue();
        SyncPlan plan = result.Value;

        plan.Items[0].Operation.ShouldBe(SyncOperationKind.Update);
        plan.Items[0].Id.ShouldBe(10);
        plan.Items[0].Operations.ShouldAllBe(static operation => operation.Kind == PatchOperationKind.Replace);
        plan.Items[0].Operations.ShouldContain(static operation => operation.Path == "/fields/System.Title");

        plan.Items[1].Operation.ShouldBe(SyncOperationKind.Create);
        plan.Items[1].ParentKey.ShouldBe("parent");
        plan.Items[1].Operations.ShouldAllBe(static operation => operation.Kind == PatchOperationKind.Add);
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
        using var directory = new TemporaryDirectory();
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
        using var directory = new TemporaryDirectory();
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
        ResolvedWorkItem item = Item("root", id: 5, title: "Root", project: null);

        Result<SyncPlan> result = SyncPlanner.Create([item], project: null, Canonicalizer);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Items[0].Project.ShouldBeNull();
        result.Value.Items[0].Operation.ShouldBe(SyncOperationKind.Update);
    }

    [Fact]
    public void Create_ProjectOverride_AppliesToEveryItem()
    {
        ResolvedWorkItem tree = Item(
            "root",
            type: "Task",
            title: "Root",
            project: "Manifest",
            children: [Item("child", type: "Task", title: "Child", project: "Manifest")]);

        Result<SyncPlan> result = SyncPlanner.Create([tree], "Overridden", Canonicalizer);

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
        result.Value.Items.Select(static item => item.Key).ShouldBe(["first", "second"]);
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

    private static ResolvedWorkItem Item(
        string key,
        int? id = null,
        string? type = "Task",
        string? title = null,
        string? markdown = null,
        string? profile = null,
        string? project = "P",
        IReadOnlyList<ResolvedWorkItem>? children = null) =>
        new()
        {
            Key = key,
            Project = project,
            Id = id,
            Spec = new WorkItemSpec
            {
                WorkItemType = type,
                Title = title,
                DescriptionMarkdown = markdown,
                HtmlProfile = profile,
            },
            Children = children ?? [],
        };
}
