using TfsSync.Core.Application;
using TfsSync.Core.Domain;

namespace TfsSync.Core.Tests.Application;

public sealed class WorkItemLinkValidatorTests
{
    [Fact]
    public void Validate_ChildDeclaredBeforeParent_ResolvesParentReference()
    {
        ManifestDocument manifest = CreateManifest(
            new WorkItem
            {
                Id = WorkItemId.FromLocalId("child"),
                Type = "Task",
                Title = "Child",
                Links = Links(("parent", LinkValue.FromScalar(new LinkTarget { LocalId = "root" }))),
            },
            new WorkItem { Id = WorkItemId.FromLocalId("root"), Type = "Task", Title = "Root" });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeFalse();
        ResolvedWorkItem child = report.Items.Single(item => item.Id.LocalId == "child");
        LinkTarget parent = child.Parent.ShouldNotBeNull();
        parent.LocalId.ShouldBe("root");
        parent.Id.ShouldBeNull();
        child.Links.ShouldBeEmpty();
    }

    [Fact]
    public void Validate_ParentDeclaredAsAliasAndReference_ResolvesSingleParent()
    {
        ManifestDocument manifest = CreateManifest(
            new WorkItem
            {
                Id = WorkItemId.FromLocalId("child"),
                Type = "Task",
                Title = "Child",
                Links = Links(
                    ("parent", LinkValue.FromScalar(new LinkTarget { LocalId = "root" })),
                    ("System.LinkTypes.Hierarchy-Reverse", LinkValue.FromScalar(new LinkTarget { LocalId = "root" }))),
            },
            new WorkItem { Id = WorkItemId.FromLocalId("root"), Type = "Task", Title = "Root" });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeFalse();
        ResolvedWorkItem child = report.Items.Single(item => item.Id.LocalId == "child");
        child.Parent!.LocalId.ShouldBe("root");
        child.Links.ShouldBeEmpty();
    }

    [Fact]
    public void Validate_ParentDeclaredNull_ClearsParent()
    {
        ManifestDocument manifest = CreateManifest(
            new WorkItem { Id = WorkItemId.FromTfsId(1), Links = Links(("parent", LinkValue.ExplicitNull())) });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeFalse();
        report.Items[0].Parent.ShouldBeNull();
        report.Items[0].ClearsParent.ShouldBeTrue();
    }

