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

public sealed class ApplyOnlineDryRunTests
{
    [Fact]
    public async Task Apply_OnlineWithoutDryRun_ReturnsInvalidInput()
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
        ApplyResult result = await RunAsync(
            new ApplySettings { Manifest = manifest, Online = true },
            client);

        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("requires --dry-run");
        result.FactoryCreateCount.ShouldBe(0);
    }

    [Fact]
    public async Task Apply_OnlineWithoutUrl_ReturnsInvalidInput()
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
        ApplyResult result;
        string? previousUrl = Environment.GetEnvironmentVariable("TFS_URL");
        Environment.SetEnvironmentVariable("TFS_URL", null);
        try
        {
            result = await RunAsync(
                new ApplySettings { Manifest = manifest, DryRun = true, Online = true },
                client);
        }
        finally
        {
            Environment.SetEnvironmentVariable("TFS_URL", previousUrl);
        }

        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("TFS collection URL is required");
        result.FactoryCreateCount.ShouldBe(0);
    }

    [Fact]
    public async Task Apply_OnlineDryRun_Tree_RendersCreateUpdateAndUnchanged()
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
                title: "New title"
              - id: 5000
                title: "Same"
              - id: new-task
                type: Task
                title: "Brand new"
            """);

        ITfsClient client = Substitute.For<ITfsClient>();
        SetupGet(client, Existing(4242, (WorkItemFields.Title, "Old title")));
        SetupGet(client, Existing(5000, (WorkItemFields.Title, "Same")));

        ApplyResult result = await RunAsync(
            OnlineSettings(manifest),
            client);

        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("UPDATE");
        result.Output.ShouldContain("UNCHANGED");
        result.Output.ShouldContain("CREATE");
        result.Output.ShouldContain("FIELD System.Title: Old title -> New title");
        result.Output.ShouldContain("FIELD System.Title: Brand new");
        result.Output.ShouldContain("Online dry run");
        result.Output.ShouldContain("1 create(s), 1 update(s), 1 unchanged, 0 error(s)");
        result.FactoryCreateCount.ShouldBe(1);
    }

    [Fact]
    public async Task Apply_OnlineDryRun_Json_WritesReadOnlyPayload()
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
                title: "New title"
              - id: 5000
                title: "Same"
              - id: new-task
                type: Task
                title: "Brand new"
            """);

        ITfsClient client = Substitute.For<ITfsClient>();
        SetupGet(client, Existing(4242, (WorkItemFields.Title, "Old title")));
        SetupGet(client, Existing(5000, (WorkItemFields.Title, "Same")));

        ApplyResult result = await RunAsync(
            OnlineSettings(manifest, json: true),
            client);

        result.ExitCode.ShouldBe(0, result.Output);
        using JsonDocument document = JsonDocument.Parse(result.Output);
        JsonElement root = document.RootElement;

        root.GetProperty("dryRun").GetBoolean().ShouldBeTrue();
        root.GetProperty("online").GetBoolean().ShouldBeTrue();
        root.GetProperty("createCount").GetInt32().ShouldBe(1);
        root.GetProperty("updateCount").GetInt32().ShouldBe(1);
        root.GetProperty("unchangedCount").GetInt32().ShouldBe(1);
        root.GetProperty("errorCount").GetInt32().ShouldBe(0);

        JsonElement items = root.GetProperty("items");
        items.GetArrayLength().ShouldBe(3);

        JsonElement updated = items.EnumerateArray()
            .Single(item => item.GetProperty("id").ValueKind == JsonValueKind.Number
                && item.GetProperty("id").GetInt32() == 4242);
        updated.GetProperty("action").GetString().ShouldBe("update");
        updated.GetProperty("currentRev").GetInt32().ShouldBe(3);
        updated.GetProperty("changedFields")[0].GetString().ShouldBe(WorkItemFields.Title);
        JsonElement fieldChange = updated.GetProperty("fieldChanges")[0];
        fieldChange.GetProperty("field").GetString().ShouldBe(WorkItemFields.Title);
        fieldChange.GetProperty("currentValue").GetString().ShouldBe("Old title");
        fieldChange.GetProperty("desiredValue").GetString().ShouldBe("New title");

        JsonElement created = items.EnumerateArray()
            .Single(item => item.GetProperty("localId").GetString() == "new-task");
        created.GetProperty("action").GetString().ShouldBe("create");
        created.GetProperty("id").ValueKind.ShouldBe(JsonValueKind.Null);
        JsonElement createdFieldChange = created.GetProperty("fieldChanges")[0];
        createdFieldChange.GetProperty("currentValue").ValueKind.ShouldBe(JsonValueKind.Null);
        createdFieldChange.GetProperty("desiredValue").GetString().ShouldBe("Brand new");

        result.Output.ShouldNotContain("Sync plan");
    }

    [Fact]
    public async Task Apply_OnlineDryRun_MultipleExistingItems_UsesSingleBatchRead()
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

        IReadOnlyList<TfsWorkItem> existing =
        [
            Existing(4242, (WorkItemFields.Title, "Old 4242")),
            Existing(5000, (WorkItemFields.Title, "Old 5000")),
        ];
        ITfsClient client = Substitute.For<ITfsClient>();
        client.GetWorkItemsBatchAsync(Arg.Any<IReadOnlyList<int>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(existing));

        ApplyResult result = await RunAsync(OnlineSettings(manifest), client);

        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("FIELD System.Title: Old 4242 -> New 4242");
        result.Output.ShouldContain("FIELD System.Title: Old 5000 -> New 5000");
        result.Output.ShouldContain("0 create(s), 2 update(s), 0 unchanged, 0 error(s)");

        await client.Received(1).GetWorkItemsBatchAsync(
            Arg.Is<IReadOnlyList<int>>(ids => ids.SequenceEqual(new[] { 4242, 5000 })),
            Arg.Any<CancellationToken>());
        await client.DidNotReceive().GetWorkItemAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Apply_OnlineDryRun_ItemError_ReturnsRuntimeError()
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
                title: "New title"
            """);

        ITfsClient client = Substitute.For<ITfsClient>();
        client.GetWorkItemAsync(4242, Arg.Any<CancellationToken>())
            .Returns<TfsWorkItem>(_ => throw new TfsApiException("404 Not Found"));

        ApplyResult result = await RunAsync(OnlineSettings(manifest), client);

        result.ExitCode.ShouldBe(1, result.Output);
        result.Output.ShouldContain("ERROR");
        result.Output.ShouldContain("404 Not Found");
        result.Output.ShouldContain("0 create(s), 0 update(s), 0 unchanged, 1 error(s)");
    }

    [Fact]
    public async Task Apply_PlainDryRun_MakesNoHttpRequests()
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
                title: "New title"
            """);

        ITfsClient client = Substitute.For<ITfsClient>();
        ApplyResult result = await RunAsync(
            new ApplySettings { Manifest = manifest, DryRun = true },
            client);

        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("Dry run");
        result.FactoryCreateCount.ShouldBe(0);
        await client.DidNotReceive().GetWorkItemAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Apply_PlainDryRun_RendersAttachmentsAndLocalImages()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        directory.WriteFile("arch.png", "png-bytes");
        directory.WriteFile("spec.pdf", "pdf-bytes");
        string manifest = directory.WriteFile(
            "manifest.yaml",
            """
            version: "1"
            tfs:
              project: P
            items:
              - id: new-task
                type: Task
                title: "With attachments"
                description: "![arch](./arch.png)"
                attachments:
                  - path: spec.pdf
                    comment: "Design"
            """);

        ITfsClient client = Substitute.For<ITfsClient>();
        ApplyResult result = await RunAsync(
            new ApplySettings { Manifest = manifest, DryRun = true },
            client);

        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("ATTACH spec.pdf");
        result.Output.ShouldContain("IMAGE ./arch.png");
        result.FactoryCreateCount.ShouldBe(0);
        client.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task Apply_PlainDryRun_Json_ListsAttachmentNamesWithoutHttpCalls()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        directory.WriteFile("arch.png", "png-bytes");
        directory.WriteFile("spec.pdf", "pdf-bytes");
        string manifest = directory.WriteFile(
            "manifest.yaml",
            """
            version: "1"
            tfs:
              project: P
            items:
              - id: new-task
                type: Task
                title: "With attachments"
                description: "![arch](./arch.png)"
                attachments:
                  - path: spec.pdf
                    comment: "Design"
            """);

        ITfsClient client = Substitute.For<ITfsClient>();
        ApplyResult result = await RunAsync(
            new ApplySettings { Manifest = manifest, DryRun = true, Json = true },
            client);

        result.ExitCode.ShouldBe(0, result.Output);
        using JsonDocument document = JsonDocument.Parse(result.Output);
        document.RootElement.GetProperty("items")[0].GetProperty("attachments")[0].GetString()
            .ShouldBe("spec.pdf");
        result.FactoryCreateCount.ShouldBe(0);
        client.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task Apply_OnlineDryRun_ReportsAttachmentToAddWithoutUpload()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        directory.WriteFile("spec.pdf", "pdf-bytes");
        string manifest = directory.WriteFile(
            "manifest.yaml",
            """
            version: "1"
            tfs:
              project: P
            items:
              - id: 4242
                title: "Same"
                attachments:
                  - path: spec.pdf
            """);

        ITfsClient client = Substitute.For<ITfsClient>();
        SetupGet(client, Existing(4242, (WorkItemFields.Title, "Same")));

        ApplyResult result = await RunAsync(OnlineSettings(manifest), client);

        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("UPDATE");
        result.Output.ShouldContain("+ ATTACH spec.pdf");
        await client.DidNotReceive().UploadAttachmentAsync(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<Stream>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Apply_OnlineDryRun_Json_WritesAttachmentsToAdd()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        directory.WriteFile("spec.pdf", "pdf-bytes");
        string manifest = directory.WriteFile(
            "manifest.yaml",
            """
            version: "1"
            tfs:
              project: P
            items:
              - id: 4242
                title: "Same"
                attachments:
                  - path: spec.pdf
            """);

        ITfsClient client = Substitute.For<ITfsClient>();
        SetupGet(client, Existing(4242, (WorkItemFields.Title, "Same")));

        ApplyResult result = await RunAsync(OnlineSettings(manifest, json: true), client);

        result.ExitCode.ShouldBe(0, result.Output);
        using JsonDocument document = JsonDocument.Parse(result.Output);
        JsonElement item = document.RootElement.GetProperty("items")[0];
        item.GetProperty("action").GetString().ShouldBe("update");
        item.GetProperty("attachmentsToAdd")[0].GetString().ShouldBe("spec.pdf");
        await client.DidNotReceive().UploadAttachmentAsync(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<Stream>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Apply_OnlineDryRun_FormatsDescriptionPreviews()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        const string LongText =
            "This is a very long description that should definitely be truncated in the terminal preview because it exceeds the limit.";
        string manifest = directory.WriteFile(
            "manifest.yaml",
            $"""
            version: "1"
            tfs:
              project: P
            items:
              - id: 4242
                title: "Long"
                description: "{LongText}"
              - id: 5000
                title: "Markup"
                description: "Text"
            """);

        ITfsClient client = Substitute.For<ITfsClient>();
        SetupGet(
            client,
            Existing(4242, (WorkItemFields.Title, "Long"), (WorkItemFields.Description, "<p>Old</p>")));
        SetupGet(
            client,
            Existing(
                5000,
                (WorkItemFields.Title, "Markup"),
                (WorkItemFields.Description, "<p><strong>Text</strong></p>")));

        ApplyResult result = await RunAsync(OnlineSettings(manifest), client);

        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain($"FIELD System.Description: Old -> {LongText[..57]}...");
        result.Output.ShouldNotContain(LongText);
        result.Output.ShouldContain("FIELD System.Description: Text -> (HTML changed)");
    }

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
        return new ApplyResult(exitCode, writer.ToString(), factory.CreateCount);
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

    private sealed record ApplyResult(int ExitCode, string Output, int FactoryCreateCount);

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
