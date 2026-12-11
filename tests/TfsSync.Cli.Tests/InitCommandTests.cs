using TfsSync.Core.Application;
using TfsSync.Core.Application.Html;
using TfsSync.Core.Application.Sync;
using TfsSync.Core.Domain;
using TfsSync.Core.Infrastructure.Markdown;
using TfsSync.Core.Infrastructure.Yaml;

namespace TfsSync.Cli.Tests;

public sealed class InitCommandTests
{
    private const string ManifestSchemaHint =
        "# yaml-language-server: $schema=https://raw.githubusercontent.com/fasterfish/TfsSync/main/schemas/manifest.schema.json";

    private const string PresetSchemaHint =
        "# yaml-language-server: $schema=https://raw.githubusercontent.com/fasterfish/TfsSync/main/schemas/preset.schema.json";

    [Fact]
    public void Init_Help_ListsAllOptions()
    {
        (int exitCode, string output) = CliRunner.Run("init", "--help");

        exitCode.ShouldBe(0);
        output.ShouldContain("[directory]");
        output.ShouldContain("--project");
        output.ShouldContain("--url");
        output.ShouldContain("--auth");
        output.ShouldContain("--with-presets");
        output.ShouldContain("--force");
    }

    [Fact]
    public void Init_Default_CreatesValidManifest()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();

        (int exitCode, string output) = CliRunner.Run("init", directory.Path);

        exitCode.ShouldBe(0, output);
        string manifestPath = Path.Combine(directory.Path, "manifest.yaml");
        File.Exists(manifestPath).ShouldBeTrue();
        string yaml = File.ReadAllText(manifestPath);
        yaml.ShouldStartWith(ManifestSchemaHint);
        yaml.ShouldContain("version: \"1\"");
        yaml.ShouldContain("project: \"MyProject\"");
        yaml.ShouldContain("defaults:");
        yaml.ShouldContain("description: |");
        yaml.ShouldContain("links:");
        yaml.ShouldContain("parent: feature-parent");
        LoadValidateAndPlan(manifestPath).ShouldBe(2);
    }

    [Fact]
    public void Init_WithPresets_CreatesManifestAndPresetThatValidate()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();

        (int exitCode, string output) = CliRunner.Run(
            "init",
            directory.Path,
            "--with-presets",
            "--project",
            "Demo",
            "--url",
            "https://tfs.local/tfs/DefaultCollection/",
            "--auth",
            "ntlm");

        exitCode.ShouldBe(0, output);
        string manifestPath = Path.Combine(directory.Path, "manifest.yaml");
        string presetPath = Path.Combine(directory.Path, "presets", "team.yaml");
        File.Exists(manifestPath).ShouldBeTrue();
        File.Exists(presetPath).ShouldBeTrue();

        string manifest = File.ReadAllText(manifestPath);
        manifest.ShouldContain("presetsPaths: [./presets]");
        manifest.ShouldContain("project: \"Demo\"");
        manifest.ShouldContain("url: \"https://tfs.local/tfs/DefaultCollection/\"");
        manifest.ShouldContain("auth: \"ntlm\"");

        string preset = File.ReadAllText(presetPath);
        preset.ShouldStartWith(PresetSchemaHint);
        preset.ShouldContain("name: team");
        preset.ShouldContain("htmlProfile: inline-styled");
        preset.ShouldContain("System.Tags");

        LoadValidateAndPlan(manifestPath).ShouldBe(2);
    }

    [Fact]
    public void Init_ExistingManifestWithoutForce_RefusesAndLeavesFileUntouched()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        string manifestPath = directory.WriteFile("manifest.yaml", "original: true\n");

        (int exitCode, string output) = CliRunner.Run("init", directory.Path);

        exitCode.ShouldBe(2);
        output.ShouldContain("already exists");
        output.ShouldContain("--force");
        File.ReadAllText(manifestPath).ShouldBe("original: true\n");
    }

    [Fact]
    public void Init_ExistingPresetWithoutForce_RefusesAndLeavesFileUntouched()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        string presetPath = directory.WriteFile("presets/team.yaml", "name: original\n");

        (int exitCode, string output) = CliRunner.Run("init", directory.Path, "--with-presets");

        exitCode.ShouldBe(2);
        output.ShouldContain("team.yaml");
        output.ShouldContain("--force");
        File.ReadAllText(presetPath).ShouldBe("name: original\n");
        File.Exists(Path.Combine(directory.Path, "manifest.yaml")).ShouldBeFalse();
    }

    [Fact]
    public void Init_Force_OverwritesExistingFiles()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        string manifestPath = directory.WriteFile("manifest.yaml", "original: true\n");
        string presetPath = directory.WriteFile("presets/team.yaml", "name: original\n");

        (int exitCode, string output) = CliRunner.Run(
            "init",
            directory.Path,
            "--with-presets",
            "--force");

        exitCode.ShouldBe(0, output);
        File.ReadAllText(manifestPath).ShouldStartWith(ManifestSchemaHint);
        File.ReadAllText(presetPath).ShouldStartWith(PresetSchemaHint);
        LoadValidateAndPlan(manifestPath).ShouldBe(2);
    }

    [Theory]
    [InlineData("https://dev.azure.com/org/Project")]
    [InlineData("not-a-url")]
    [InlineData("https://tfs.local/tfs/DefaultCollection/?x=1")]
    public void Init_InvalidUrl_ReturnsInvalidInputAndWritesNothing(string value)
    {
        using TemporaryDirectory directory = new TemporaryDirectory();

        (int exitCode, string output) = CliRunner.Run("init", directory.Path, "--url", value);

        exitCode.ShouldBe(2, output);
        File.Exists(Path.Combine(directory.Path, "manifest.yaml")).ShouldBeFalse();
    }

    [Fact]
    public void Init_UnsupportedAuth_ReturnsInvalidInputAndWritesNothing()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();

        (int exitCode, string output) = CliRunner.Run("init", directory.Path, "--auth", "bearer");

        exitCode.ShouldBe(2);
        output.ShouldContain("not supported");
        File.Exists(Path.Combine(directory.Path, "manifest.yaml")).ShouldBeFalse();
    }

    [Fact]
    public void Init_BlankProject_ReturnsInvalidInputAndWritesNothing()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();

        (int exitCode, string output) = CliRunner.Run("init", directory.Path, "--project", " ");

        exitCode.ShouldBe(2);
        output.ShouldContain("must not be blank");
        File.Exists(Path.Combine(directory.Path, "manifest.yaml")).ShouldBeFalse();
    }

    private static int LoadValidateAndPlan(string manifestPath)
    {
        Result<ManifestDocument> manifestResult = new ManifestLoader().Load(manifestPath);
        manifestResult.IsSuccess.ShouldBeTrue();

        Result<PresetCatalog> catalogResult = new PresetLoader().LoadForManifest(manifestResult.Value);
        catalogResult.IsSuccess.ShouldBeTrue();

        ValidationReport report = ManifestValidator.Validate(
            manifestResult.Value,
            new PresetResolver(catalogResult.Value));

        report.HasErrors.ShouldBeFalse();
        report.Issues.ShouldBeEmpty();

        Result<SyncPlan> plan = SyncPlanner.Create(
            report.Items,
            project: null,
            new MarkdownCanonicalizer(new HtmlTransformer()));
        plan.IsSuccess.ShouldBeTrue();
        return report.Items.Count;
    }
}
