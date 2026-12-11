using System.Text.Json;
using Spectre.Console;
using TfsSync.Cli.Commands;
using TfsSync.Cli.Infrastructure;
using TfsSync.Cli.Services;
using TfsSync.Core.Application.Api;
using TfsSync.Core.Application.Html;
using TfsSync.Core.Domain;
using TfsSync.Core.Infrastructure.Markdown;

namespace TfsSync.Cli.Tests;

public sealed class ApplySelectiveTests
{
    [Fact]
    public void Apply_Help_ListsOnlyAndWithChildren()
    {
        (int exitCode, string output) = CliRunner.Run("apply", "--help");

        exitCode.ShouldBe(0);
        output.ShouldContain("--only");
        output.ShouldContain("--with-children");
    }

    [Fact]
    public void Apply_WithChildrenWithoutOnly_ReturnsInvalidInput()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        string manifest = directory.WriteFile("manifest.yaml", MinimalManifest);

        (int exitCode, string output) = CliRunner.Run("apply", manifest, "--with-children");

        exitCode.ShouldBe(2);
        output.ShouldContain("--with-children requires --only");
    }

    [Fact]
    public void Apply_DryRun_Only_FiltersItems()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        string manifest = directory.WriteFile(
            "manifest.yaml",
            """
            version: "1"
            tfs:
              project: P
            items:
              - id: alpha
                type: Task
                title: "Alpha"
              - id: beta
                type: Task
                title: "Beta"
              - id: gamma
                type: Task
                title: "Gamma"
            """);

        (int exitCode, string output) = CliRunner.Run(
            "apply",
            manifest,
            "--dry-run",
            "--only",
            "beta",
            "--json");

        exitCode.ShouldBe(0, output);
        using JsonDocument document = JsonDocument.Parse(output);
        document.RootElement.GetProperty("createCount").GetInt32().ShouldBe(1);
        JsonElement items = document.RootElement.GetProperty("items");
        items.GetArrayLength().ShouldBe(1);
        items[0].GetProperty("localId").GetString().ShouldBe("beta");
    }

    [Fact]
    public void Apply_DryRun_OnlyWithChildren_FiltersTree()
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
                title: "Root"
              - id: child
                type: Task
                title: "Child"
                links:
                  parent: root
              - id: grandchild
                type: Task
                title: "Grandchild"
                links:
                  parent: child
              - id: other
                type: Task
                title: "Other"
            """);

        (int exitCode, string output) = CliRunner.Run(
            "apply",
            manifest,
            "--dry-run",
            "--only",
            "root",
            "--with-children",
            "--json");

        exitCode.ShouldBe(0, output);
        using JsonDocument document = JsonDocument.Parse(output);
        document.RootElement.GetProperty("createCount").GetInt32().ShouldBe(3);
        string[] localIds = [.. document.RootElement.GetProperty("items").EnumerateArray()
            .Select(static item => item.GetProperty("localId").GetString() ?? string.Empty)];
        localIds.ShouldBe(["root", "child", "grandchild"]);
    }

    [Fact]
    public async Task Apply_OnlineDryRun_Only_QueriesOnlySelectedItems()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        string manifest = directory.WriteFile(
            "manifest.yaml",
            """
            version: "1"
            tfs:
              project: P
            items:
              - id: 4242
                title: "New 4242"
              - id: 5000
                title: "New 5000"
            """);

        ITfsClient client = Substitute.For<ITfsClient>();
        SetupGet(client, Existing(4242, (WorkItemFields.Title, "Old 4242")));
        SetupGet(client, Existing(5000, (WorkItemFields.Title, "Old 5000")));

        ApplySettings settings = OnlineSettings(manifest);
        settings.Only = ["4242"];
        ApplyResult result = await RunAsync(settings, client);

        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("4242");
        result.Output.ShouldNotContain("5000");
        await client.Received(1).GetWorkItemAsync(4242, Arg.Any<CancellationToken>());
        await client.DidNotReceive().GetWorkItemAsync(5000, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Apply_OnlineDryRun_UnknownOnly_FailsBeforeAnyHttpCall()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        string manifest = directory.WriteFile(
            "manifest.yaml",
            """
            version: "1"
            tfs:
              project: P
            items:
              - id: 4242
                title: "New"
            """);

        ITfsClient client = Substitute.For<ITfsClient>();
        ApplySettings settings = OnlineSettings(manifest, json: true);
        settings.Only = ["missing"];
        ApplyResult result = await RunAsync(settings, client);

        result.ExitCode.ShouldBe(2);
        result.Output.ShouldBeEmpty();
        result.Diagnostics.ShouldContain("Invalid --only selection");
        result.FactoryCreateCount.ShouldBe(0);
        client.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task Apply_OnlineDryRun_MissingCreateParent_FailsBeforeAnyHttpCall()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        string manifest = directory.WriteFile(
            "manifest.yaml",
            """
            version: "1"
            tfs:
              project: P
            items:
              - id: parent
                type: Task
                title: "Parent"
              - id: child
                type: Task
                title: "Child"
                links:
                  parent: parent
            """);

        ITfsClient client = Substitute.For<ITfsClient>();
        ApplySettings settings = OnlineSettings(manifest, json: true);
        settings.Only = ["child"];
        ApplyResult result = await RunAsync(settings, client);

        result.ExitCode.ShouldBe(2);
        result.Output.ShouldBeEmpty();
        result.Diagnostics.ShouldContain("Invalid --only selection");
        result.Diagnostics.ShouldContain("uncreated parent");
        result.FactoryCreateCount.ShouldBe(0);
        client.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task Apply_Live_Only_CreatesAndUpdatesOnlySelectedItemsAndWritesBackSelectedIds()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        string manifest = directory.WriteFile(
            "manifest.yaml",
            """
            version: "1"
            writeBack: true
            tfs:
              project: P
            items:
              - id: 4242
                title: "New title"
              - id: alpha
                type: Task
                title: "Alpha"
              - id: beta
                type: Task
                title: "Beta"
            """);

        ITfsClient client = Substitute.For<ITfsClient>();
        SetupGet(client, Existing(4242, (WorkItemFields.Title, "Old title")));
        client.UpdateWorkItemAsync(4242, Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TfsWorkItem { Id = 4242, Rev = 4 }));
        client.CreateWorkItemAsync(
                "P",
                "Task",
                Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TfsWorkItem { Id = 501, Rev = 1 }));

        ApplySettings settings = new()
        {
            Manifest = manifest,
            Only = ["4242", "alpha"],
            WriteBack = true,
            Json = true,
            Server = "https://tfs.local/tfs/DefaultCollection/",
            Auth = "none",
        };
        ApplyResult result = await RunAsync(settings, client);

        result.ExitCode.ShouldBe(0, result.Output);
        using JsonDocument document = JsonDocument.Parse(result.Output);
        JsonElement root = document.RootElement;
        root.GetProperty("createdCount").GetInt32().ShouldBe(1);
        root.GetProperty("updatedCount").GetInt32().ShouldBe(1);
        root.GetProperty("items").GetArrayLength().ShouldBe(2);

        await client.Received(1).CreateWorkItemAsync(
            "P",
            "Task",
            Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
            Arg.Any<CancellationToken>());
        await client.Received(1).UpdateWorkItemAsync(
            4242,
            Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
            Arg.Any<CancellationToken>());

        string patched = await File.ReadAllTextAsync(manifest, TestContext.Current.CancellationToken);
        patched.ShouldContain("  - id: 501");
        patched.ShouldContain("  - id: beta");
        patched.ShouldNotContain("  - id: alpha");
    }

    private const string MinimalManifest =
        """
        version: "1"
        tfs:
          project: P
        items:
          - id: alpha
            type: Task
            title: "Alpha"
        """;

    private static ApplySettings OnlineSettings(string manifest, bool json = false) => new()
    {
        Manifest = manifest,
        DryRun = true,
        Online = true,
        Json = json,
        Server = "https://tfs.local/tfs/DefaultCollection/",
        Auth = "none",
    };

    private static async Task<ApplyResult> RunAsync(ApplySettings settings, ITfsClient client)
    {
        StringWriter writer = new StringWriter();
        IAnsiConsole console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            ColorSystem = ColorSystemSupport.NoColors,
            Out = new AnsiConsoleOutput(writer),
        });
        console.Profile.Width = 240;

        using StringWriter diagnostics = new StringWriter();
        StderrDiagnosticLogger logger = new StderrDiagnosticLogger(diagnostics);
        CountingTfsClientFactory factory = new CountingTfsClientFactory(client);
        ApplyCommand command = new ApplyCommand(
            new ManifestService(),
            new MarkdownCanonicalizer(new HtmlTransformer()),
            factory,
            logger,
            console,
            diagnostics);

        int exitCode = await command.ExecuteAsync(null!, settings, TestContext.Current.CancellationToken);
        return new ApplyResult(exitCode, writer.ToString(), diagnostics.ToString(), factory.CreateCount);
    }

    private static void SetupGet(ITfsClient client, TfsWorkItem existing)
    {
        client.GetWorkItemAsync(existing.Id, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(existing));
    }

    private static TfsWorkItem Existing(int id, params (string Key, string Value)[] fields) => new()
    {
        Id = id,
        Rev = 3,
        Fields = fields.ToDictionary(
            static field => field.Key,
            static field => field.Value,
            StringComparer.OrdinalIgnoreCase),
    };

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

    private sealed record ApplyResult(int ExitCode, string Output, string Diagnostics, int FactoryCreateCount);
}
