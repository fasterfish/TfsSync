namespace TfsSync.Cli.Tests;

public sealed class ValidateCommandTests
{
    [Fact]
    public void Validate_ExampleManifest_ReturnsSuccess()
    {
        (int exitCode, string output) = CliRunner.Run("validate", RepositoryPaths.ExampleManifest);

        exitCode.ShouldBe(0);
        output.ShouldContain("Validation succeeded");
    }

    [Fact]
    public void Validate_Verbose_WritesDiagnosticsToStderrOnly()
    {
        (int exitCode, string output, string diagnostics) = CliRunner.RunWithDiagnostics(
            "validate",
            RepositoryPaths.ExampleManifest,
            "--verbose");

        exitCode.ShouldBe(0);
        output.ShouldContain("Validation succeeded");
        output.ShouldNotContain("[cli]");
        diagnostics.ShouldContain("[cli] validate: loading manifest");
        diagnostics.ShouldContain("work item(s) resolved");
    }

    [Fact]
    public void Validate_WithoutVerbose_WritesNoDiagnostics()
    {
        (int exitCode, string _, string diagnostics) = CliRunner.RunWithDiagnostics(
            "validate",
            RepositoryPaths.ExampleManifest);

        exitCode.ShouldBe(0);
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public void Validate_Help_ListsVerboseOption()
    {
        (int exitCode, string output) = CliRunner.Run("validate", "--help");

        exitCode.ShouldBe(0);
        output.ShouldContain("--verbose");
        output.ShouldContain("stderr");
    }

    [Fact]
    public void Validate_MissingManifest_ReturnsInvalidInput()
    {
        (int exitCode, string output) = CliRunner.Run(
            "validate",
            Path.Combine(Path.GetTempPath(), "tfssync-missing-manifest.yaml"));

        exitCode.ShouldBe(2);
        output.ShouldContain("Manifest loading failed");
    }

    [Fact]
    public void Validate_InvalidManifest_ReturnsInvalidInputAndIssues()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        Directory.CreateDirectory(Path.Combine(directory.Path, "presets"));
        string manifest = directory.WriteFile(
            "manifest.yaml",
            """
            version: "1"
            tfs:
              project: P
            items:
              - id: root
                title: "Missing type"
            """);

        (int exitCode, string output) = CliRunner.Run("validate", manifest);

        exitCode.ShouldBe(2);
        output.ShouldContain("TFSSYNC1010");
    }

    [Fact]
    public void Validate_ParentCycle_ReturnsInvalidInputWithCycleCode()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        string manifest = directory.WriteFile(
            "manifest.yaml",
            """
            version: "1"
            tfs:
              project: P
            items:
              - id: a
                type: Task
                title: "A"
                links:
                  parent: b
              - id: b
                type: Task
                title: "B"
                links:
                  parent: a
            """);

        (int exitCode, string output) = CliRunner.Run("validate", manifest);

        exitCode.ShouldBe(2);
        output.ShouldContain("TFSSYNC1014");
    }
}
