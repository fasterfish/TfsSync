using System.Text.Json;
using Spectre.Console;
using TfsSync.Cli.Commands;
using TfsSync.Cli.Infrastructure;
using TfsSync.Core.Application.Api;
using TfsSync.Core.Domain;

namespace TfsSync.Cli.Tests;

public sealed class QueryCommandTests
{
    [Fact]
    public void Query_Help_ListsAllOptions()
    {
        (int exitCode, string output) = CliRunner.Run("query", "--help");

        exitCode.ShouldBe(0);
        output.ShouldContain("--wiql");
        output.ShouldContain("--project");
        output.ShouldContain("--state");
        output.ShouldContain("--type");
        output.ShouldContain("--area");
        output.ShouldContain("--iteration");
        output.ShouldContain("--assigned-to");
        output.ShouldContain("--tag");
        output.ShouldContain("--top");
        output.ShouldContain("--json");
    }

    [Fact]
    public async Task Query_WiqlWithStructuredFilter_ReturnsInvalidInputWithoutClient()
    {
        await AssertInvalidAsync(
            new QuerySettings { Wiql = "SELECT [System.Id] FROM WorkItems", Project = "P", State = "Active" },
            "cannot be combined");
    }

    [Fact]
    public async Task Query_BlankWiql_ReturnsInvalidInputWithoutClient()
    {
        await AssertInvalidAsync(
            new QuerySettings { Wiql = "   ", Project = "P" },
            "must not be blank");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public async Task Query_NonPositiveTop_ReturnsInvalidInputWithoutClient(int top)
    {
        await AssertInvalidAsync(new QuerySettings { Project = "P", Top = top }, "positive integer");
    }

    [Fact]
    public async Task Query_MissingProject_ReturnsInvalidInputWithoutClient()
    {
        string? previous = Environment.GetEnvironmentVariable("TFS_PROJECT");
        Environment.SetEnvironmentVariable("TFS_PROJECT", null);
        try
        {
            await AssertInvalidAsync(new QuerySettings(), "project is required");
        }
        finally
        {
            Environment.SetEnvironmentVariable("TFS_PROJECT", previous);
        }
    }

    [Fact]
    public async Task Query_StructuredFilters_BuildWiqlAndApplyTopBeforeBatchFetch()
    {
        QuerySettings settings = CreateSettings();
        settings.State = "Active";
        settings.WorkItemType = "Bug";
        settings.AreaPath = "Demo\\Area";
        settings.Top = 2;
        ITfsClient client = Substitute.For<ITfsClient>();
        client.QueryWorkItemIdsAsync(
                "Demo",
                Arg.Is<string>(wiql => wiql.Contains("[System.State] = 'Active'", StringComparison.Ordinal)
                    && wiql.Contains("[System.WorkItemType] = 'Bug'", StringComparison.Ordinal)
                    && wiql.Contains("[System.AreaPath] UNDER 'Demo\\Area'", StringComparison.Ordinal)
                    && wiql.EndsWith("ORDER BY [System.ChangedDate] DESC, [System.Id] DESC", StringComparison.Ordinal)),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<int>>([1, 2, 3, 4, 5]));
        List<int>? requested = null;
        SetupBatch(
            client,
            ids => requested = [.. ids],
            CreateItem(1, "Bug", "First bug"),
            CreateItem(2, "Bug", "Second bug"),
            CreateItem(3, "Bug", "Third bug"),
            CreateItem(4, "Bug", "Fourth bug"),
            CreateItem(5, "Bug", "Fifth bug"));

        QueryResult result = await RunQueryAsync(settings, client);

        result.ExitCode.ShouldBe(0, result.Output);
        requested.ShouldNotBeNull();
        requested.ShouldBe([1, 2]);
        result.Output.ShouldContain("Showing 2 of 5 work item(s).");
        result.Output.ShouldContain("First bug");
        result.Output.ShouldContain("Second bug");
        result.Output.ShouldNotContain("Third bug");
    }

    [Fact]
    public async Task Query_Json_WritesStrictJsonToStdoutAndDiagnosticsToStderr()
    {
        QuerySettings settings = CreateSettings();
        settings.Json = true;
        settings.Verbose = true;
        settings.AssignedTo = "@Me";
        settings.Tag = "regression";
        ITfsClient client = Substitute.For<ITfsClient>();
        client.QueryWorkItemIdsAsync(
                "Demo",
                Arg.Is<string>(wiql => wiql.Contains("[System.AssignedTo] = @Me", StringComparison.Ordinal)
                    && wiql.Contains("[System.Tags] CONTAINS 'regression'", StringComparison.Ordinal)),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<int>>([7]));
        SetupBatch(client, null, CreateItem(7, "Bug", "Crash", tags: "alpha; beta"));

        QueryResult result = await RunQueryAsync(settings, client);

        result.ExitCode.ShouldBe(0, result.Output);
        using JsonDocument document = JsonDocument.Parse(result.Output);
        JsonElement root = document.RootElement;
        root.GetProperty("project").GetString().ShouldBe("Demo");
        root.GetProperty("totalCount").GetInt32().ShouldBe(1);
        root.GetProperty("returnedCount").GetInt32().ShouldBe(1);
        root.GetProperty("truncated").GetBoolean().ShouldBeFalse();
        JsonElement item = root.GetProperty("items")[0];
        item.GetProperty("id").GetInt32().ShouldBe(7);
        item.GetProperty("workItemType").GetString().ShouldBe("Bug");
        item.GetProperty("title").GetString().ShouldBe("Crash");
        item.GetProperty("tags").EnumerateArray().Select(static tag => tag.GetString())
            .ShouldBe(["alpha", "beta"]);
        result.Diagnostics.ShouldContain("[cli]");
        result.Output.ShouldNotContain("[cli]");
    }

    [Fact]
    public async Task Query_Json_ApiError_KeepsStdoutCleanAndReturnsRuntimeError()
    {
        QuerySettings settings = CreateSettings();
        settings.Json = true;
        settings.Verbose = true;
        ITfsClient client = Substitute.For<ITfsClient>();
        client.QueryWorkItemIdsAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>())
            .Returns<Task<IReadOnlyList<int>>>(_ => throw new TfsApiException("server exploded"));

        QueryResult result = await RunQueryAsync(settings, client);

        result.ExitCode.ShouldBe(1);
        result.Output.ShouldBeEmpty();
        result.Diagnostics.ShouldContain("server exploded");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Query_EmptyResult_SkipsBatchFetch(bool json)
    {
        QuerySettings settings = CreateSettings();
        settings.Json = json;
        ITfsClient client = Substitute.For<ITfsClient>();
        client.QueryWorkItemIdsAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<int>>([]));

        QueryResult result = await RunQueryAsync(settings, client);

        result.ExitCode.ShouldBe(0, result.Output);
        await client.DidNotReceive().GetWorkItemsBatchAsync(
            Arg.Any<IReadOnlyList<int>>(),
            Arg.Any<CancellationToken>());
        if (json)
        {
            using JsonDocument document = JsonDocument.Parse(result.Output);
            document.RootElement.GetProperty("totalCount").GetInt32().ShouldBe(0);
            document.RootElement.GetProperty("items").GetArrayLength().ShouldBe(0);
        }
        else
        {
            result.Output.ShouldContain("No work items matched.");
        }
    }

