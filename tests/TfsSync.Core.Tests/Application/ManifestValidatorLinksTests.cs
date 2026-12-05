using TfsSync.Core.Application;
using TfsSync.Core.Domain;

namespace TfsSync.Core.Tests.Application;

public sealed class ManifestValidatorLinksTests
{
    [Fact]
    public void Validate_BuiltInAlias_ResolvesRelationTypeAndCanonicalTargetKey()
    {
        ManifestDocument manifest = CreateManifest(
            Item("root", id: 1, links: Links("related", Key("other"))),
            Item("other", id: 2));

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeFalse();
        WorkItemLink link = report.Items.Single(item => item.Key == "root").Links.ShouldHaveSingleItem();
        link.RelationType.ShouldBe("System.LinkTypes.Related");
        link.TargetKey.ShouldBe("other");
        link.TargetId.ShouldBeNull();
    }

    [Fact]
    public void Validate_PresetLinkAliasInheritance_ChildPresetOverridesParent()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new PresetDocument
            {
                Name = "base",
                LinkAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["blocks"] = "Custom.Base.Blocks",
                },
            },
            new PresetDocument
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
            Item("root", id: 1, presets: ["leaf"], links: Links("blocks", Key("other"))),
            Item("other", id: 2));

        ValidationReport report = ManifestValidator.Validate(manifest, new PresetResolver(catalog));

        report.HasErrors.ShouldBeFalse();
        report.Items.Single(item => item.Key == "root").Links.ShouldHaveSingleItem()
            .RelationType.ShouldBe("Custom.Leaf.Blocks");
    }

    [Fact]
    public void Validate_ManifestLinkAlias_OverridesPresetAlias()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new PresetDocument
            {
                Name = "base",
                LinkAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["blocks"] = "Custom.Base.Blocks",
                },
            },
        ]);
        ManifestDocument manifest = CreateManifest(
            Item("root", id: 1, presets: ["base"], links: Links("blocks", Key("other"))),
            Item("other", id: 2)) with
        {
            Defaults = new ManifestDefaults
            {
                LinkAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["blocks"] = "Custom.Manifest.Blocks",
                },
            },
        };

        ValidationReport report = ManifestValidator.Validate(manifest, new PresetResolver(catalog));

        report.HasErrors.ShouldBeFalse();
        report.Items.Single(item => item.Key == "root").Links.ShouldHaveSingleItem()
            .RelationType.ShouldBe("Custom.Manifest.Blocks");
    }

    [Fact]
    public void Validate_CustomReferenceNameWithDot_IsUsedDirectly()
    {
        ManifestDocument manifest = CreateManifest(
            Item("root", id: 1, links: Links("Custom.Link.Reviewed", Key("other"))),
            Item("other", id: 2));

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeFalse();
        report.Items.Single(item => item.Key == "root").Links.ShouldHaveSingleItem()
            .RelationType.ShouldBe("Custom.Link.Reviewed");
    }

    [Fact]
    public void Validate_ReservedParentLinkTypes_ReportReservedLinkType()
    {
        ManifestDocument manifest = CreateManifest(
            Item("root", id: 1, links: Links("parent", Key("other"))),
            Item("other", id: 2, links: Links("System.LinkTypes.Hierarchy-Reverse", Key("root"))));

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        report.Issues.Count(issue => issue.Code == ValidationCodes.ReservedLinkType).ShouldBe(2);
    }

    [Fact]
    public void Validate_ReservedManifestLinkAlias_ReportsReservedLinkType()
    {
        ManifestDocument manifest = CreateManifest(Item("root", id: 1)) with
        {
            Defaults = new ManifestDefaults
            {
                LinkAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["parent"] = "System.LinkTypes.Related",
                },
            },
        };

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        report.Issues.ShouldContain(issue => issue.Code == ValidationCodes.ReservedLinkType);
    }

    [Fact]
    public void Validate_ReservedPresetLinkAliasTarget_ReportsReservedLinkType()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new PresetDocument
            {
                Name = "base",
                LinkAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["hierarchy"] = "System.LinkTypes.Hierarchy-Reverse",
                },
            },
        ]);
        ManifestDocument manifest = CreateManifest(
            Item("root", id: 1, presets: ["base"], links: Links("related", Key("other"))),
            Item("other", id: 2));

        ValidationReport report = ManifestValidator.Validate(manifest, new PresetResolver(catalog));

        report.HasErrors.ShouldBeTrue();
        report.Issues.ShouldContain(issue => issue.Code == ValidationCodes.ReservedLinkType);
    }

    [Fact]
    public void Validate_NonPositiveLinkTargetIds_ReportInvalidLinkTargetId()
    {
        ManifestDocument manifest = CreateManifest(
            Item("root", id: 1, links: Links("related", Id(0), Id(-3))),
            Item("other", id: 2));

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        report.Issues.Count(issue => issue.Code == ValidationCodes.InvalidLinkTargetId).ShouldBe(2);
    }

    [Fact]
    public void Validate_UnknownLinkTargetKey_ReportsUnknownLinkTarget()
    {
        ManifestDocument manifest = CreateManifest(
            Item("root", id: 1, links: Links("related", Key("ghost"))));

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        report.Issues.ShouldContain(issue => issue.Code == ValidationCodes.UnknownLinkTarget);
    }

    [Fact]
    public void Validate_SelfLinkByKeyAndId_ReportsSelfLink()
    {
        ManifestDocument manifest = CreateManifest(
            Item("root", id: 5, links: Links("related", Key("root"), Id(5))));

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        report.Issues.Count(issue => issue.Code == ValidationCodes.SelfLink).ShouldBe(2);
    }

    [Fact]
    public void Validate_UnknownLinkTypeWithoutDot_ReportsUnknownLinkType()
    {
        ManifestDocument manifest = CreateManifest(
            Item("root", id: 1, links: Links("blocks", Key("other"))),
            Item("other", id: 2));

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
                id: 1,
                links: new Dictionary<string, IReadOnlyList<WorkItemLinkTarget>>(StringComparer.OrdinalIgnoreCase)
                {
                    ["related"] = [Key("other")],
                    ["System.LinkTypes.Related"] = [Key("other")],
                }),
            Item("other", id: 2));

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeTrue();
        report.Issues.ShouldContain(issue => issue.Code == ValidationCodes.LinkAliasCollision);
    }

    [Fact]
    public void Validate_DuplicateAndCaseVariantTargets_DeduplicateResolvedLinks()
    {
        ManifestDocument manifest = CreateManifest(
            Item("root", id: 1, links: Links("related", Key("other"), Key("OTHER"))),
            Item("other", id: 2));

        ValidationReport report = Validate(manifest);

        report.HasErrors.ShouldBeFalse();
        WorkItemLink link = report.Items.Single(item => item.Key == "root").Links.ShouldHaveSingleItem();
        link.TargetKey.ShouldBe("other");
    }

    private static ValidationReport Validate(ManifestDocument manifest) =>
        ManifestValidator.Validate(manifest, new PresetResolver(new PresetCatalog([])));

    private static ManifestDocument CreateManifest(params WorkItemNode[] items) => new()
    {
        Version = "1",
        Tfs = new TfsSettings { Project = "P" },
        Items = items,
    };

    private static WorkItemNode Item(
        string key,
        int? id = null,
        IReadOnlyDictionary<string, IReadOnlyList<WorkItemLinkTarget>>? links = null,
        IReadOnlyList<string>? presets = null) => new()
        {
            Key = key,
            Id = id,
            Presets = presets ?? [],
            Links = links ?? new Dictionary<string, IReadOnlyList<WorkItemLinkTarget>>(StringComparer.OrdinalIgnoreCase),
        };

    private static Dictionary<string, IReadOnlyList<WorkItemLinkTarget>> Links(
        string linkType,
        params WorkItemLinkTarget[] targets) =>
        new Dictionary<string, IReadOnlyList<WorkItemLinkTarget>>(StringComparer.OrdinalIgnoreCase)
        {
            [linkType] = targets,
        };

    private static WorkItemLinkTarget Key(string key) => new() { Key = key };

    private static WorkItemLinkTarget Id(int id) => new() { Id = id };
}
