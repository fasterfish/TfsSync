using System.Text;
using System.Text.Json;
using Spectre.Console;
using TfsSync.Cli.Commands;
using TfsSync.Cli.Infrastructure;
using TfsSync.Core.Application.Api;
using TfsSync.Core.Domain;
using TfsSync.Core.Infrastructure.Markdown;

namespace TfsSync.Cli.Tests;

public sealed class PullCommandTests
{
    [Fact]
    public void Pull_Help_ListsSourcesAndExportOptions()
    {
        (int exitCode, string output) = CliRunner.Run("pull", "--help");

        exitCode.ShouldBe(0);
        output.ShouldContain("[id]");
        output.ShouldContain("--ids");
        output.ShouldContain("--wiql");
        output.ShouldContain("--project");
        output.ShouldContain("--depth");
        output.ShouldContain("--output");
        output.ShouldContain("--fields");
        output.ShouldContain("--all-fields");
        output.ShouldContain("--skip-server-readonly");
        output.ShouldContain("--markdown");
        output.ShouldContain("--no-defaults");
        output.ShouldContain("--as-template");
    }

    [Fact]
    public async Task Pull_WithoutSource_ReturnsInvalidInput()
    {
        await AssertInvalidAsync(new PullSettings(), "source is required");
    }

    [Fact]
    public async Task Pull_WithIdAndIds_ReturnsInvalidInput()
    {
        await AssertInvalidAsync(
            new PullSettings { Id = 42, Ids = "1,2" },
            "only one");
    }

