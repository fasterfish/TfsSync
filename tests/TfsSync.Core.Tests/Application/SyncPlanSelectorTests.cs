using System.Collections.Frozen;
using TfsSync.Core.Application.Html;
using TfsSync.Core.Application.Sync;
using TfsSync.Core.Domain;
using TfsSync.Core.Infrastructure.Markdown;

namespace TfsSync.Core.Tests.Application;

public sealed class SyncPlanSelectorTests
{
    private const string Related = "System.LinkTypes.Related";

    private static readonly IDescriptionCanonicalizer Canonicalizer =
        new MarkdownCanonicalizer(new HtmlTransformer());

    [Fact]
    public void Select_ByLocalId_ReturnsOnlyThatItem()
    {
        SyncPlan plan = Plan(Create("alpha"), Create("beta"));

        Result<SyncPlan> selection = SyncPlanSelector.Select(plan, ["beta"]);

        selection.IsSuccess.ShouldBeTrue();
        selection.Value.Items.Select(static item => item.Reference).ShouldBe(["beta"]);
    }

    [Theory]
    [InlineData("4242")]
    [InlineData("#4242")]
    public void Select_ByNumericId_MatchesPlainAndHashForms(string selector)
    {
        SyncPlan plan = Plan(Update(4242), Create("alpha"));

        Result<SyncPlan> selection = SyncPlanSelector.Select(plan, [selector]);

        selection.IsSuccess.ShouldBeTrue();
        selection.Value.Items.ShouldHaveSingleItem().TfsId.ShouldBe(4242);
    }

    [Fact]
    public void Select_CommaSeparatedAndRepeatedSelectors_PreservesPlanOrder()
    {
        SyncPlan plan = Plan(Create("alpha"), Create("beta"), Create("gamma"));

        Result<SyncPlan> selection = SyncPlanSelector.Select(plan, ["gamma,alpha", "beta"]);

        selection.IsSuccess.ShouldBeTrue();
        selection.Value.Items.Select(static item => item.Reference)
            .ShouldBe(["alpha", "beta", "gamma"]);
    }

    [Fact]
    public void Select_WithChildren_ExpandsMultiLevelLocalHierarchy()
    {
        SyncPlan plan = Plan(
            Create("root"),
            Create("child", parentLocalId: "root"),
            Create("grandchild", parentLocalId: "child"),
            Create("other"));

        Result<SyncPlan> selection = SyncPlanSelector.Select(plan, ["root"], includeChildren: true);

        selection.IsSuccess.ShouldBeTrue();
        selection.Value.Items.Select(static item => item.Reference)
            .ShouldBe(["root", "child", "grandchild"]);
    }

    [Fact]
    public void Select_WithChildren_ExpandsNumericParentHierarchy()
    {
        SyncPlan plan = Plan(
            Update(4242),
            Create("child", parentId: 4242),
            Create("grandchild", parentLocalId: "child"));

        Result<SyncPlan> selection = SyncPlanSelector.Select(plan, ["4242"], includeChildren: true);

        selection.IsSuccess.ShouldBeTrue();
        selection.Value.Items.Select(static item => item.Reference)
            .ShouldBe(["#4242", "child", "grandchild"]);
    }

