using TfsSync.Core.Application;
using TfsSync.Core.Domain;

namespace TfsSync.Core.Tests.Application;

public sealed class LinkAliasResolutionTests
{
    [Fact]
    public void Resolve_LinkAliasesInheritFromParentsAndChildOverridesCaseInsensitively()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new Preset
            {
                Name = "base",
                LinkAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["blocks"] = "Custom.Base.Blocks",
                    ["reviewedBy"] = "Custom.Review",
                },
            },
            new Preset
            {
                Name = "leaf",
                Presets = ["base"],
                LinkAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["BLOCKS"] = "Custom.Leaf.Blocks",
                },
            },
        ]);

        Result<Preset> result = new PresetResolver(catalog).Resolve("leaf");

        result.IsSuccess.ShouldBeTrue();
        Preset preset = result.Value;
        preset.LinkAliases["blocks"].ShouldBe("Custom.Leaf.Blocks");
        preset.LinkAliases["REVIEWEDBY"].ShouldBe("Custom.Review");
        preset.LinkAliases["related"].ShouldBe("System.LinkTypes.Related");
    }

    [Fact]
    public void Resolve_ParentLinkAliasName_ReportsReservedLinkType()
    {
        PresetCatalog catalog = new PresetCatalog(
        [
            new Preset
            {
                Name = "base",
                LinkAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["parent"] = "Custom.ParentLink",
                },
            },
        ]);

        Result<Preset> result = new PresetResolver(catalog).Resolve("base");

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.ReservedLinkType);
    }

    [Fact]
    public void Resolve_ReservedLinkAliasTarget_ReportsReservedLinkType()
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

        Result<Preset> result = new PresetResolver(catalog).Resolve("base");

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.ReservedLinkType);
    }
}