    [Fact]
    public async Task Pull_WithIdsAndWiql_ReturnsInvalidInput()
    {
        await AssertInvalidAsync(
            new PullSettings { Ids = "1", Wiql = "SELECT [System.Id] FROM WorkItems", Project = "P" },
            "only one");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public async Task Pull_WithNonPositiveId_ReturnsInvalidInput(int id)
    {
        await AssertInvalidAsync(new PullSettings { Id = id }, "positive integer");
    }

    [Theory]
    [InlineData("1,abc")]
    [InlineData("0")]
    [InlineData("1,,2")]
    public async Task Pull_WithInvalidIds_ReturnsInvalidInput(string ids)
    {
        await AssertInvalidAsync(new PullSettings { Ids = ids }, "positive integers");
    }

    [Fact]
    public async Task Pull_WithBlankWiql_ReturnsInvalidInput()
    {
        await AssertInvalidAsync(
            new PullSettings { Wiql = "   ", Project = "P" },
            "must not be blank");
    }

    [Fact]
    public async Task Pull_WithWiqlWithoutProject_ReturnsInvalidInput()
    {
        string? previous = Environment.GetEnvironmentVariable("TFS_PROJECT");
        Environment.SetEnvironmentVariable("TFS_PROJECT", null);
        try
        {
            await AssertInvalidAsync(
                new PullSettings { Wiql = "SELECT [System.Id] FROM WorkItems" },
                "requires a project");
        }
        finally
        {
            Environment.SetEnvironmentVariable("TFS_PROJECT", previous);
        }
    }

    [Fact]
    public async Task Pull_WithNegativeDepth_ReturnsInvalidInput()
    {
        await AssertInvalidAsync(new PullSettings { Id = 42, Depth = -1 }, "--depth");
    }

    [Fact]
    public async Task Pull_RootId_LoadsFullSubtreeAndWritesCleanYaml()
    {
        PullSettings settings = CreateSettings();
        settings.Id = 42;
        settings.Verbose = true;
        ITfsClient client = Substitute.For<ITfsClient>();
        SetupTree(
            client,
            CreateWorkItem(42, "Epic", childId: 100),
            CreateWorkItem(100, "Feature", parentId: 42, childId: 101),
            CreateWorkItem(101, "Task", parentId: 100));

        PullResult result = await RunPullAsync(settings, client);

        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldStartWith("version: \"1\"");
        result.Output.ShouldContain("defaults:");
        result.Output.ShouldContain("  fields:");
        result.Output.ShouldContain("  - id: 42");
        result.Output.ShouldContain("  - id: 100");
        result.Output.ShouldContain("  - id: 101");
        result.Output.ShouldContain("      parent: 42");
        result.Output.ShouldContain("      parent: 100");
        int epic = result.Output.IndexOf("  - id: 42", StringComparison.Ordinal);
        int feature = result.Output.IndexOf("  - id: 100", StringComparison.Ordinal);
        int task = result.Output.IndexOf("  - id: 101", StringComparison.Ordinal);
        epic.ShouldBeGreaterThanOrEqualTo(0);
        feature.ShouldBeGreaterThan(epic);
        task.ShouldBeGreaterThan(feature);
        result.Output.ShouldNotContain("[pull]");
        result.Output.ShouldNotContain("Loaded");
        result.Diagnostics.ShouldContain("[pull]");
        result.Diagnostics.ShouldContain("Loaded");
    }

    [Fact]
    public async Task Pull_Ids_DefaultsToDepthZeroWithoutTraversingChildren()
    {
        PullSettings settings = CreateSettings();
        settings.Ids = "42";
        ITfsClient client = Substitute.For<ITfsClient>();
        SetupTree(
            client,
            CreateWorkItem(42, "Epic", childId: 100),
            CreateWorkItem(100, "Feature", parentId: 42));

        PullResult result = await RunPullAsync(settings, client);

        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("  - id: 42");
        result.Output.ShouldNotContain("  - id: 100");
        await client.Received(1).GetWorkItemsBatchAsync(
            Arg.Any<IReadOnlyList<int>>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Pull_Ids_WithDepthTraversesChildren()
    {
        PullSettings settings = CreateSettings();
        settings.Ids = "42";
        settings.Depth = 1;
        ITfsClient client = Substitute.For<ITfsClient>();
        SetupTree(
            client,
            CreateWorkItem(42, "Epic", childId: 100),
            CreateWorkItem(100, "Feature", parentId: 42, childId: 101),
            CreateWorkItem(101, "Task", parentId: 100));

        PullResult result = await RunPullAsync(settings, client);

        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("  - id: 42");
        result.Output.ShouldContain("  - id: 100");
        result.Output.ShouldNotContain("  - id: 101");
        await client.Received(2).GetWorkItemsBatchAsync(
            Arg.Any<IReadOnlyList<int>>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Pull_Wiql_QueriesProjectAndLoadsMatches()
    {
        PullSettings settings = CreateSettings();
        settings.Wiql = "SELECT [System.Id] FROM WorkItems WHERE [System.State] = 'Active'";
        settings.Project = "MyProject";
        ITfsClient client = Substitute.For<ITfsClient>();
        client.QueryWorkItemIdsAsync("MyProject", settings.Wiql, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<int>>([42]));
        SetupTree(client, CreateWorkItem(42, "Epic"));

        PullResult result = await RunPullAsync(settings, client);

        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("  - id: 42");
        await client.Received(1).QueryWorkItemIdsAsync(
            "MyProject",
            settings.Wiql,
            Arg.Any<CancellationToken>());
        await client.Received(1).GetWorkItemsBatchAsync(
            Arg.Any<IReadOnlyList<int>>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Pull_Wiql_FallsBackToProjectEnvironmentVariable()
    {
        PullSettings settings = CreateSettings();
        settings.Wiql = "SELECT [System.Id] FROM WorkItems";
        ITfsClient client = Substitute.For<ITfsClient>();
        client.QueryWorkItemIdsAsync("EnvProject", settings.Wiql, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<int>>([42]));
        SetupTree(client, CreateWorkItem(42, "Epic"));

        string? previous = Environment.GetEnvironmentVariable("TFS_PROJECT");
        Environment.SetEnvironmentVariable("TFS_PROJECT", "EnvProject");
        PullResult result;
        try
        {
            result = await RunPullAsync(settings, client);
        }
        finally
        {
            Environment.SetEnvironmentVariable("TFS_PROJECT", previous);
        }

        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("  - id: 42");
        await client.Received(1).QueryWorkItemIdsAsync(
            "EnvProject",
            settings.Wiql,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Pull_Wiql_WithEmptyResult_WritesEmptyItems()
    {
        PullSettings settings = CreateSettings();
        settings.Wiql = "SELECT [System.Id] FROM WorkItems WHERE [System.State] = 'Closed'";
        settings.Project = "MyProject";
        ITfsClient client = Substitute.For<ITfsClient>();
        client.QueryWorkItemIdsAsync("MyProject", settings.Wiql, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<int>>([]));

        PullResult result = await RunPullAsync(settings, client);

        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldBe("version: \"1\"\nitems: []\n");
        await client.DidNotReceive().GetWorkItemsBatchAsync(
            Arg.Any<IReadOnlyList<int>>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Pull_WithMarkdown_ConvertsDescriptionAndOmitsPlainProfile()
    {
        PullSettings settings = CreateSettings();
        settings.Id = 42;
        settings.Markdown = true;
        ITfsClient client = Substitute.For<ITfsClient>();
        SetupTree(
            client,
            CreateWorkItem(42, "Epic", description: "<div><p>Hello <strong>world</strong></p></div>"));

        PullResult result = await RunPullAsync(settings, client);

        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("    description: |");
        result.Output.ShouldContain("Hello **world**");
        result.Output.ShouldNotContain("htmlProfile");
    }

    [Fact]
    public async Task Pull_WithNoDefaults_KeepsSharedFieldsOnEachItem()
    {
        PullSettings settings = CreateSettings();
        settings.Ids = "42,100";
        settings.NoDefaults = true;
        ITfsClient client = Substitute.For<ITfsClient>();
        SetupTree(
            client,
            CreateWorkItem(42, "Epic"),
            CreateWorkItem(100, "Feature", parentId: 42));

        PullResult result = await RunPullAsync(settings, client);

        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldNotContain("defaults:");
        CountOccurrences(result.Output, "System.State: Active").ShouldBe(2);
    }

    [Fact]
    public async Task Pull_WithServerReadOnlyLookup_QueriesEachProjectOnce()
    {
        PullSettings settings = CreateSettings();
        settings.Ids = "42,100";
        settings.AllFields = true;
        settings.SkipServerReadOnly = true;
        ITfsClient client = Substitute.For<ITfsClient>();
        SetupTree(
            client,
            CreateWorkItem(42, "Epic"),
            CreateWorkItem(100, "Feature", parentId: 42));
        IReadOnlySet<string> readOnly = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "System.State",
        };
        client.GetReadOnlyFieldReferencesAsync("Demo", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(readOnly));

        PullResult result = await RunPullAsync(settings, client);

        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldNotContain("System.State");
        await client.Received(1).GetReadOnlyFieldReferencesAsync(
            "Demo",
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Pull_WithOutput_WritesUtf8YamlAndCreatesParentDirectories()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        string path = Path.Combine(directory.Path, "nested", "manifest.yaml");
        PullSettings settings = CreateSettings();
        settings.Id = 42;
        settings.Output = path;
        ITfsClient client = Substitute.For<ITfsClient>();
        SetupTree(client, CreateWorkItem(42, "Epic"));

        PullResult result = await RunPullAsync(settings, client, width: 500);

        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("Wrote 1 work item(s) to");
        result.Output.ShouldContain(path);
        File.Exists(path).ShouldBeTrue();
        byte[] bytes = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        bytes.Length.ShouldBeGreaterThan(3);
        (bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF).ShouldBeFalse();
        string yaml = Encoding.UTF8.GetString(bytes);
        yaml.ShouldStartWith("version: \"1\"");
        yaml.ShouldContain("  - id: 42");
        Directory.GetFiles(Path.GetDirectoryName(path)!, ".*.tmp").ShouldBeEmpty();
    }

    [Fact]
    public async Task Pull_OnNarrowConsole_DoesNotWrapLongLines()
    {
        PullSettings settings = CreateSettings();
        settings.Id = 42;
        string title = new string('T', 130);
        ITfsClient client = Substitute.For<ITfsClient>();
        SetupTree(client, CreateWorkItem(42, title));

        PullResult result = await RunPullAsync(settings, client, width: 40);

        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain($"    title: {title}");
    }

    [Fact]
    public async Task Pull_WhenServerFails_ReturnsRuntimeError()
    {
        PullSettings settings = CreateSettings();
        settings.Id = 42;
        ITfsClient client = Substitute.For<ITfsClient>();
        client.GetWorkItemsBatchAsync(Arg.Any<IReadOnlyList<int>>(), Arg.Any<CancellationToken>())
            .Returns<Task<IReadOnlyList<TfsWorkItem>>>(_ => throw new TfsApiException("server exploded"));

        PullResult result = await RunPullAsync(settings, client);

        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("server exploded");
    }

    [Fact]
    public async Task Pull_AsTemplate_ExportsLocalIdsAndRewritesInternalLinks()
    {
        PullSettings settings = CreateSettings();
        settings.Id = 100;
        settings.AsTemplate = true;
        ITfsClient client = Substitute.For<ITfsClient>();
        TfsWorkItem parent = CreateWorkItem(100, "Parent", childId: 101);
        TfsWorkItem child = CreateWorkItem(101, "Child", parentId: 100);
        child = child with
        {
            Relations =
            [
                .. child.Relations,
                new TfsWorkItemRelation { Rel = "System.LinkTypes.Related", TargetId = 999 },
                new TfsWorkItemRelation { Rel = "System.LinkTypes.Dependency-Reverse", TargetId = 100 },
            ],
        };
        SetupTree(client, parent, child);

        PullResult result = await RunPullAsync(settings, client);

        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldStartWith("version: \"1\"");
        result.Output.ShouldContain("writeBack: false");
        result.Output.ShouldContain("  - id: user-story-parent");
        result.Output.ShouldContain("  - id: user-story-child");
        result.Output.ShouldContain("      parent: user-story-parent");
        result.Output.ShouldContain("      predecessor:");
        result.Output.ShouldContain("        - target: user-story-parent");
        result.Output.ShouldContain("      related:");
        result.Output.ShouldContain("        - target: 999");
        result.Output.ShouldNotContain("  - id: 100");
        result.Output.ShouldNotContain("  - id: 101");

        using TemporaryDirectory directory = new TemporaryDirectory();
        string path = directory.WriteFile("template.yaml", result.Output);
        RunWithoutConnectionEnvironment(() =>
        {
            (int validateExit, string validateOutput) = CliRunner.Run("validate", path);
            validateExit.ShouldBe(0, validateOutput);

            (int applyExit, string applyOutput) = CliRunner.Run("apply", path, "--dry-run", "--json");
            applyExit.ShouldBe(0, applyOutput);
            using JsonDocument document = JsonDocument.Parse(applyOutput);
            JsonElement items = document.RootElement.GetProperty("items");
            items.GetArrayLength().ShouldBe(2);
            foreach (JsonElement item in items.EnumerateArray())
            {
                item.GetProperty("operation").GetString().ShouldBe("create");
            }
        });
    }

    [Fact]
    public async Task Pull_AsTemplate_WithMarkdownAndOutput_WritesValidatedYaml()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        string path = Path.Combine(directory.Path, "template.yaml");
        PullSettings settings = CreateSettings();
        settings.Id = 42;
        settings.AsTemplate = true;
        settings.Markdown = true;
        settings.Output = path;
        ITfsClient client = Substitute.For<ITfsClient>();
        SetupTree(
            client,
            CreateWorkItem(42, "Epic", description: "<div><p>Hello <strong>world</strong></p></div>"));

        PullResult result = await RunPullAsync(settings, client);

        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("Wrote 1 work item(s) to");
        string yaml = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
        yaml.ShouldContain("writeBack: false");
        yaml.ShouldContain("  - id: user-story-epic");
        yaml.ShouldContain("Hello **world**");

        RunWithoutConnectionEnvironment(() =>
        {
            (int validateExit, string validateOutput) = CliRunner.Run("validate", path);
            validateExit.ShouldBe(0, validateOutput);
            (int applyExit, string applyOutput) = CliRunner.Run("apply", path, "--dry-run");
            applyExit.ShouldBe(0, applyOutput);
        });
    }

    private static void RunWithoutConnectionEnvironment(Action action)
    {
        string? previousUrl = Environment.GetEnvironmentVariable("TFS_URL");
        string? previousAuth = Environment.GetEnvironmentVariable("TFS_AUTH");
        Environment.SetEnvironmentVariable("TFS_URL", null);
        Environment.SetEnvironmentVariable("TFS_AUTH", null);
        try
        {
            action();
        }
        finally
        {
            Environment.SetEnvironmentVariable("TFS_URL", previousUrl);
            Environment.SetEnvironmentVariable("TFS_AUTH", previousAuth);
        }
    }

    private static PullSettings CreateSettings() =>
        new()
        {
            Server = "https://dev.azure.com/org/",
            Auth = "none",
        };

    private static async Task AssertInvalidAsync(PullSettings settings, string message)
    {
        ITfsClient client = Substitute.For<ITfsClient>();

        PullResult result = await RunPullAsync(settings, client);

        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain(message);
        result.Output.ShouldNotContain("TFS collection URL is required");
        result.FactoryCreateCount.ShouldBe(0);
        await client.DidNotReceive().GetWorkItemsBatchAsync(
            Arg.Any<IReadOnlyList<int>>(),
            Arg.Any<CancellationToken>());
    }

    private static async Task<PullResult> RunPullAsync(
        PullSettings settings,
        ITfsClient client,
        int? width = null)
    {
        StringWriter writer = new StringWriter();
        IAnsiConsole console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            ColorSystem = ColorSystemSupport.NoColors,
            Out = new AnsiConsoleOutput(writer),
        });
        if (width is { } consoleWidth)
        {
            console.Profile.Width = consoleWidth;
        }

        using StringWriter diagnostics = new StringWriter();
        StderrDiagnosticLogger logger = new StderrDiagnosticLogger(diagnostics);
        CountingTfsClientFactory factory = new CountingTfsClientFactory(client);
        PullCommand command = new PullCommand(logger, console, factory, new HtmlToMarkdownConverter());

        int exitCode = await command.ExecuteAsync(null!, settings, TestContext.Current.CancellationToken);
        return new PullResult(exitCode, writer.ToString(), diagnostics.ToString(), factory.CreateCount);
    }

    private static void SetupTree(ITfsClient client, params TfsWorkItem[] items)
    {
        Dictionary<int, TfsWorkItem> byId = items.ToDictionary(static item => item.Id);
        client.GetWorkItemsBatchAsync(Arg.Any<IReadOnlyList<int>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<TfsWorkItem>>(
                call.Arg<IReadOnlyList<int>>()
                    .Where(byId.ContainsKey)
                    .Select(id => byId[id])
                    .ToList()));
    }

    private static TfsWorkItem CreateWorkItem(
        int id,
        string title,
        string? description = null,
        int? parentId = null,
        int? childId = null,
        string project = "Demo",
        string state = "Active")
    {
        List<TfsWorkItemRelation> relations = [];
        if (parentId is { } parent)
        {
            relations.Add(new TfsWorkItemRelation
            {
                Rel = WorkItemFields.ParentRelation,
                TargetId = parent,
            });
        }

        if (childId is { } child)
        {
            relations.Add(new TfsWorkItemRelation
            {
                Rel = "System.LinkTypes.Hierarchy-Forward",
                TargetId = child,
            });
        }

        Dictionary<string, string> fields = new(StringComparer.OrdinalIgnoreCase)
        {
            ["System.WorkItemType"] = "User Story",
            [WorkItemFields.Title] = title,
            ["System.TeamProject"] = project,
            ["System.State"] = state,
            ["Custom.Notes"] = "note",
        };
        if (description is not null)
        {
            fields[WorkItemFields.Description] = description;
        }

        return new TfsWorkItem
        {
            Id = id,
            Rev = 1,
            Fields = fields,
            Relations = relations,
        };
    }

    private static int CountOccurrences(string text, string value)
    {
        int count = 0;
        int index = 0;
        while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += value.Length;
        }

        return count;
    }

    private sealed class CountingTfsClientFactory : ITfsClientFactory
    {
        private readonly ITfsClient _client;

        public CountingTfsClientFactory(ITfsClient client) => _client = client;

        public int CreateCount { get; private set; }

        public ITfsClient Create(TfsClientOptions options)
        {
            CreateCount++;
            return _client;
        }

        public void Release(ITfsClient client)
        {
            // Test substitutes own no unmanaged resources.
        }
    }

    private sealed record PullResult(int ExitCode, string Output, string Diagnostics, int FactoryCreateCount);
}
