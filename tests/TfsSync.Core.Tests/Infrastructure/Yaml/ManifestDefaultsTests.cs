using TfsSync.Core.Domain;
using TfsSync.Core.Infrastructure.Yaml;

namespace TfsSync.Core.Tests.Infrastructure.Yaml;

public sealed class ManifestDefaultsTests
{
    private static readonly ManifestLoader Loader = new();

    [Fact]
    public void Parse_Tfs_MapsConnectionAndProjectSettings()
    {
        const string yaml = """
            version: "1"
            tfs:
              url: "https://tfs.company.local/tfs/DefaultCollection/"
              auth: ntlm
              apiVersion: "5.1"
              project: P
            items: []
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        TfsSettings tfs = result.Value.Tfs;
        tfs.Url.ShouldBe("https://tfs.company.local/tfs/DefaultCollection/");
        tfs.Auth.ShouldBe("ntlm");
        tfs.ApiVersion.ShouldBe("5.1");
        tfs.Project.ShouldBe("P");
    }

    [Fact]
    public void Parse_PatInTfs_ReportsInvalidSchema()
    {
        const string yaml = """
            version: "1"
            tfs:
              project: P
              pat: secret
            items: []
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        ValidationIssue issue = result.Issues.Single(candidate => candidate.Code == ValidationCodes.InvalidSchema);
        issue.Code.ShouldBe("TFSSYNC1001");
        issue.Message.ShouldContain("TFS_PAT");
        issue.Location!.ShouldContain("tfs.pat");
    }

    [Fact]
    public void Parse_NullPatInTfs_ReportsInvalidSchema()
    {
        const string yaml = """
            version: "1"
            tfs:
              project: P
              pat:
            items: []
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidSchema);
    }

    [Fact]
    public void Parse_RootWriteBack_IsMapped()
    {
        const string yaml = """
            version: "1"
            tfs:
              project: P
            writeBack: true
            items: []
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        result.Value.WriteBack.ShouldBeTrue();
        result.Value.Defaults.ShouldNotBeNull();
    }

    [Fact]
    public void Parse_WriteBackMissing_DefaultsToFalse()
    {
        const string yaml = """
            version: "1"
            tfs:
              project: P
            items: []
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.Value.WriteBack.ShouldBeFalse();
    }

    [Fact]
    public void Parse_NonBooleanWriteBack_ReportsInvalidSchema()
    {
        const string yaml = """
            version: "1"
            writeBack: maybe
            items: []
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidSchema);
        result.Issues.ShouldContain(issue => issue.Location!.Contains("writeBack", StringComparison.Ordinal));
    }

    [Fact]
    public void Parse_NullWriteBack_ReportsInvalidSchema()
    {
        const string yaml = """
            version: "1"
            writeBack:
            items: []
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidSchema);
    }

    [Fact]
    public void Parse_Defaults_MapsPresetBodyShape()
    {
        const string yaml = """
            version: "1"
            defaults:
              presets: [base]
              type: Task
              htmlProfile: plain
              fields:
                priority: 2
              fieldAliases:
                priority: Microsoft.VSTS.Common.Priority
              linkAliases:
                blocks: Custom.Link.Blocks
              tags: [alpha, beta]
            items: []
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        ManifestDefaults defaults = result.Value.Defaults;
        defaults.Presets.ShouldBe(["base"], ignoreOrder: false);
        defaults.Type.ShouldBe("Task");
        defaults.HtmlProfile.ShouldBe("plain");
        defaults.Fields["priority"].ShouldBe("2");
        defaults.FieldAliases["priority"].ShouldBe("Microsoft.VSTS.Common.Priority");
        defaults.LinkAliases["blocks"].ShouldBe("Custom.Link.Blocks");
        defaults.Tags.ShouldBe(["alpha", "beta"], ignoreOrder: false);
    }

    [Fact]
    public void Parse_NonScalarDefaultsPreset_ReportsInvalidSchema()
    {
        const string yaml = """
            version: "1"
            defaults:
              presets:
                nested: value
            items: []
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue =>
            issue.Code == ValidationCodes.InvalidSchema &&
            issue.Location!.Contains("defaults.presets", StringComparison.Ordinal));
    }

    [Fact]
    public void Parse_InvalidDefaultsFieldAlias_ReportsInvalidSchema()
    {
        const string yaml = """
            version: "1"
            defaults:
              fieldAliases:
                priority: "   "
            items: []
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue =>
            issue.Code == ValidationCodes.InvalidSchema &&
            issue.Location!.Contains("defaults.fieldAliases", StringComparison.Ordinal));
    }
}
