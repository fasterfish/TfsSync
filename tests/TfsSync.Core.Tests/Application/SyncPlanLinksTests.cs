using TfsSync.Core.Application.Html;
using TfsSync.Core.Application.Sync;
using TfsSync.Core.Domain;
using TfsSync.Core.Infrastructure.Markdown;

namespace TfsSync.Core.Tests.Application;

public sealed class SyncPlanLinksTests
{
    private static readonly IDescriptionCanonicalizer Canonicalizer =
        new MarkdownCanonicalizer(new HtmlTransformer());

    [Fact]
    public void Create_PassesResolvedLinksIntoPlanItemsAndCountsThem()
    {
        ResolvedWorkItem root = Item("root") with
        {
            Links = [new WorkItemLink { RelationType = "System.LinkTypes.Related", TargetId = 500 }],
        };
        ResolvedWorkItem child = Item("child", parentKey: "root") with
        {
            Links = [new WorkItemLink { RelationType = "System.LinkTypes.Dependency-Forward", TargetLocalId = "root" }],
        };

        Result<SyncPlan> result = SyncPlanner.Create([root, child], "P", Canonicalizer);

        result.IsSuccess.ShouldBeTrue();
        SyncPlan plan = result.Value;
        plan.Items[0].Links.ShouldBe(root.Links);
        plan.Items[1].Links.ShouldBe(child.Links);
        plan.LinkCount.ShouldBe(3);
    }

    private static ResolvedWorkItem Item(string key, string? parentKey = null) => new()
    {
        Id = WorkItemId.FromLocalId(key),
        Project = "P",
        Spec = new WorkItemSpec { WorkItemType = "Task", Title = key },
        Parent = parentKey is null ? null : new LinkTarget { LocalId = parentKey },
    };
}
