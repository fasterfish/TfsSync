namespace TfsSync.Cli.Tests;

public sealed class CliCommandTests
{
    [Fact]
    public void Inspect_Help_DescribesCollectionUrlRequirement()
    {
        (int exitCode, string output) = CliRunner.Run("inspect", "--help");

        exitCode.ShouldBe(0);
        output.ShouldContain("WITHOUT");
        output.ShouldContain("TFS_PROJECT");
        output.ShouldContain("defaults.project");
    }

    [Fact]
    public void Validate_ExampleManifest_ReturnsSuccess()
    {
        (int exitCode, string output) = CliRunner.Run("validate", RepositoryPaths.ExampleManifest);

        exitCode.ShouldBe(0);
        output.ShouldContain("Validation succeeded");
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
        using var directory = new TemporaryDirectory();
        Directory.CreateDirectory(Path.Combine(directory.Path, "presets"));
        string manifest = directory.WriteFile(
            "manifest.yaml",
            """
            version: "1"
            defaults:
              project: P
            items:
              - key: root
                title: "Missing type"
            """);

        (int exitCode, string output) = CliRunner.Run("validate", manifest);

        exitCode.ShouldBe(2);
        output.ShouldContain("TFSSYNC1010");
    }

    [Fact]
    public void Plan_ExampleManifest_PrintsCreateAndLinkOperations()
    {
        (int exitCode, string output) = CliRunner.Run("plan", RepositoryPaths.ExampleManifest);

        exitCode.ShouldBe(0);
        output.ShouldContain("CREATE");
        output.ShouldContain("feat-yaml-sync");
        output.ShouldContain("LINK");
    }

    [Fact]
    public void Plan_ExternalParentId_RendersParentIdLink()
    {
        using var directory = new TemporaryDirectory();
        string manifest = directory.WriteFile(
            "manifest.yaml",
            """
            version: "1"
            defaults:
              project: P
            items:
              - key: child
                type: Task
                title: "Child"
                parentId: 1234
            """);

        (int exitCode, string output) = CliRunner.Run("plan", manifest);

        exitCode.ShouldBe(0);
        output.ShouldContain("LINK -> #1234");
    }

    [Fact]
    public void Validate_ParentCycle_ReturnsInvalidInputWithCycleCode()
    {
        using var directory = new TemporaryDirectory();
        string manifest = directory.WriteFile(
            "manifest.yaml",
            """
            version: "1"
            defaults:
              project: P
            items:
              - key: a
                id: 1
                parent: b
              - key: b
                id: 2
                parent: a
            """);

        (int exitCode, string output) = CliRunner.Run("validate", manifest);

        exitCode.ShouldBe(2);
        output.ShouldContain("TFSSYNC1014");
    }

    [Fact]
    public void Plan_InvalidManifest_ReturnsInvalidInput()
    {
        using var directory = new TemporaryDirectory();
        Directory.CreateDirectory(Path.Combine(directory.Path, "presets"));
        string manifest = directory.WriteFile(
            "manifest.yaml",
            """
            version: "1"
            items:
              - key: root
                title: "Missing type"
            """);

        (int exitCode, string _) = CliRunner.Run("plan", manifest);

        exitCode.ShouldBe(2);
    }

    [Fact]
    public void Apply_DryRun_PrintsPlanWithoutNetwork()
    {
        (int exitCode, string output) = CliRunner.Run(
            "apply",
            RepositoryPaths.ExampleManifest,
            "--dry-run");

        exitCode.ShouldBe(0);
        output.ShouldContain("Dry run");
        output.ShouldContain("CREATE");
    }

    [Fact]
    public void RenderHtml_MarkdownFile_StripsScripts()
    {
        using var directory = new TemporaryDirectory();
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
        using var directory = new TemporaryDirectory();
        string markdown = directory.WriteFile("description.md", "# Heading");

        (int exitCode, string output) = CliRunner.Run("render-html", markdown, "--profile", "neon");

        exitCode.ShouldBe(2);
        output.ShouldContain("Unknown HTML profile");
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

    private static class RepositoryPaths
    {
        public static string ExampleManifest { get; } =
            Path.Combine(FindRoot(), "examples", "manifest.yaml");

        private static string FindRoot()
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory is not null)
            {
                if (File.Exists(Path.Combine(directory.FullName, "TfsSync.slnx")))
                {
                    return directory.FullName;
                }

                directory = directory.Parent;
            }

            throw new InvalidOperationException("Could not locate the repository root (TfsSync.slnx).");
        }
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "tfssync-cli-tests",
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public string WriteFile(string relativePath, string content)
        {
            string fullPath = System.IO.Path.Combine(Path, relativePath);
            string? directory = System.IO.Path.GetDirectoryName(fullPath);
            if (directory is not null)
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(fullPath, content);
            return System.IO.Path.GetFullPath(fullPath);
        }

        public void Dispose()
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, recursive: true);
            }
        }
    }
}
