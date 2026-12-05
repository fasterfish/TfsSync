using TfsSync.Core.Domain;
using TfsSync.Core.Infrastructure.Yaml;

namespace TfsSync.Core.Tests.Infrastructure.Yaml;

public sealed class ManifestDefaultsTests
{
    private static readonly ManifestLoader Loader = new();

    [Fact]
    public void Parse_Defaults_MapsConnectionAndWriteBackSettings()
    {
        const string yaml = """
            version: "1"
            defaults:
              project: P
              url: "https://tfs.company.local/tfs/DefaultCollection/"
              auth: ntlm
              apiVersion: "5.1"
              writeBack: true
            items: []
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        ManifestDefaults defaults = result.Value.Defaults;
        defaults.Project.ShouldBe("P");
        defaults.Url.ShouldBe("https://tfs.company.local/tfs/DefaultCollection/");
        defaults.Auth.ShouldBe("ntlm");
        defaults.ApiVersion.ShouldBe("5.1");
        defaults.WriteBack.ShouldBeTrue();
    }

    [Fact]
    public void Parse_Defaults_MapsPresetsAndType()
    {
        const string yaml = """
            version: "1"
            defaults:
              project: P
              presets: [base, shared, Base]
              type: Task
            items: []
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        ManifestDefaults defaults = result.Value.Defaults;
        defaults.Presets.ShouldBe(["base", "shared"], ignoreOrder: false);
        defaults.Type.ShouldBe("Task");
    }

    [Fact]
    public void Parse_NonScalarDefaultsPreset_ReportsInvalidSchema()
    {
        const string yaml = """
            version: "1"
            defaults:
              project: P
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
    public void Parse_WriteBackMissing_DefaultsToFalse()
    {
        const string yaml = """
            version: "1"
            defaults:
              project: P
            items: []
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.Value.Defaults.WriteBack.ShouldBeFalse();
    }

    [Fact]
    public void Parse_NonBooleanWriteBack_ReportsInvalidSchema()
    {
        const string yaml = """
            version: "1"
            defaults:
              project: P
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
            defaults:
              project: P
              writeBack:
            items: []
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidSchema);
    }

    [Fact]
    public void Parse_NullPatInDefaults_ReportsInvalidSchema()
    {
        const string yaml = """
            version: "1"
            defaults:
              project: P
              pat:
            items: []
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidSchema);
    }

    [Fact]
    public void Parse_PatInDefaults_ReportsInvalidSchema()
    {
        const string yaml = """
            version: "1"
            defaults:
              project: P
              pat: secret
            items: []
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        ValidationIssue issue = result.Issues.Single(candidate => candidate.Code == ValidationCodes.InvalidSchema);
        issue.Message.ShouldContain("TFS_PAT");
        issue.Location!.ShouldContain("defaults.pat");
    }
}
