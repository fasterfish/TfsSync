using Spectre.Console;
using TfsSync.Cli.Commands;
using TfsSync.Cli.Infrastructure;
using TfsSync.Core.Application.Api;
using TfsSync.Core.Domain;
using TfsSync.Core.Infrastructure.Markdown;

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
    public void Inspect_Help_ListsFieldFilteringAndYamlOptions()
    {
        (int exitCode, string output) = CliRunner.Run("inspect", "--help");

        exitCode.ShouldBe(0);
        output.ShouldContain("--yaml");
        output.ShouldContain("--markdown");
        output.ShouldContain("--fields");
        output.ShouldContain("--all-fields");
        output.ShouldContain("--skip-server-readonly");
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

    [Fact]
    public async Task Inspect_WithYaml_WritesCleanManifestToStdout()
    {
        InspectSettings settings = CreateSettings();
        settings.Yaml = true;
        settings.Verbose = true;

        InspectResult result = await RunInspectAsync(settings, CreateClient());

        result.ExitCode.ShouldBe(0);
        result.Output.ShouldStartWith("version: \"1\"");
        result.Output.ShouldContain("tfs:");
        result.Output.ShouldContain("  project: Demo");
        result.Output.ShouldContain("items:");
        result.Output.ShouldContain("  - id: 42");
        result.Output.ShouldContain("    type: User Story");
        result.Output.ShouldContain("    title: Hello");
        result.Output.ShouldContain("    htmlProfile: plain");
        result.Output.ShouldContain("    description: |");
        result.Output.ShouldContain("<div>Hello</div>");
        result.Output.ShouldContain("Custom.Notes: note");
        result.Output.ShouldContain("      parent: 7");
        result.Output.ShouldNotContain("System.CreatedDate");
        result.Output.ShouldNotContain("[cli]");
        result.Diagnostics.ShouldContain("[cli]");
    }

    [Fact]
    public async Task Inspect_WithFieldMask_FiltersTableOutput()
    {
        InspectSettings settings = CreateSettings();
        settings.Fields = "Custom.*";

        InspectResult result = await RunInspectAsync(settings, CreateClient());

        result.ExitCode.ShouldBe(0);
        result.Output.ShouldContain("Custom.Notes");
        result.Output.ShouldNotContain("System.State");
        result.Output.ShouldNotContain("Microsoft.VSTS.Common.Priority");
    }

    [Fact]
    public async Task Inspect_WithAllFields_ShowsSystemAndAuditFields()
    {
        InspectSettings settings = CreateSettings();
        settings.AllFields = true;

        InspectResult result = await RunInspectAsync(settings, CreateClient());

        result.ExitCode.ShouldBe(0);
        result.Output.ShouldContain("System.CreatedDate");
        result.Output.ShouldContain("System.Title");
    }

    [Fact]
    public async Task Inspect_DefaultTableMode_ShowsTypeTitleAndDescription()
    {
        InspectSettings settings = CreateSettings();

        InspectResult result = await RunInspectAsync(settings, CreateClient());

        result.ExitCode.ShouldBe(0);
        result.Output.ShouldContain("System.WorkItemType");
        result.Output.ShouldContain("System.Title");
        result.Output.ShouldContain("System.Description");
        result.Output.ShouldContain("Hello");
    }

    [Fact]
    public async Task Inspect_WithServerReadOnlyLookup_SkipsReadOnlyFields()
    {
        InspectSettings settings = CreateSettings();
        settings.AllFields = true;
        settings.SkipServerReadOnly = true;
        ITfsClient client = CreateClient();
        IReadOnlySet<string> readOnlyFields = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "System.State",
        };
        client.GetReadOnlyFieldReferencesAsync("Demo", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(readOnlyFields));

        InspectResult result = await RunInspectAsync(settings, client);

        result.ExitCode.ShouldBe(0);
        result.Output.ShouldContain("Custom.Notes");
        result.Output.ShouldNotContain("System.State");
        await client.Received(1).GetReadOnlyFieldReferencesAsync(
            "Demo",
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Inspect_WithYamlOnNarrowConsole_DoesNotWrapLongLines()
    {
        InspectSettings settings = CreateSettings();
        settings.Yaml = true;
        string title = new string('T', 130);
        string description = $"<div>{new string('D', 130)}</div>";
        TfsWorkItem workItem = CreateWorkItem() with
        {
            Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["System.WorkItemType"] = "User Story",
                ["System.Title"] = title,
                ["System.Description"] = description,
                ["System.TeamProject"] = "Demo",
                ["System.State"] = "Active",
            },
        };

        InspectResult result = await RunInspectAsync(settings, CreateClient(workItem), width: 40);

        result.ExitCode.ShouldBe(0);
        result.Output.ShouldContain($"    title: {title}");
        result.Output.ShouldContain(description);
    }

    [Fact]
    public async Task Inspect_WithYamlAndRelations_EmitsAliasesAndComments()
    {
        InspectSettings settings = CreateSettings();
        settings.Yaml = true;
        TfsWorkItem workItem = CreateWorkItem(
        [
            CreateRelation(WorkItemFields.ParentRelation, 7),
            CreateRelation("System.LinkTypes.Related", 8, "blocks 8"),
            CreateRelation("System.LinkTypes.Hierarchy-Forward", 9),
        ]);

        InspectResult result = await RunInspectAsync(settings, CreateClient(workItem));

        result.ExitCode.ShouldBe(0);
        result.Output.ShouldContain("      parent: 7");
        result.Output.ShouldContain("      related:");
        result.Output.ShouldContain("        - target: 8");
        result.Output.ShouldContain("          comment: blocks 8");
        result.Output.ShouldNotContain("Hierarchy-Forward");
        result.Output.ShouldNotContain("target: 9");
    }

    [Fact]
    public async Task Inspect_MarkdownWithoutYaml_ReturnsInvalidInput()
    {
        InspectSettings settings = CreateSettings();
        settings.Markdown = true;
        ITfsClient client = CreateClient();

        InspectResult result = await RunInspectAsync(settings, client);

        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("--markdown requires --yaml");
        await client.DidNotReceive().GetWorkItemAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Inspect_WithYamlAndMarkdown_ConvertsDescriptionAndOmitsPlainProfile()
    {
        InspectSettings settings = CreateSettings();
        settings.Yaml = true;
        settings.Markdown = true;
        TfsWorkItem workItem = CreateWorkItem() with
        {
            Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["System.WorkItemType"] = "User Story",
                ["System.Title"] = "Hello",
                ["System.Description"] = "<div><p>Hello <strong>world</strong></p></div>",
                ["System.TeamProject"] = "Demo",
                ["System.State"] = "Active",
            },
        };

        InspectResult result = await RunInspectAsync(settings, CreateClient(workItem));

        result.ExitCode.ShouldBe(0);
        result.Output.ShouldContain("    description: |");
        result.Output.ShouldContain("Hello **world**");
        result.Output.ShouldNotContain("htmlProfile");
    }

    [Fact]
    public async Task Inspect_WhenServerFails_ReturnsRuntimeError()
    {
        InspectSettings settings = CreateSettings();
        ITfsClient client = Substitute.For<ITfsClient>();
        client.GetWorkItemAsync(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<TfsWorkItem>(new TfsApiException("server exploded")));

        InspectResult result = await RunInspectAsync(settings, client);

        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("server exploded");
    }

    private static InspectSettings CreateSettings() =>
        new()
        {
            Id = 42,
            Server = "https://dev.azure.com/org/",
            Auth = "none",
        };

    private static ITfsClient CreateClient(TfsWorkItem? workItem = null)
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        client.GetWorkItemAsync(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(workItem ?? CreateWorkItem()));
        return client;
    }

    private static TfsWorkItem CreateWorkItem(IReadOnlyList<TfsWorkItemRelation>? relations = null) =>
        new()
        {
            Id = 42,
            Rev = 3,
            Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["System.WorkItemType"] = "User Story",
                ["System.Title"] = "Hello",
                ["System.Description"] = "<div>Hello</div>",
                ["System.TeamProject"] = "Demo",
                ["System.State"] = "Active",
                ["System.CreatedDate"] = "2026-01-01T00:00:00Z",
                ["Custom.Notes"] = "note",
                ["Microsoft.VSTS.Common.Priority"] = "2",
            },
            Relations = relations ?? [CreateRelation(WorkItemFields.ParentRelation, 7)],
        };

    private static TfsWorkItemRelation CreateRelation(string rel, int targetId, string? comment = null) =>
        new()
        {
            Rel = rel,
            TargetId = targetId,
            Attributes = comment is null
                ? new Dictionary<string, string>(StringComparer.Ordinal)
                : new Dictionary<string, string>(StringComparer.Ordinal) { ["comment"] = comment },
        };

    private static async Task<InspectResult> RunInspectAsync(
        InspectSettings settings,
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
        ITfsClientFactory factory = new StubTfsClientFactory(client);
        InspectCommand command = new InspectCommand(logger, console, factory, new HtmlToMarkdownConverter());

        int exitCode = await command.ExecuteAsync(null!, settings, TestContext.Current.CancellationToken);
        return new InspectResult(exitCode, writer.ToString(), diagnostics.ToString());
    }

    private sealed class StubTfsClientFactory : ITfsClientFactory
    {
        private readonly ITfsClient _client;

        public StubTfsClientFactory(ITfsClient client) => _client = client;

        public ITfsClient Create(TfsClientOptions options) => _client;

        public void Release(ITfsClient client)
        {
            // Test substitutes own no unmanaged resources.
        }
    }

    private sealed record InspectResult(int ExitCode, string Output, string Diagnostics);
}
