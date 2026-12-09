namespace TfsSync.Cli.Tests;

public sealed class RenderHtmlCommandTests
{
    [Fact]
    public void RenderHtml_MarkdownFile_StripsScripts()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        string markdown = directory.WriteFile(
            "description.md",
            """
            # Heading

            <script>alert('x')</script>
            """);

        (int exitCode, string output) = CliRunner.Run("render-html", markdown, "--profile", "plain");

        exitCode.ShouldBe(0);
        output.ShouldContain("<h1");
        output.ShouldNotContain("<script");
    }

    [Fact]
    public void RenderHtml_ExampleManifest_RendersEveryDescription()
    {
        (int exitCode, string output) = CliRunner.Run(
            "render-html",
            RepositoryPaths.ExampleManifest,
            "--profile",
            "inline-styled");

        exitCode.ShouldBe(0);
        output.ShouldContain("feat-yaml-sync");
        output.ShouldContain("task-preset-engine");
        output.ShouldContain("tfs-description-content");
    }

    [Fact]
    public void RenderHtml_UnknownProfile_ReturnsInvalidInput()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        string markdown = directory.WriteFile("description.md", "# Heading");

        (int exitCode, string output) = CliRunner.Run("render-html", markdown, "--profile", "neon");

        exitCode.ShouldBe(2);
        output.ShouldContain("Unknown HTML profile");
    }
}
