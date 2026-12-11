using System.Text.Json;

namespace TfsSync.Cli.Tests;

public sealed class VariableOverrideTests
{
    [Theory]
    [InlineData("validate")]
    [InlineData("apply")]
    [InlineData("render-html")]
    public void Help_ListsVarOption(string command)
    {
        (int exitCode, string output) = CliRunner.Run(command, "--help");

        exitCode.ShouldBe(0);
        output.ShouldContain("--var");
        output.ShouldContain("KEY=VALUE");
    }

    [Fact]
    public void Validate_OverridesDefaultsAndSuppliesVariables()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        string manifest = WriteManifest(
            directory,
            """
            version: "1"
            vars:
              sprint: Sprint-1
              owner: Default
            tfs:
              project: P
            items:
              - id: root
                type: Task
                title: "{{sprint}} by {{owner}}"
            """);

        (int exitCode, string output) = CliRunner.Run(
            "validate",
            manifest,
            "--var",
            "sprint=Sprint-42",
            "--var",
            "owner=Alice");

        exitCode.ShouldBe(0, output);
        output.ShouldContain("Validation succeeded");
    }

    [Fact]
    public void Validate_MissingVariable_ReportsUndefinedVariable()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        string manifest = WriteManifest(
            directory,
            """
            version: "1"
            tfs:
              project: P
            items:
              - id: root
                type: Task
                title: "{{missing}}"
            """);

        (int exitCode, string output) = CliRunner.Run("validate", manifest);

        exitCode.ShouldBe(2);
        output.ShouldContain("TFSSYNC1029");
    }

    [Theory]
    [InlineData("noequals")]
    [InlineData("1bad=x")]
    [InlineData("=value")]
    public void Validate_MalformedVar_ReportsInvalidVariable(string assignment)
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        string manifest = WriteManifest(
            directory,
            """
            version: "1"
            tfs:
              project: P
            items:
              - id: root
                type: Task
                title: Root
            """);

        (int exitCode, string output) = CliRunner.Run("validate", manifest, "--var", assignment);

        exitCode.ShouldBe(2);
        output.ShouldContain("TFSSYNC1030");
        output.ShouldContain("Invalid --var argument");
    }

    [Theory]
    [InlineData("filter=a=b")]
    [InlineData("empty=")]
    public void Validate_ValuesMayContainEqualsOrBeEmpty(string assignment)
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        string key = assignment[..assignment.IndexOf('=', StringComparison.Ordinal)];
        string manifest = directory.WriteFile(
            "manifest.yaml",
            "version: \"1\"\n"
            + "tfs:\n"
            + "  project: P\n"
            + "items:\n"
            + "  - id: root\n"
            + "    type: Task\n"
            + "    title: \"x{{" + key + "}}y\"\n");

        (int exitCode, string output) = CliRunner.Run("validate", manifest, "--var", assignment);

        exitCode.ShouldBe(0, output);
    }

    [Fact]
    public void Apply_DryRun_Json_UsesInterpolatedVariables()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        directory.WriteFile("notes.txt", "attachment");
        string manifest = WriteManifest(
            directory,
            """
            version: "1"
            vars:
              sprint: Sprint-1
              owner: Default
              project: DefaultProject
              tag: default-tag
              attach: notes.txt
            tfs:
              project: "{{project}}"
              url: "{{server}}"
            items:
              - id: root
                type: Task
                title: "{{sprint}} {{owner}}"
                fields:
                  System.Tags:
                    - "{{tag}}"
                attachments:
                  - path: "./{{attach}}"
            """);

        (int exitCode, string output) = RunWithoutConnectionEnvironment(() => CliRunner.Run(
            "apply",
            manifest,
            "--dry-run",
            "--json",
            "--var",
            "sprint=Sprint-42",
            "--var",
            "owner=Alice",
            "--var",
            "project=Demo",
            "--var",
            "tag=alpha",
            "--var",
            "attach=notes.txt",
            "--var",
            "server=https://dev.azure.com/org/",
            "--var",
            "sprint=Sprint-99"));

        exitCode.ShouldBe(0, output);
        using JsonDocument document = JsonDocument.Parse(output);
        JsonElement item = document.RootElement.GetProperty("items")[0];
        item.GetProperty("title").GetString().ShouldBe("Sprint-99 Alice");
        item.GetProperty("project").GetString().ShouldBe("Demo");
        string?[] tags = [.. item.GetProperty("tags").EnumerateArray().Select(static tag => tag.GetString())];
        tags.ShouldBe(["alpha"]);
        string?[] attachments =
            [.. item.GetProperty("attachments").EnumerateArray().Select(static value => value.GetString())];
        attachments.ShouldBe(["notes.txt"]);
    }

    [Fact]
    public void Apply_DryRun_Json_MalformedVar_KeepsStdoutEmptyAndReportsOnStderr()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        string manifest = WriteManifest(
            directory,
            """
            version: "1"
            tfs:
              project: P
            items:
              - id: root
                type: Task
                title: Root
            """);

        (int exitCode, string output, string diagnostics) = CliRunner.RunWithDiagnostics(
            "apply",
            manifest,
            "--dry-run",
            "--json",
            "--var",
            "noequals");

        exitCode.ShouldBe(2);
        output.ShouldBeEmpty();
        diagnostics.ShouldContain("TFSSYNC1030");
        diagnostics.ShouldContain("Invalid --var argument");
    }

    [Fact]
    public void RenderHtml_Manifest_InterpolatesInlineAndFileDescriptions()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        directory.WriteFile("description.md", "File {{name}}");
        string manifest = WriteManifest(
            directory,
            """
            version: "1"
            tfs:
              project: P
            items:
              - id: inline
                type: Task
                title: Inline
                description: "Hello {{name}}"
              - id: file
                type: Task
                title: File
                descriptionFile: ./description.md
            """);

        (int exitCode, string output) = CliRunner.Run(
            "render-html",
            manifest,
            "--var",
            "name=World");

        exitCode.ShouldBe(0, output);
        output.ShouldContain("Hello World");
        output.ShouldContain("File World");
    }

    [Fact]
    public void RenderHtml_MarkdownFile_InterpolatesOnlyWhenVariablesArePassed()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        string markdown = directory.WriteFile("description.md", "# Hello {{name}}");

        (int exitCode, string interpolated) = CliRunner.Run(
            "render-html",
            markdown,
            "--var",
            "name=World");
        (int literalExitCode, string literal) = CliRunner.Run("render-html", markdown);

        exitCode.ShouldBe(0, interpolated);
        interpolated.ShouldContain("Hello World");
        literalExitCode.ShouldBe(0, literal);
        literal.ShouldContain("{{name}}");
    }

    private static string WriteManifest(TemporaryDirectory directory, string yaml) =>
        directory.WriteFile("manifest.yaml", yaml);

    private static T RunWithoutConnectionEnvironment<T>(Func<T> action)
    {
        string? previousUrl = Environment.GetEnvironmentVariable("TFS_URL");
        string? previousAuth = Environment.GetEnvironmentVariable("TFS_AUTH");
        Environment.SetEnvironmentVariable("TFS_URL", null);
        Environment.SetEnvironmentVariable("TFS_AUTH", null);
        try
        {
            return action();
        }
        finally
        {
            Environment.SetEnvironmentVariable("TFS_URL", previousUrl);
            Environment.SetEnvironmentVariable("TFS_AUTH", previousAuth);
        }
    }
}
