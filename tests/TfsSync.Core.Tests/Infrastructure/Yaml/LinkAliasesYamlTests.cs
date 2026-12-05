using TfsSync.Core.Domain;
using TfsSync.Core.Infrastructure.Yaml;

namespace TfsSync.Core.Tests.Infrastructure.Yaml;

public sealed class LinkAliasesYamlTests
{
    private static readonly PresetLoader PresetLoader = new();
    private static readonly ManifestLoader ManifestLoader = new();

    [Fact]
    public void ParsePreset_LinkAliases_MapsAliasToRelationReferenceName()
    {
        const string yaml = """
            name: base
            linkAliases:
              blockedBy: System.LinkTypes.Dependency-Reverse
              reviewedBy: " Custom.Link.ReviewedBy "
            """;

        Result<IReadOnlyList<PresetDocument>> result = PresetLoader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        PresetDocument preset = result.Value.ShouldHaveSingleItem();
        preset.LinkAliases["blockedBy"].ShouldBe("System.LinkTypes.Dependency-Reverse");
        preset.LinkAliases["reviewedBy"].ShouldBe("Custom.Link.ReviewedBy");
    }

    [Fact]
    public void ParseManifest_LinkAliases_MapsAliasToRelationReferenceName()
    {
        const string yaml = """
            version: "1"
            defaults:
              linkAliases:
                blockedBy: System.LinkTypes.Dependency-Reverse
            items: []
            """;

        Result<ManifestDocument> result = ManifestLoader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Defaults.LinkAliases["blockedBy"].ShouldBe("System.LinkTypes.Dependency-Reverse");
    }

    [Fact]
    public void ParsePreset_BlankLinkAliasTarget_ReportsSchemaError()
    {
        const string yaml = """
            name: base
            linkAliases:
              blockedBy: "   "
            """;

        Result<IReadOnlyList<PresetDocument>> result = PresetLoader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidSchema);
    }

    [Fact]
    public void ParseManifest_BlankLinkAliasName_ReportsSchemaError()
    {
        const string yaml = """
            version: "1"
            defaults:
              linkAliases:
                "": System.LinkTypes.Related
            items: []
            """;

        Result<ManifestDocument> result = ManifestLoader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidSchema);
    }
}
