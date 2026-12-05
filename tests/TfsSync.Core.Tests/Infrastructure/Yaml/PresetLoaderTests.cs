using TfsSync.Core.Application;
using TfsSync.Core.Domain;
using TfsSync.Core.Infrastructure.Yaml;
using TfsSync.Core.Tests.TestSupport;

namespace TfsSync.Core.Tests.Infrastructure.Yaml;

public sealed class PresetLoaderTests
{
    private static readonly PresetLoader Loader = new();

    [Fact]
    public void Parse_ValidPreset_MapsEveryProperty()
    {
        const string yaml = """
            name: backend-task
            extends:
              - base
              - shared
            workItemType: Task
            htmlProfile: inline-styled
            fields:
              Microsoft.VSTS.Common.Priority: 2
              Custom.Flag: true
            tags: backend
            """;

        Result<PresetDocument> result = Loader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        PresetDocument preset = result.Value;
        preset.Name.ShouldBe("backend-task");
        preset.Extends.ShouldBe(["base", "shared"], ignoreOrder: false);
        preset.WorkItemType.ShouldBe("Task");
        preset.HtmlProfile.ShouldBe("inline-styled");
        preset.Fields["Microsoft.VSTS.Common.Priority"].ShouldBe("2");
        preset.Fields["Custom.Flag"].ShouldBe("true");
        preset.Tags.ShouldBe(["backend"], ignoreOrder: false);
    }

    [Fact]
    public void Parse_FieldAliases_MapsAliasesAndPreservesRawFieldKeys()
    {
        const string yaml = """
            name: backend-task
            fieldAliases:
              priority: Microsoft.VSTS.Common.Priority
              area: " System.AreaPath "
            fields:
              priority: 2
            """;

        Result<PresetDocument> result = Loader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        PresetDocument preset = result.Value;
        preset.FieldAliases["priority"].ShouldBe("Microsoft.VSTS.Common.Priority");
        preset.FieldAliases["AREA"].ShouldBe("System.AreaPath");
        preset.Fields.ContainsKey("priority").ShouldBeTrue();
        preset.Fields.ContainsKey("Microsoft.VSTS.Common.Priority").ShouldBeFalse();
    }

    [Fact]
    public void Parse_BlankFieldAliasName_ReportsSchemaError()
    {
        const string yaml = """
            name: backend-task
            fieldAliases:
              "": Microsoft.VSTS.Common.Priority
            """;

        Result<PresetDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidSchema);
    }

    [Fact]
    public void Parse_BlankFieldAliasTarget_ReportsSchemaError()
    {
        const string yaml = """
            name: backend-task
            fieldAliases:
              priority: "   "
            """;

        Result<PresetDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidSchema);
    }

    [Fact]
    public void Parse_NonScalarFieldAliasTarget_ReportsSchemaError()
    {
        const string yaml = """
            name: backend-task
            fieldAliases:
              priority:
                nested: Microsoft.VSTS.Common.Priority
            """;

        Result<PresetDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidSchema);
    }

    [Fact]
    public void Parse_ScalarExtendsAndDuplicateParents_NormalizesAndDeduplicates()
    {
        const string yaml = """
            name: leaf
            extends: [base, Base]
            """;

        Result<PresetDocument> result = Loader.Parse(yaml);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Extends.ShouldBe(["base"], ignoreOrder: false);
    }

    [Fact]
    public void Parse_MissingName_ReportsSchemaError()
    {
        const string yaml = """
            workItemType: Task
            """;

        Result<PresetDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidSchema);
    }

    [Fact]
    public void Parse_MalformedYaml_ReportsInvalidYaml()
    {
        const string yaml = "name: [unclosed";

        Result<PresetDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidYaml);
    }

    [Fact]
    public void Parse_DuplicateMappingKeys_ReportsInvalidYaml()
    {
        const string yaml = """
            name: base
            fields:
              System.Title: first
              System.Title: second
            """;

        Result<PresetDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidYaml);
    }

    [Fact]
    public void Parse_NonScalarFieldValue_ReportsSchemaError()
    {
        const string yaml = """
            name: base
            fields:
              System.Title:
                nested: value
            """;

        Result<PresetDocument> result = Loader.Parse(yaml);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidSchema);
    }

    [Fact]
    public void LoadFile_MissingFile_ReportsInvalidYaml()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();

        Result<PresetDocument> result = Loader.LoadFile(Path.Combine(directory.Path, "none.yaml"));

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.InvalidYaml);
    }

    [Fact]
    public void LoadDirectories_LoadsYamlAndYmlFilesOnly()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        directory.WriteFile("base.yaml", "name: base\nworkItemType: Feature\n");
        directory.WriteFile("task.yml", "name: task\nextends: base\n");
        directory.WriteFile("notes.txt", "name: ignored\n");

        Result<PresetCatalog> result = Loader.LoadDirectories([directory.Path]);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Count.ShouldBe(2);
        result.Value.TryGet("base", out PresetDocument? basePreset).ShouldBeTrue();
        basePreset.ShouldNotBeNull();
        basePreset.WorkItemType.ShouldBe("Feature");
    }

    [Fact]
    public void LoadDirectories_MissingDirectory_ReportsMissingPresetDirectory()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();

        Result<PresetCatalog> result = Loader.LoadDirectories(
            [Path.Combine(directory.Path, "does-not-exist")]);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.MissingPresetDirectory);
    }

    [Fact]
    public void LoadDirectories_DuplicatePresetNames_ReportsDuplicatePreset()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        directory.WriteFile("one.yaml", "name: base\n");
        directory.WriteFile("two.yaml", "name: BASE\n");

        Result<PresetCatalog> result = Loader.LoadDirectories([directory.Path]);

        result.IsFailure.ShouldBeTrue();
        result.Issues.ShouldContain(issue => issue.Code == ValidationCodes.DuplicatePreset);
    }
}
