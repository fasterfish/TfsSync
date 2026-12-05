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
            new PresetDocument
            {
                Name = "base",
                LinkAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["blocks"] = "Custom.Base.Blocks",
                    ["reviewedBy"] = "Custom.Review",
                },
            },
            new PresetDocument
            {
                Name = "leaf",
                Presets = ["base"],
                LinkAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["BLOCKS"] = "Custom.Leaf.Blocks",
                },
            },
        ]);

        Result<PresetDocument> result = new PresetResolver(catalog).Resolve("leaf");

        result.IsSuccess.ShouldBeTrue();
        PresetDocument preset = result.Value;
        preset.LinkAliases.Count.ShouldBe(2);
        preset.LinkAliases["blocks"].ShouldBe("Custom.Leaf.Blocks");
        preset.LinkAliases["REVIEWEDBY"].ShouldBe("Custom.Review");
    }

    [Fact]
    public void Resolve_ReservedLinkAliasTarget_ReportsReservedLinkType()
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

        Result<PresetDocument> result = new PresetResolver(catalog).Resolve("base");

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.ReservedLinkType);
    }
}
