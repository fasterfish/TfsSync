using System.Text.Json;

namespace TfsSync.Cli.Tests;

public sealed class CliCommandTests
{
    [Fact]
    public void Version_Flag_PrintsSemanticVersion()
    {
        (int exitCode, string output) = CliRunner.Run("--version");

        exitCode.ShouldBe(0);
        string version = output.Trim();
        version.ShouldNotBeNullOrWhiteSpace();
        int separator = version.IndexOfAny(['+', '-']);
        string numeric = separator >= 0 ? version[..separator] : version;
        Version.TryParse(numeric, out Version? parsed).ShouldBeTrue($"'{version}' is not a semantic version.");
        parsed.ShouldNotBeNull();
    }

    [Fact]
    public void Help_ReferencesExistingExampleManifest()
    {
        (int exitCode, string output) = CliRunner.Run("--help");

        exitCode.ShouldBe(0);
        output.ShouldContain("examples/01-presets-composition/manifest.yaml");
    }

    [Fact]
    public void UnknownOption_ReturnsInvalidInput()
    {
        (int pullExit, _) = CliRunner.Run("pull", "123", "--unknown-flag");
        pullExit.ShouldBe(ExitCodes.InvalidInput);

        (int validateExit, _) = CliRunner.Run("validate", "manifest.yaml", "--bogus");
        validateExit.ShouldBe(ExitCodes.InvalidInput);
    }

    [Fact]
    public void Apply_DryRun_Verbose_WritesCliDiagnosticsWithoutChangingStdout()
    {
        (int exitCode, string output, string diagnostics) = CliRunner.RunWithDiagnostics(
            "apply",
            RepositoryPaths.ExampleManifest,
            "--dry-run",
            "-v");

        exitCode.ShouldBe(0);
        output.ShouldContain("Dry run");
        output.ShouldNotContain("[cli]");
        diagnostics.ShouldContain("[cli] apply: plan contains");
        diagnostics.ShouldContain("dry run");
    }

    [Fact]
    public void Apply_DryRun_ExampleManifest_PrintsCreateAndLinkOperations()
    {
        (int exitCode, string output) = CliRunner.Run(
            "apply",
            RepositoryPaths.ExampleManifest,
            "--dry-run");

        exitCode.ShouldBe(0);
        output.ShouldContain("CREATE");
        output.ShouldContain("feat-yaml-sync");
        output.ShouldContain("LINK");
    }

    [Fact]
    public void Apply_DryRun_ExampleManifest_RendersDeclaredLinksForKeysAndIds()
    {
        (int exitCode, string output) = CliRunner.Run(
            "apply",
            RepositoryPaths.ExampleManifest,
            "--dry-run");

        exitCode.ShouldBe(0);
        output.ShouldContain("LINK Dependency-Reverse (replace) -> task-preset-engine");
        output.ShouldContain("LINK Related (append) -> #1234");
        output.ShouldContain("5 link(s)");
    }

    [Fact]
    public void Apply_DryRun_ExternalParentId_RendersParentIdLink()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        string manifest = directory.WriteFile(
            "manifest.yaml",
            """
            version: "1"
            tfs:
              project: P
            items:
              - id: child
                type: Task
                title: "Child"
                links:
                  parent: 1234
            """);

        (int exitCode, string output) = CliRunner.Run("apply", manifest, "--dry-run");

