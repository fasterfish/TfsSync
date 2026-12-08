using TfsSync.Core.Application.Api;
using TfsSync.Core.Application.Html;
using TfsSync.Core.Application.Sync;
using TfsSync.Core.Domain;
using TfsSync.Core.Infrastructure.Markdown;

namespace TfsSync.Core.Tests.Application;

public sealed class SyncExecutorIdentityTests
{
    private static readonly Uri BaseUrl = new("https://dev.azure.com/org/");
    private static readonly MarkdownCanonicalizer Canonicalizer =
        new(new HtmlTransformer());

    [Theory]
    [InlineData("System.AssignedTo", "Ivanov Ivan <DOMAIN\\i.ivanov>")]
    [InlineData("System.AssignedTo", "Ivanov Ivan <i.ivanov@corp.local>")]
    [InlineData("Microsoft.VSTS.Common.ResolvedBy", "Ivanov Ivan <DOMAIN\\i.ivanov>")]
    [InlineData("Microsoft.VSTS.Common.ResolvedBy", "Ivanov Ivan <i.ivanov@corp.local>")]
    [InlineData("Custom.Reviewer", "Ivanov Ivan <DOMAIN\\i.ivanov>")]
    [InlineData("Custom.Reviewer", "Ivanov Ivan <i.ivanov@corp.local>")]
    [InlineData("Custom.Reviewer", "  ivanov   IVAN  <DOMAIN\\I.IVANOV>")]
    public async Task ExecuteAsync_IdentityFieldMatchingDisplayName_ReturnsUnchanged(
        string fieldName,
        string current)
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        client.GetWorkItemAsync(3, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(WorkItem(3, fieldName, current)));

        SyncExecutionResult result = await ExecuteAsync(client, fieldName, "Ivanov Ivan");

        result.Items.ShouldHaveSingleItem().Outcome.ShouldBe(SyncItemOutcome.Unchanged);
        await client.DidNotReceive().UpdateWorkItemAsync(
            Arg.Any<int>(),
            Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("System.AssignedTo", "Petrov Petr <DOMAIN\\p.petrov>")]
    [InlineData("Microsoft.VSTS.Common.ResolvedBy", "Petrov Petr <p.petrov@corp.local>")]
    [InlineData("Custom.Reviewer", "Petrov Petr <DOMAIN\\p.petrov>")]
    public async Task ExecuteAsync_IdentityFieldWithDifferentDisplayName_ReturnsUpdated(
        string fieldName,
        string current)
    {
        ITfsClient client = CreateUpdatingClient(3, fieldName, current);

        SyncExecutionResult result = await ExecuteAsync(client, fieldName, "Ivanov Ivan");

        result.Items.ShouldHaveSingleItem().Outcome.ShouldBe(SyncItemOutcome.Updated);
        await client.Received(1).UpdateWorkItemAsync(
            3,
            Arg.Is<IReadOnlyList<WorkItemPatchOperation>>(operations =>
                operations.Any(operation => operation.Path == $"/fields/{fieldName}")),
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("System.AssignedTo", null)]
    [InlineData("System.AssignedTo", "")]
    [InlineData("Custom.Reviewer", null)]
    [InlineData("Custom.Reviewer", "")]
    public async Task ExecuteAsync_IdentityFieldAssignedFromEmpty_ReturnsUpdated(
        string fieldName,
        string? current)
    {
        ITfsClient client = current is null
            ? CreateUpdatingClient(3, fields: EmptyFields())
            : CreateUpdatingClient(3, fieldName, current);

        SyncExecutionResult result = await ExecuteAsync(client, fieldName, "Ivanov Ivan");

        result.Items.ShouldHaveSingleItem().Outcome.ShouldBe(SyncItemOutcome.Updated);
    }

    [Theory]
    [InlineData("System.AssignedTo")]
    [InlineData("Microsoft.VSTS.Common.ResolvedBy")]
    [InlineData("Custom.Reviewer")]
    public async Task ExecuteAsync_IdentityFieldCleared_ReturnsUpdated(string fieldName)
    {
        ITfsClient client = CreateUpdatingClient(3, fieldName, "Ivanov Ivan <DOMAIN\\i.ivanov>");

        SyncExecutionResult result = await ExecuteAsync(client, fieldName, "");

        result.Items.ShouldHaveSingleItem().Outcome.ShouldBe(SyncItemOutcome.Updated);
        await client.Received(1).UpdateWorkItemAsync(
            3,
            Arg.Is<IReadOnlyList<WorkItemPatchOperation>>(operations =>
                operations.Any(operation => operation.Path == $"/fields/{fieldName}")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_ExplicitFullIdentityChange_ReturnsUpdated()
    {
        const string FieldName = "System.AssignedTo";
        ITfsClient client = CreateUpdatingClient(3, FieldName, "Ivanov Ivan <DOMAIN\\user1>");

        SyncExecutionResult result = await ExecuteAsync(
            client,
            FieldName,
            "Ivanov Ivan <DOMAIN\\user2>");

        result.Items.ShouldHaveSingleItem().Outcome.ShouldBe(SyncItemOutcome.Updated);
    }

    [Theory]
    [InlineData("Custom.Reviewer", "Value <abc>")]
    [InlineData("Custom.Reviewer", "Value <not an account>")]
    public async Task ExecuteAsync_NonIdentityAngleBrackets_ReturnsUpdated(
        string fieldName,
        string current)
    {
        ITfsClient client = CreateUpdatingClient(3, fieldName, current);

        SyncExecutionResult result = await ExecuteAsync(client, fieldName, "Value");

        result.Items.ShouldHaveSingleItem().Outcome.ShouldBe(SyncItemOutcome.Updated);
    }

    private static async Task<SyncExecutionResult> ExecuteAsync(
        ITfsClient client,
        string fieldName,
        string desired) =>
        await new SyncExecutor(client, BaseUrl).ExecuteAsync(
            CreatePlan(fieldName, desired),
            TestContext.Current.CancellationToken);

    private static ITfsClient CreateUpdatingClient(
        int id,
        string? fieldName = null,
        string? current = null,
        IReadOnlyDictionary<string, string>? fields = null)
    {
        ITfsClient client = Substitute.For<ITfsClient>();
        client.GetWorkItemAsync(id, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(fields is null
                ? WorkItem(id, fieldName!, current!)
                : new TfsWorkItem { Id = id, Rev = 1, Fields = fields }));
        client.UpdateWorkItemAsync(
                Arg.Any<int>(),
                Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TfsWorkItem { Id = id, Rev = 2 }));
        return client;
    }

    private static TfsWorkItem WorkItem(int id, string fieldName, string value) =>
        new()
        {
            Id = id,
            Rev = 1,
            Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                [fieldName] = value,
            },
        };

    private static Dictionary<string, string> EmptyFields() =>
        new(StringComparer.OrdinalIgnoreCase);

    private static SyncPlan CreatePlan(string fieldName, string desired)
    {
        ResolvedWorkItem item = new()
        {
            Key = "root",
            Project = "P",
            Id = 3,
            Spec = new WorkItemSpec
            {
                WorkItemType = "Task",
                Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    [fieldName] = desired,
                },
            },
        };

        Result<SyncPlan> result = SyncPlanner.Create([item], "P", Canonicalizer);
        result.IsSuccess.ShouldBeTrue();
        return result.Value;
    }
}
