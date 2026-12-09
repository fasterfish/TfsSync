namespace TfsSync.Cli.Tests;

public sealed class InspectCommandTests
{
    [Fact]
    public void Inspect_Help_DescribesCollectionUrlRequirement()
    {
        (int exitCode, string output) = CliRunner.Run("inspect", "--help");

        exitCode.ShouldBe(0);
        output.ShouldContain("WITHOUT");
        output.ShouldContain("TFS_PROJECT");
        output.ShouldContain("tfs.project");
    }

    [Fact]
    public void Inspect_UnsupportedAuthMode_ReturnsInvalidInput()
    {
        (int exitCode, string output) = CliRunner.Run(
            "inspect",
            "42",
            "--url",
            "https://dev.azure.com/org/",
            "--auth",
            "oauth");

        exitCode.ShouldBe(2);
        output.ShouldContain("oauth");
    }

    [Fact]
    public void Inspect_NonPositiveId_ReturnsInvalidInput()
    {
        (int exitCode, string output) = CliRunner.Run(
            "inspect",
            "0",
            "--url",
            "https://dev.azure.com/org/",
            "--auth",
            "none");

        exitCode.ShouldBe(2);
        output.ShouldContain("positive integer");
    }

    [Fact]
    public void Inspect_NonPositiveId_ReportsIdBeforeResolvingConnection()
    {
        (int exitCode, string output) = CliRunner.Run("inspect", "0");

        exitCode.ShouldBe(2);
        output.ShouldContain("positive integer");
        output.ShouldNotContain("TFS collection URL is required");
    }

    [Fact]
    public void Inspect_NoArguments_RendersUsageAndHelp()
    {
        (int exitCode, string output) = CliRunner.Run("inspect");

        exitCode.ShouldBe(2);
        output.ShouldContain("USAGE");
        output.ShouldContain("inspect");
        output.ShouldContain("--url");
    }
}