    [Fact]
    public void Validate_NonPositiveParentLinkId_ReportsInvalidLinkTargetId()
    {
        ManifestDocument manifest = CreateManifest(
            new WorkItem
            {
                Id = WorkItemId.FromLocalId("child"),
                Type = "Task",
                Title = "Child",
                Links = Links(("parent", LinkValue.FromScalar(new LinkTarget { Id = 0 }))),
            });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        report.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidLinkTargetId);
    }

    [Fact]
    public void Validate_UnknownParent_ReportsError()
    {
        ManifestDocument manifest = CreateManifest(
            new WorkItem
            {
                Id = WorkItemId.FromLocalId("child"),
                Type = "Task",
                Title = "Child",
                Links = Links(("parent", LinkValue.FromScalar(new LinkTarget { LocalId = "ghost" }))),
            });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        report.Issues.ShouldContain(issue => issue.Code == ValidationCodes.UnknownParent);
    }

    [Fact]
    public void Validate_SelfParent_ReportsCycle()
    {
        ManifestDocument manifest = CreateManifest(
            new WorkItem
            {
                Id = WorkItemId.FromLocalId("a"),
                Type = "Task",
                Title = "A",
                Links = Links(("parent", LinkValue.FromScalar(new LinkTarget { LocalId = "a" }))),
            });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        ValidationIssue issue = report.Issues.Single(candidate => candidate.Code == ValidationCodes.ParentCycle);
        issue.Message.ShouldContain("a -> a");
    }

    [Fact]
    public void Validate_ParentCycle_ReportsClearChain()
    {
        ManifestDocument manifest = CreateManifest(
            new WorkItem
            {
                Id = WorkItemId.FromLocalId("a"),
                Type = "Task",
                Title = "A",
                Links = Links(("parent", LinkValue.FromScalar(new LinkTarget { LocalId = "b" }))),
            },
            new WorkItem
            {
                Id = WorkItemId.FromLocalId("b"),
                Type = "Task",
                Title = "B",
                Links = Links(("parent", LinkValue.FromScalar(new LinkTarget { LocalId = "c" }))),
            },
            new WorkItem
            {
                Id = WorkItemId.FromLocalId("c"),
                Type = "Task",
                Title = "C",
                Links = Links(("parent", LinkValue.FromScalar(new LinkTarget { LocalId = "a" }))),
            });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        ValidationIssue issue = report.Issues.Single(candidate => candidate.Code == ValidationCodes.ParentCycle);
        issue.Message.ShouldContain("a -> b -> c -> a");
    }

    [Fact]
    public void Validate_DefaultsLinkAliases_ResolveItemLinks()
    {
        ManifestDocument manifest = new()
        {
            Version = "1",
            Tfs = new TfsSettings { Project = "P" },
            Defaults = new WorkItemTemplate
            {
                LinkAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["blocks"] = "Custom.Link.Blocks",
                },
            },
            Items =
            [
                new WorkItem
                {
                    Id = WorkItemId.FromTfsId(1),
                    Links = Links(("blocks", LinkValue.FromScalar(new LinkTarget { Id = 2 }))),
                },
                new WorkItem { Id = WorkItemId.FromTfsId(2) },
            ],
        };

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeFalse();
        report.Items.Single(item => item.Id.TfsId == 1).Links.ShouldHaveSingleItem()
            .RelationType.ShouldBe("Custom.Link.Blocks");
    }

    [Fact]
    public void Validate_ReservedDefaultsLinkAlias_ReportsInvalidSchema()
    {
        ManifestDocument manifest = CreateManifest(new WorkItem { Id = WorkItemId.FromTfsId(1) }) with
        {
            Defaults = new WorkItemTemplate
            {
                LinkAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["parent"] = "System.LinkTypes.Related",
                },
            },
        };

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        ValidationIssue issue = report.Issues.Single(candidate =>
            candidate.Code == ValidationCodes.InvalidSchema
            && candidate.Message.Contains("links.parent", StringComparison.Ordinal));
        issue.Location!.ShouldContain("defaults.linkAliases.parent");
    }

    [Fact]
    public void Validate_ReconcilePolicyOnParentLink_ReportsPolicyOnScalar()
    {
        ManifestDocument manifest = CreateManifest(
            new WorkItem
            {
                Id = WorkItemId.FromTfsId(1),
                Reconcile = new ReconcilePolicy
                {
                    Links = new Dictionary<string, ReconcileMode>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["parent"] = ReconcileMode.Replace,
                    },
                },
            });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        ValidationIssue issue = report.Issues.Single(candidate => candidate.Code == ValidationCodes.PolicyOnScalar);
        issue.Location.ShouldBe("items[0].reconcile.links.parent");
    }

    private static Dictionary<string, LinkValue> Links(
        params (string Key, LinkValue Value)[] links)
    {
        Dictionary<string, LinkValue> result = new(StringComparer.OrdinalIgnoreCase);
        foreach ((string key, LinkValue value) in links)
        {
            result[key] = value;
        }

        return result;
    }

    private static ValidationReport Validate(ManifestDocument manifest) => ManifestValidator.Validate(manifest, new PresetResolver(new PresetCatalog([])));

    private static ManifestDocument CreateManifest(params WorkItem[] items) => CreateManifest(null, items);

    private static ManifestDocument CreateManifest(
        string? sourcePath,
        params WorkItem[] items)
    {
        return new ManifestDocument
        {
            Version = "1",
            Tfs = new TfsSettings { Project = "TestProject" },
            SourcePath = sourcePath,
            Items = items,
        };
    }
}