    [Fact]
    public async Task Query_Project_FallsBackToProjectEnvironmentVariable()
    {
        QuerySettings settings = CreateSettings();
        settings.Project = null;
        ITfsClient client = Substitute.For<ITfsClient>();
        client.QueryWorkItemIdsAsync(
                "EnvProject",
                Arg.Any<string>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<int>>([1]));
        SetupBatch(client, null, CreateItem(1, "Task", "From environment"));

        string? previous = Environment.GetEnvironmentVariable("TFS_PROJECT");
        Environment.SetEnvironmentVariable("TFS_PROJECT", "EnvProject");
        QueryResult result;
        try
        {
            result = await RunQueryAsync(settings, client);
        }
        finally
        {
            Environment.SetEnvironmentVariable("TFS_PROJECT", previous);
        }

        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("From environment");
        await client.Received(1).QueryWorkItemIdsAsync(
            "EnvProject",
            Arg.Any<string>(),
            Arg.Any<CancellationToken>());
    }

    private static QuerySettings CreateSettings() =>
        new()
        {
            Server = "https://dev.azure.com/org/",
            Auth = "none",
            Project = "Demo",
        };

    private static async Task AssertInvalidAsync(QuerySettings settings, string message)
    {
        ITfsClient client = Substitute.For<ITfsClient>();

        QueryResult result = await RunQueryAsync(settings, client);

        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain(message);
        result.FactoryCreateCount.ShouldBe(0);
        await client.DidNotReceive().QueryWorkItemIdsAsync(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<CancellationToken>());
    }

    private static async Task<QueryResult> RunQueryAsync(QuerySettings settings, ITfsClient client)
    {
        StringWriter writer = new StringWriter();
        IAnsiConsole console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            ColorSystem = ColorSystemSupport.NoColors,
            Out = new AnsiConsoleOutput(writer),
        });

        using StringWriter diagnostics = new StringWriter();
        StderrDiagnosticLogger logger = new StderrDiagnosticLogger(diagnostics);
        CountingTfsClientFactory factory = new CountingTfsClientFactory(client);
        QueryCommand command = new QueryCommand(logger, console, diagnostics, factory);

        int exitCode = await command.ExecuteAsync(null!, settings, TestContext.Current.CancellationToken);
        return new QueryResult(exitCode, writer.ToString(), diagnostics.ToString(), factory.CreateCount);
    }

    private static void SetupBatch(
        ITfsClient client,
        Action<IReadOnlyList<int>>? captureRequest,
        params TfsWorkItem[] items)
    {
        Dictionary<int, TfsWorkItem> byId = items.ToDictionary(static item => item.Id);
        client.GetWorkItemsBatchAsync(Arg.Any<IReadOnlyList<int>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                IReadOnlyList<int> ids = call.Arg<IReadOnlyList<int>>();
                captureRequest?.Invoke(ids);
                return Task.FromResult<IReadOnlyList<TfsWorkItem>>(
                    [.. ids.Where(byId.ContainsKey).Select(id => byId[id])]);
            });
    }

    private static TfsWorkItem CreateItem(int id, string workItemType, string title, string tags = "")
    {
        Dictionary<string, string> fields = new(StringComparer.OrdinalIgnoreCase)
        {
            ["System.WorkItemType"] = workItemType,
            ["System.State"] = "Active",
            ["System.Title"] = title,
            ["System.AssignedTo"] = "Jane Doe <jane@example.com>",
            ["System.AreaPath"] = "Demo\\Area",
            ["System.IterationPath"] = "Demo\\Sprint 1",
        };
        if (tags.Length > 0)
        {
            fields[WorkItemFields.Tags] = tags;
        }

        return new TfsWorkItem
        {
            Id = id,
            Rev = 1,
            Fields = fields,
        };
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

    private sealed record QueryResult(int ExitCode, string Output, string Diagnostics, int FactoryCreateCount);
}