    [Fact]
    public void Select_UnknownSelector_Fails()
    {
        SyncPlan plan = Plan(Create("alpha"));

        Result<SyncPlan> selection = SyncPlanSelector.Select(plan, ["missing"]);

        selection.IsFailure.ShouldBeTrue();
        ValidationIssue issue = selection.Issues.ShouldHaveSingleItem();
        issue.Code.ShouldBe(ValidationCodes.InvalidSchema);
        issue.Location.ShouldBe("--only");
        issue.Message.ShouldContain("missing");
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("alpha,")]
    public void Select_BlankSelector_Fails(string rawSelector)
    {
        SyncPlan plan = Plan(Create("alpha"));

        Result<SyncPlan> selection = SyncPlanSelector.Select(plan, [rawSelector]);

        selection.IsFailure.ShouldBeTrue();
        selection.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidSchema);
    }

    [Fact]
    public void Select_NoSelectors_Fails()
    {
        SyncPlan plan = Plan(Create("alpha"));

        Result<SyncPlan> selection = SyncPlanSelector.Select(plan, []);

        selection.IsFailure.ShouldBeTrue();
        selection.Issues.ShouldHaveSingleItem().Location.ShouldBe("--only");
    }

    [Fact]
    public void Select_MissingUncreatedParent_Fails()
    {
        SyncPlan plan = Plan(Create("parent"), Create("child", parentLocalId: "parent"));

        Result<SyncPlan> selection = SyncPlanSelector.Select(plan, ["child"]);

        selection.IsFailure.ShouldBeTrue();
        ValidationIssue issue = selection.Issues.ShouldHaveSingleItem();
        issue.Code.ShouldBe(ValidationCodes.InvalidSchema);
        issue.Message.ShouldContain("child");
        issue.Message.ShouldContain("parent");
    }

    [Fact]
    public void Select_MissingUncreatedLinkTarget_Fails()
    {
        SyncPlan plan = Plan(
            Create("target"),
            Create("source", links: [Link(Related, targetLocalId: "target")], linkTypes: [Related]));

        Result<SyncPlan> selection = SyncPlanSelector.Select(plan, ["source"]);

        selection.IsFailure.ShouldBeTrue();
        ValidationIssue issue = selection.Issues.ShouldHaveSingleItem();
        issue.Message.ShouldContain("source");
        issue.Message.ShouldContain("target");
    }

    [Fact]
    public void Select_ExistingNumericParentAndLinkTarget_SucceedsWithoutSelectingThem()
    {
        SyncPlan plan = Plan(
            Update(4242, parentId: 5, links: [Link(Related, targetId: 77)], linkTypes: [Related]));

        Result<SyncPlan> selection = SyncPlanSelector.Select(plan, ["4242"]);

        selection.IsSuccess.ShouldBeTrue();
        selection.Value.Items.ShouldHaveSingleItem().TfsId.ShouldBe(4242);
    }

    private static SyncPlan Plan(params ResolvedWorkItem[] items)
    {
        Result<SyncPlan> plan = SyncPlanner.Create(items, "P", Canonicalizer);
        plan.IsSuccess.ShouldBeTrue(string.Join("; ", plan.Issues.Select(static issue => issue.Message)));
        return plan.Value;
    }

    private static ResolvedWorkItem Create(
        string localId,
        string? parentLocalId = null,
        int? parentId = null,
        IReadOnlyList<WorkItemLink>? links = null,
        IReadOnlyList<string>? linkTypes = null) =>
        Item(WorkItemId.FromLocalId(localId), localId, parentLocalId, parentId, links, linkTypes);

    private static ResolvedWorkItem Update(
        int tfsId,
        int? parentId = null,
        IReadOnlyList<WorkItemLink>? links = null,
        IReadOnlyList<string>? linkTypes = null) =>
        Item(WorkItemId.FromTfsId(tfsId), $"Item {tfsId}", parentLocalId: null, parentId, links, linkTypes);

    private static ResolvedWorkItem Item(
        WorkItemId id,
        string title,
        string? parentLocalId,
        int? parentId,
        IReadOnlyList<WorkItemLink>? links,
        IReadOnlyList<string>? linkTypes)
    {
        LinkTarget? parent = null;
        if (parentLocalId is { } localParent)
        {
            parent = new LinkTarget { LocalId = localParent };
        }
        else if (parentId is { } externalParent)
        {
            parent = new LinkTarget { Id = externalParent };
        }

        return new ResolvedWorkItem
        {
            Id = id,
            Project = "P",
            Spec = new WorkItemSpec
            {
                WorkItemType = "Task",
                Title = title,
                Tags = [],
                Fields = FrozenDictionary<string, string>.Empty,
            },
            Links = links ?? [],
            Parent = parent,
            DeclaredLinkTypes = linkTypes?.ToFrozenSet(StringComparer.OrdinalIgnoreCase) ?? FrozenSet<string>.Empty,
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
