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
    public void Parse_Defaults_MapsTemplateBodyShape()
    {
        const string yaml = """
            version: "1"
            defaults:
              presets: [base]
              type: Task
              title: Default title
              description: "# Default"
              htmlProfile: plain
              fields:
                priority: 2
                System.Tags: [alpha, beta]
              links:
                parent: 4242
              fieldAliases:
                priority: Microsoft.VSTS.Common.Priority
              linkAliases:
                blocks: Custom.Link.Blocks
            items: []
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        WorkItemTemplate defaults = result.Value.Defaults;
        defaults.Presets.ShouldBe(["base"], ignoreOrder: false);
        defaults.Type.ShouldBe("Task");
        defaults.Title.ShouldBe("Default title");
        defaults.Description.ShouldBe("# Default");
        defaults.HtmlProfile.ShouldBe("plain");
        defaults.Fields["priority"].Scalar.ShouldBe("2");
        defaults.Fields["System.Tags"].Values.ShouldBe(["alpha", "beta"], ignoreOrder: false);
        LinkValue parent = defaults.Links["parent"];
        parent.Target.ShouldNotBeNull();
        parent.Target.Id.ShouldBe(4242);
        defaults.FieldAliases["priority"].ShouldBe("Microsoft.VSTS.Common.Priority");
        defaults.LinkAliases["blocks"].ShouldBe("Custom.Link.Blocks");
    }

    [Fact]
    public void Parse_RemovedLegacyDefaultsProperties_AreRejectedWithReplacementHints()
    {
        const string yaml = """
            version: "1"
            defaults:
              tags: [alpha]
              assignedTo: user@example.com
              areaPath: MyProject\Area
              iterationPath: MyProject\Sprint
              state: Active
              descriptionMarkdown: "# Legacy"
            items: []
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldAllBe(issue => issue.Code == ValidationCodes.InvalidSchema);
        result.Issues.ShouldContain(issue =>
            issue.Code == ValidationCodes.InvalidSchema &&
            issue.Message.Contains("'tags' was removed", StringComparison.Ordinal) &&
            issue.Location!.Contains("defaults.tags", StringComparison.Ordinal));
        result.Issues.ShouldContain(issue => issue.Message.Contains("'assignedTo' was removed", StringComparison.Ordinal));
        result.Issues.ShouldContain(issue => issue.Message.Contains("'areaPath' was removed", StringComparison.Ordinal));
        result.Issues.ShouldContain(issue => issue.Message.Contains("'iterationPath' was removed", StringComparison.Ordinal));
        result.Issues.ShouldContain(issue => issue.Message.Contains("'state' was removed", StringComparison.Ordinal));
        result.Issues.ShouldContain(issue =>
            issue.Message.Contains("'descriptionMarkdown' was removed", StringComparison.Ordinal) &&
            issue.Message.Contains("rename it to 'description'", StringComparison.Ordinal));
    }

    [Fact]
    public void Parse_DefaultsDescriptionMarkdown_ReportsRenameHint()
    {
        const string yaml = """
            version: "1"
            defaults:
              descriptionMarkdown: "# Legacy"
            items: []
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue =>
            issue.Code == ValidationCodes.InvalidSchema &&
            issue.Message.Contains("rename it to 'description'", StringComparison.Ordinal) &&
            issue.Location!.Contains("defaults.descriptionMarkdown", StringComparison.Ordinal));
    }

    [Fact]
    public void Parse_DefaultsPolicies_MapInheritAndReconcileModes()
    {
        const string yaml = """
            version: "1"
            defaults:
              inherit:
                fields:
                  System.Tags: override
                links:
                  default: override
                  related: extend
              reconcile:
                fields:
                  System.Tags: replace
                links:
                  related: replace
            items: []
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        WorkItemTemplate defaults = result.Value.Defaults;
        defaults.Inherit.GetField("System.Tags").ShouldBe(InheritMode.Override);
        defaults.Inherit.GetField("Custom.Priority").ShouldBe(InheritMode.Extend);
        defaults.Inherit.GetLink("related").ShouldBe(InheritMode.Extend);
        defaults.Inherit.GetLink("child").ShouldBe(InheritMode.Override);
        defaults.Reconcile.GetField("System.Tags").ShouldBe(ReconcileMode.Replace);
        defaults.Reconcile.GetField("Custom.Priority").ShouldBe(ReconcileMode.Append);
        defaults.Reconcile.GetLink("related").ShouldBe(ReconcileMode.Replace);
        defaults.Reconcile.GetLink("child").ShouldBe(ReconcileMode.Append);
    }

    [Fact]
    public void Parse_DefaultsInvalidPolicyMode_ReportsInvalidSchema()
    {
        const string yaml = """
            version: "1"
            defaults:
              inherit:
                fields:
                  System.Tags: merge
            items: []
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue =>
            issue.Code == ValidationCodes.InvalidSchema &&
            issue.Location!.Contains("defaults.inherit.fields.System.Tags", StringComparison.Ordinal));
    }

    [Fact]
    public void Parse_DefaultsInvalidPolicyKey_ReportsInvalidSchema()
    {
        const string yaml = """
            version: "1"
            defaults:
              reconcile:
                links:
                  "": replace
            items: []
            """;

        Result<ManifestDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue =>
            issue.Code == ValidationCodes.InvalidSchema &&
            issue.Location!.Contains("defaults.reconcile.links", StringComparison.Ordinal));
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