        exitCode.ShouldBe(0);
        output.ShouldContain("PARENT -> #1234");
    }

    [Fact]
    public void Apply_DryRun_ExistingNumericParent_NestsChildUnderParent()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        string manifest = directory.WriteFile(
            "manifest.yaml",
            """
            version: "1"
            tfs:
              project: P
            items:
              - id: 1234
                type: Task
                title: "Parent"
              - id: 1235
                type: Task
                title: "Child"
                links:
                  parent: 1234
            """);

        (int exitCode, string output) = CliRunner.Run("apply", manifest, "--dry-run");

        exitCode.ShouldBe(0, output);
        string[] lines = output.Split(['\n', '\r'], StringSplitOptions.RemoveEmptyEntries);
        int parentLine = Array.FindIndex(lines, line => line.Contains("#1234", StringComparison.Ordinal));
        int childLine = Array.FindIndex(lines, line => line.Contains("#1235", StringComparison.Ordinal));
        parentLine.ShouldBeGreaterThanOrEqualTo(0);
        childLine.ShouldBeGreaterThan(parentLine);
        lines[childLine].ShouldStartWith("    ");
        lines[childLine].ShouldContain("└──");
        lines[childLine].ShouldContain("#1235");
    }

    [Fact]
    public void Apply_DryRun_RendersTagsParentDetachAndReplacePolicies()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        string manifest = directory.WriteFile(
            "manifest.yaml",
            """
            version: "1"
            tfs:
              project: P
            items:
              - id: 1234
                fields:
                  System.Tags: []
                links:
                  parent: null
                  related: []
                reconcile:
                  fields:
                    System.Tags: replace
                  links:
                    related: replace
            """);

        (int exitCode, string output) = CliRunner.Run("apply", manifest, "--dry-run");

        exitCode.ShouldBe(0, output);
        output.ShouldContain("PARENT -> (detach)");
        output.ShouldContain("TAGS replace: (none)");
        output.ShouldContain("LINK Related (replace) -> (none)");
    }

    [Fact]
    public void Apply_DryRun_InvalidManifest_ReturnsInvalidInput()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        Directory.CreateDirectory(Path.Combine(directory.Path, "presets"));
        string manifest = directory.WriteFile(
            "manifest.yaml",
            """
            version: "1"
            items:
              - id: root
                title: "Missing type"
            """);

        (int exitCode, string _) = CliRunner.Run("apply", manifest, "--dry-run");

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
    public void Apply_DryRun_InvalidUrl_ReturnsInvalidInput()
    {
        (int exitCode, string output) = CliRunner.Run(
            "apply",
            RepositoryPaths.ExampleManifest,
            "--dry-run",
            "--url",
            "ftp://tfs.local/");

        exitCode.ShouldBe(2);
        output.ShouldContain("absolute HTTP");
    }

    [Fact]
    public void Apply_DryRun_Json_InvalidUrl_KeepsStdoutEmptyAndWritesErrorToStderr()
    {
        (int exitCode, string output, string diagnostics) = CliRunner.RunWithDiagnostics(
            "apply",
            RepositoryPaths.ExampleManifest,
            "--dry-run",
            "--json",
            "--url",
            "ftp://tfs.local/");

        exitCode.ShouldBe(2);
        output.ShouldBeEmpty();
        diagnostics.ShouldContain("absolute HTTP");
    }

    [Fact]
    public void Apply_DryRun_Json_IncludesParentTagsAndReconcilePolicy()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        string manifest = directory.WriteFile(
            "manifest.yaml",
            """
            version: "1"
            tfs:
              project: P
            defaults:
              fields:
                System.Tags: [base]
              reconcile:
                fields:
                  System.Tags: replace
                links:
                  default: replace
            items:
              - id: 1234
                fields:
                  System.Tags: [extra]
                links:
                  parent: null
                  related: []
            """);

        (int exitCode, string output) = CliRunner.Run("apply", manifest, "--dry-run", "--json");

        exitCode.ShouldBe(0, output);
        using JsonDocument document = JsonDocument.Parse(output);
        JsonElement item = document.RootElement.GetProperty("items")[0];

        item.GetProperty("clearsParent").GetBoolean().ShouldBeTrue();
        item.GetProperty("tagsDeclared").GetBoolean().ShouldBeTrue();
        string?[] tags = [.. item.GetProperty("tags").EnumerateArray().Select(static tag => tag.GetString())];
        tags.ShouldBe(["base", "extra"]);

        JsonElement reconcile = item.GetProperty("reconcile");
        reconcile.GetProperty("fields").GetProperty("System.Tags").GetString().ShouldBe("replace");
        reconcile.GetProperty("links").GetProperty("default").GetString().ShouldBe("replace");
    }

    [Fact]
    public void Apply_DryRun_TfsCloudUrlWithProject_ReturnsInvalidInput()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        string manifest = directory.WriteFile(
            "manifest.yaml",
            """
            version: "1"
            tfs:
              project: P
              url: "https://dev.azure.com/org/project"
            items:
              - id: 1
            """);

        (int exitCode, string output) = CliRunner.Run("apply", manifest, "--dry-run");

        exitCode.ShouldBe(2);
        output.ShouldContain("organization URL");
    }

    [Fact]
    public void Apply_DryRun_WithoutConnectionSettings_RendersOfflinePlan()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        string manifest = directory.WriteFile(
            "manifest.yaml",
            """
            version: "1"
            tfs:
              project: P
            items:
              - id: root
                type: Task
                title: "Offline"
            """);

        string? previousUrl = Environment.GetEnvironmentVariable("TFS_URL");
        Environment.SetEnvironmentVariable("TFS_URL", null);
        try
        {
            (int exitCode, string output) = CliRunner.Run("apply", manifest, "--dry-run");

            exitCode.ShouldBe(0);
            output.ShouldContain("Dry run");
            output.ShouldContain("CREATE");
        }
        finally
        {
            Environment.SetEnvironmentVariable("TFS_URL", previousUrl);
        }
    }

    [Fact]
    public void Apply_DryRun_Json_WritesSingleJsonObject()
    {
        (int exitCode, string output) = CliRunner.Run(
            "apply",
            RepositoryPaths.ExampleManifest,
            "--dry-run",
            "--json");

        exitCode.ShouldBe(0);
        output.TrimStart().StartsWith('{').ShouldBeTrue();
        output.ShouldNotContain("Sync plan");

        using JsonDocument document = JsonDocument.Parse(output);
        JsonElement root = document.RootElement;
        root.GetProperty("dryRun").GetBoolean().ShouldBeTrue();
        root.GetProperty("createCount").GetInt32().ShouldBe(3);
        root.GetProperty("updateCount").GetInt32().ShouldBe(1);
        root.GetProperty("linkCount").GetInt32().ShouldBe(5);

        JsonElement items = root.GetProperty("items");
        items.GetArrayLength().ShouldBe(4);
        items[0].GetProperty("localId").GetString().ShouldBe("feat-yaml-sync");
        items[0].GetProperty("id").ValueKind.ShouldBe(JsonValueKind.Null);
        items[0].GetProperty("operation").GetString().ShouldBe("create");
        items[0].GetProperty("parentId").ValueKind.ShouldBe(JsonValueKind.Null);
        items[0].GetProperty("links").GetArrayLength().ShouldBe(0);

        JsonElement presetEngine = items.EnumerateArray()
            .Single(item => item.GetProperty("localId").GetString() == "task-preset-engine");
        presetEngine.GetProperty("links").GetArrayLength().ShouldBe(0);

        JsonElement tfsClientLinks = items.EnumerateArray()
            .Single(item => item.GetProperty("localId").GetString() == "task-tfs-client")
            .GetProperty("links");
        tfsClientLinks.GetArrayLength().ShouldBe(2);

        JsonElement predecessorLink = tfsClientLinks[0];
        predecessorLink.GetProperty("rel").GetString().ShouldBe("System.LinkTypes.Dependency-Reverse");
        predecessorLink.GetProperty("targetLocalId").GetString().ShouldBe("task-preset-engine");
        predecessorLink.GetProperty("targetId").ValueKind.ShouldBe(JsonValueKind.Null);

        JsonElement relatedLink = tfsClientLinks[1];
        relatedLink.GetProperty("rel").GetString().ShouldBe("System.LinkTypes.Related");
        relatedLink.GetProperty("targetId").GetInt32().ShouldBe(1234);
        relatedLink.GetProperty("targetLocalId").ValueKind.ShouldBe(JsonValueKind.Null);

        JsonElement existing = items.EnumerateArray()
            .Single(item => item.GetProperty("operation").GetString() == "update");
        existing.GetProperty("localId").ValueKind.ShouldBe(JsonValueKind.Null);
        existing.GetProperty("parentId").GetInt32().ShouldBe(1234);
        existing.GetProperty("id").GetInt32().ShouldBe(4242);
    }

    [Fact]
    public void Apply_DryRun_Json_SuppressesValidationWarnings()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        string manifest = directory.WriteFile(
            "manifest.yaml",
            """
            version: "1"
            items:
              - id: root
                type: Task
                title: "Root"
            """);

        (int exitCode, string output) = CliRunner.Run(
            "apply",
            manifest,
            "--dry-run",
            "--json",
            "--project",
            "P");

        exitCode.ShouldBe(0);
        output.TrimStart().StartsWith('{').ShouldBeTrue();
        output.ShouldNotContain("TFSSYNC2001");
        output.ShouldNotContain("WARN");

        using JsonDocument document = JsonDocument.Parse(output);
        document.RootElement.GetProperty("createCount").GetInt32().ShouldBe(1);
    }

    [Fact]
    public void EveryExampleManifest_ValidatesAndPlansOffline()
    {
        string? previousUrl = Environment.GetEnvironmentVariable("TFS_URL");
        string? previousAuth = Environment.GetEnvironmentVariable("TFS_AUTH");
        Environment.SetEnvironmentVariable("TFS_URL", null);
        Environment.SetEnvironmentVariable("TFS_AUTH", null);
        try
        {
            string[] manifests = Directory.GetFiles(
                RepositoryPaths.ExamplesDirectory,
                "manifest.yaml",
                SearchOption.AllDirectories);
            manifests.Length.ShouldBeGreaterThanOrEqualTo(4);

            foreach (string manifest in manifests)
            {
                (int validateExit, string validateOutput) = CliRunner.Run("validate", manifest);
                validateExit.ShouldBe(0, $"{manifest} failed validation:\n{validateOutput}");

                (int dryRunExit, string dryRunOutput) = CliRunner.Run("apply", manifest, "--dry-run");
                dryRunExit.ShouldBe(0, $"{manifest} failed dry-run:\n{dryRunOutput}");
                dryRunOutput.ShouldContain("Dry run");
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable("TFS_URL", previousUrl);
            Environment.SetEnvironmentVariable("TFS_AUTH", previousAuth);
        }
    }

    [Fact]
    public void Apply_DryRun_DefaultsPresetsAndType_UsesMultiDocumentPresets()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        directory.WriteFile(
            "presets/shared.yaml",
            """
            name: aliases
            fieldAliases:
              priority: Microsoft.VSTS.Common.Priority

            ---
            name: base
            presets: [aliases]
            fields:
              priority: 2
            """);
        string manifest = directory.WriteFile(
            "manifest.yaml",
            """
            version: "1"
            presetsPaths:
              - ./presets
            tfs:
              project: P
            defaults:
              presets: [base]
              type: Task
            items:
              - id: from-defaults
                title: "Uses defaults.presets and defaults.type"
            """);

        string? previousUrl = Environment.GetEnvironmentVariable("TFS_URL");
        Environment.SetEnvironmentVariable("TFS_URL", null);
        try
        {
            (int exitCode, string output) = CliRunner.Run("apply", manifest, "--dry-run");

            exitCode.ShouldBe(0);
            output.ShouldContain("CREATE");
            output.ShouldContain("from-defaults");
        }
        finally
        {
            Environment.SetEnvironmentVariable("TFS_URL", previousUrl);
        }
    }

    [Fact]
    public void Apply_DryRun_InlinePresetsAndDefaultsFieldsAndTags_PlansOffline()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        string manifest = directory.WriteFile(
            "manifest.yaml",
            """
            version: "1"
            writeBack: false
            tfs:
              project: P
            inlinePresets:
              - name: base
                type: Task
                fieldAliases:
                  priority: Microsoft.VSTS.Common.Priority
                fields:
                  priority: 2
            defaults:
              presets: [base]
              fields:
                iteration: 'P\Sprint 1'
                System.Tags: [sprint-1]
            items:
              - id: inline-task
                title: "Uses inline presets and defaults"
            """);

        string? previousUrl = Environment.GetEnvironmentVariable("TFS_URL");
        Environment.SetEnvironmentVariable("TFS_URL", null);
        try
        {
            (int exitCode, string output) = CliRunner.Run("apply", manifest, "--dry-run");

            exitCode.ShouldBe(0);
            output.ShouldContain("CREATE");
            output.ShouldContain("inline-task");
        }
        finally
        {
            Environment.SetEnvironmentVariable("TFS_URL", previousUrl);
        }
    }
}
