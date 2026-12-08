using TfsSync.Core.Application;
using TfsSync.Core.Domain;

namespace TfsSync.Core.Tests.Application;

public sealed class ManifestValidatorLinksTests
{
    [Fact]
    public void Validate_BuiltInAlias_ResolvesRelationTypeAndCanonicalTargetLocalId()
    {
        ManifestDocument manifest = CreateManifest(
            Item("root", links: Links(("related", Targets(Local("other"))))),
            Item("other"));

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeFalse();
        WorkItemLink link = report.Items.Single(item => item.Id.LocalId == "root").Links.ShouldHaveSingleItem();
        link.RelationType.ShouldBe("System.LinkTypes.Related");
        link.TargetLocalId.ShouldBe("other");
        link.TargetId.ShouldBeNull();
    }

    [Fact]
    public void Validate_PresetLinkAliasInheritance_ChildPresetOverridesParent()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new Preset
            {
                Name = "base",
                LinkAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["blocks"] = "Custom.Base.Blocks",
                },
            },
            new Preset
            {
                Name = "leaf",
                Presets = ["base"],
                LinkAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["blocks"] = "Custom.Leaf.Blocks",
                },
            },
        ]);
        ManifestDocument manifest = CreateManifest(
            Item("root", presets: ["leaf"], links: Links(("blocks", Targets(Local("other"))))),
            Item("other"));

        ValidationReport report = ManifestValidator.Validate(manifest, new PresetResolver(catalog));

        report.HasErrors.ShouldBeFalse();
        report.Items.Single(item => item.Id.LocalId == "root").Links.ShouldHaveSingleItem()
            .RelationType.ShouldBe("Custom.Leaf.Blocks");
    }

    [Fact]
    public void Validate_ItemPresetLinkAlias_OverridesDefaultsAlias()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new Preset
            {
                Name = "base",
                LinkAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["blocks"] = "Custom.Base.Blocks",
                },
            },
        ]);
        ManifestDocument manifest = CreateManifest(
            Item("root", presets: ["base"], links: Links(("blocks", Targets(Local("other"))))),
            Item("other")) with
        {
            Defaults = new WorkItemTemplate
            {
                LinkAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["blocks"] = "Custom.Manifest.Blocks",
                },
            },
        };

        ValidationReport report = ManifestValidator.Validate(manifest, new PresetResolver(catalog));

        report.HasErrors.ShouldBeFalse();
        report.Items.Single(item => item.Id.LocalId == "root").Links.ShouldHaveSingleItem()
            .RelationType.ShouldBe("Custom.Base.Blocks");
    }

    [Fact]
    public void Validate_CustomReferenceNameWithDot_IsUsedDirectly()
    {
        ManifestDocument manifest = CreateManifest(
            Item("root", links: Links(("Custom.Link.Reviewed", Targets(Local("other"))))),
            Item("other"));

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeFalse();
        report.Items.Single(item => item.Id.LocalId == "root").Links.ShouldHaveSingleItem()
            .RelationType.ShouldBe("Custom.Link.Reviewed");
    }

    [Fact]
    public void Validate_ParentAlias_ResolvesIntoParentAndNotLinks()
    {
        ManifestDocument manifest = CreateManifest(
            Item("child", links: Links(("parent", Target(Local("root"))))),
            Item("root"));

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeFalse();
        ResolvedWorkItem child = report.Items.Single(item => item.Id.LocalId == "child");
        LinkTarget parent = child.Parent.ShouldNotBeNull();
        parent.LocalId.ShouldBe("root");
        parent.Id.ShouldBeNull();
        child.Links.ShouldBeEmpty();
    }

    [Fact]
    public void Validate_HierarchyReverseReference_ResolvesIntoParent()
    {
        ManifestDocument manifest = CreateManifest(
            Item("child", links: Links(("System.LinkTypes.Hierarchy-Reverse", Target(Id(77))))));

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeFalse();
        report.Items[0].Parent!.Id.ShouldBe(77);
        report.Items[0].Links.ShouldBeEmpty();
    }

    [Fact]
    public void Validate_ParentDeclaredAsSequence_ReportsParentLinkSequence()
    {
        ManifestDocument manifest = CreateManifest(
            Item("child", links: Links(("parent", Targets(Local("root"), Local("second"))))),
            Item("root"),
            Item("second"));

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        report.Issues.ShouldContain(issue => issue.Code == ValidationCodes.ParentLinkSequence);
    }

    [Fact]
    public void Validate_ReservedManifestLinkAlias_ReportsReservedLinkType()
    {
        ManifestDocument manifest = CreateManifest(Item("root")) with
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
        report.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidSchema);
    }

    [Fact]
    public void Validate_ReservedPresetLinkAliasTarget_ReportsReservedLinkType()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new Preset
            {
                Name = "base",
                LinkAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["hierarchy"] = "System.LinkTypes.Hierarchy-Reverse",
                },
            },
        ]);
        ManifestDocument manifest = CreateManifest(
            Item("root", presets: ["base"], links: Links(("related", Targets(Local("other"))))),
            Item("other"));

        ValidationReport report = ManifestValidator.Validate(manifest, new PresetResolver(catalog));

        report.HasErrors.ShouldBeTrue();
        report.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidSchema);
    }

    [Fact]
    public void Validate_NonPositiveLinkTargetIds_ReportInvalidLinkTargetId()
    {
        ManifestDocument manifest = CreateManifest(
            Item("root", links: Links(("related", Targets(Id(0), Id(-3))))));

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        report.Issues.Count(issue => issue.Code == ValidationCodes.InvalidLinkTargetId).ShouldBe(2);
    }

    [Fact]
    public void Validate_UnknownLinkTargetLocalId_ReportsUnknownLinkTarget()
    {
        ManifestDocument manifest = CreateManifest(
            Item("root", links: Links(("related", Targets(Local("ghost"))))));

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        report.Issues.ShouldContain(issue => issue.Code == ValidationCodes.UnknownLinkTarget);
    }

    [Fact]
    public void Validate_SelfLinkByLocalIdAndId_ReportsSelfLink()
    {
        ManifestDocument manifest = CreateManifest(
            Item("root", links: Links(("related", Targets(Local("root"))))),
            Item("other", tfsId: 5, links: Links(("related", Targets(Id(5))))));

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        report.Issues.Count(issue => issue.Code == ValidationCodes.SelfLink).ShouldBe(2);
    }

    [Fact]
    public void Validate_UnknownLinkTypeWithoutDot_ReportsUnknownLinkType()
    {
        ManifestDocument manifest = CreateManifest(
            Item("root", links: Links(("blocks", Targets(Local("other"))))),
            Item("other"));

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        report.Issues.ShouldContain(issue => issue.Code == ValidationCodes.UnknownLinkType);
    }

    [Fact]
    public void Validate_AliasAndCanonicalTargetInSameLinksBlock_ReportsCollision()
    {
        ManifestDocument manifest = CreateManifest(
            Item(
                "root",
                links: new Dictionary<string, LinkValue>(StringComparer.OrdinalIgnoreCase)
                {
                    ["related"] = Targets(Local("other")),
                    ["System.LinkTypes.Related"] = Targets(Local("other")),
                }),
            Item("other"));

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        report.Issues.ShouldContain(issue => issue.Code == ValidationCodes.LinkAliasCollision);
    }

    [Fact]
    public void Validate_DuplicateAndCaseVariantTargets_DeduplicateResolvedLinks()
    {
        ManifestDocument manifest = CreateManifest(
            Item("root", links: Links(("related", Targets(Local("other"), Local("OTHER"))))),
            Item("other"));

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeFalse();
        WorkItemLink link = report.Items.Single(item => item.Id.LocalId == "root").Links.ShouldHaveSingleItem();
        link.TargetLocalId.ShouldBe("other");
    }

    [Fact]
    public void Validate_ItemLinkAlias_OverridesPresetAndDefaultsAlias()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new Preset
            {
                Name = "base",
                LinkAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["blocks"] = "Custom.Base.Blocks",
                },
            },
        ]);
        ManifestDocument manifest = CreateManifest(
            new WorkItem
            {
                Id = WorkItemId.FromLocalId("root"),
                Type = "Task",
                Title = "Root",
                Presets = ["base"],
                LinkAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["blocks"] = "Custom.Item.Blocks",
                },
                Links = Links(("blocks", Targets(Local("other")))),
            },
            Item("other")) with
        {
            Defaults = new WorkItemTemplate
            {
                LinkAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["blocks"] = "Custom.Defaults.Blocks",
                },
            },
        };

        ValidationReport report = ManifestValidator.Validate(manifest, new PresetResolver(catalog));

        report.HasErrors.ShouldBeFalse();
        report.Items.Single(item => item.Id.LocalId == "root").Links.ShouldHaveSingleItem()
            .RelationType.ShouldBe("Custom.Item.Blocks");
    }

    [Fact]
    public void Validate_ReservedItemLinkAlias_ReportsInvalidSchema()
    {
        ManifestDocument manifest = CreateManifest(
            new WorkItem
            {
                Id = WorkItemId.FromLocalId("root"),
                Type = "Task",
                Title = "Root",
                LinkAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["hierarchy"] = "System.LinkTypes.Hierarchy-Reverse",
                },
            });

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        ValidationIssue issue = report.Issues.Single(candidate => candidate.Code == ValidationCodes.InvalidSchema);
        issue.Location.ShouldBe("items[0].linkAliases.hierarchy");
    }

    private static ValidationReport Validate(ManifestDocument manifest) =>
        ManifestValidator.Validate(manifest, new PresetResolver(new PresetCatalog([])));

    private static ManifestDocument CreateManifest(params WorkItem[] items) => new()
    {
        Version = "1",
        Tfs = new TfsSettings { Project = "P" },
        Items = items,
    };

    private static WorkItem Item(
        string localId,
        int? tfsId = null,
        IReadOnlyDictionary<string, LinkValue>? links = null,
        IReadOnlyList<string>? presets = null) => new()
        {
            Id = tfsId is { } id ? WorkItemId.FromTfsId(id) : WorkItemId.FromLocalId(localId),
            Type = "Task",
            Title = localId,
            Presets = presets ?? [],
            Links = links ?? new Dictionary<string, LinkValue>(StringComparer.OrdinalIgnoreCase),
        };

    private static Dictionary<string, LinkValue> Links(
        params (string LinkType, LinkValue Value)[] links)
    {
        Dictionary<string, LinkValue> result = new(StringComparer.OrdinalIgnoreCase);
        foreach ((string linkType, LinkValue value) in links)
        {
            result[linkType] = value;
        }

        return result;
    }

    private static LinkValue Target(LinkTarget target) => LinkValue.FromScalar(target);

    private static LinkValue Targets(params LinkTarget[] targets) => LinkValue.FromSequence(targets);

    private static LinkTarget Local(string localId) => new() { LocalId = localId };

    private static LinkTarget Id(int id) => new() { Id = id };
}
