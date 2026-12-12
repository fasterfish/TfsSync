using System.Collections.Frozen;
using System.Security.Cryptography;
using System.Text;
using TfsSync.Core.Application.Api;
using TfsSync.Core.Application.Html;
using TfsSync.Core.Application.Sync;
using TfsSync.Core.Domain;
using TfsSync.Core.Infrastructure.Markdown;
using TfsSync.Core.Tests.TestSupport;

namespace TfsSync.Core.Tests.Application;

public sealed class SyncExecutorAttachmentsTests
{
    private static readonly Uri BaseUrl = new("https://dev.azure.com/org/");
    private static readonly MarkdownCanonicalizer Canonicalizer = new(new HtmlTransformer());

    [Fact]
    public async Task ExecuteAsync_Create_UploadsAttachmentsAndRewritesLocalImages()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        directory.WriteFile("arch.png", "png-bytes");
        directory.WriteFile("docs/spec.pdf", "pdf-bytes");

        ITfsClient client = Substitute.For<ITfsClient>();
        List<string> uploads = [];
        Dictionary<string, TfsAttachmentReference> references = SetupUploads(client, uploads);
        List<IReadOnlyList<WorkItemPatchOperation>> creates = [];
        SetupCreate(client, creates);

        SyncPlan plan = CreatePlan(
            directory,
            Item(
                "task",
                title: "Task",
                description: "![arch](./arch.png)",
                attachments: [new WorkItemAttachment { Path = "docs/spec.pdf", Comment = "Spec" }]));

        SyncExecutionResult result = await new SyncExecutor(client, BaseUrl)
            .ExecuteAsync(plan, TestContext.Current.CancellationToken);

        result.Items.ShouldHaveSingleItem().Outcome.ShouldBe(SyncItemOutcome.Created);
        string imageFileName = ContentAddressedName("arch.png", "png-bytes");
        uploads.ShouldBe([imageFileName, "spec.pdf"]);

        IReadOnlyList<WorkItemPatchOperation> operations = creates.ShouldHaveSingleItem();
        string description = DescriptionHtml(operations);
        description.ShouldContain(references[imageFileName].Url.AbsoluteUri);
        description.ShouldNotContain("./arch.png");

        List<WorkItemRelationReference> relationReferences = RelationReferences(operations);
        relationReferences.ShouldHaveSingleItem().ShouldBe(new WorkItemRelationReference
        {
            Rel = AttachmentSyncCoordinator.AttachedFileRelation,
            Url = references["spec.pdf"].Url,
            Comment = "Spec",
        });

        result.Items[0].Message.ShouldEndWith("1 attachment added");
    }

    [Fact]
    public async Task ExecuteAsync_Create_DeduplicatesIdenticalContentBySha256()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        directory.WriteFile("a/logo.png", "identical-bytes");
        directory.WriteFile("b/logo.png", "identical-bytes");

        ITfsClient client = Substitute.For<ITfsClient>();
        List<string> uploads = [];
        SetupUploads(client, uploads);
        List<IReadOnlyList<WorkItemPatchOperation>> creates = [];
        SetupCreate(client, creates);

        SyncPlan plan = CreatePlan(
            directory,
            Item("first", title: "First", attachments: [new WorkItemAttachment { Path = "a/logo.png" }]),
            Item("second", title: "Second", attachments: [new WorkItemAttachment { Path = "b/logo.png" }]));

        SyncExecutionResult result = await new SyncExecutor(client, BaseUrl)
            .ExecuteAsync(plan, TestContext.Current.CancellationToken);

        result.Items.Select(static item => item.Outcome).ShouldBe(
        [
            SyncItemOutcome.Created,
            SyncItemOutcome.Created,
        ]);
        uploads.ShouldBe(["logo.png"]);
        creates.Count.ShouldBe(2);
        creates.ShouldAllBe(static operations => RelationReferences(operations).Count == 1);
    }

    [Fact]
    public async Task ExecuteAsync_Update_WhenAttachmentAlreadyExists_IsUnchangedWithoutUpload()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        directory.WriteFile("docs/spec.pdf", "pdf-bytes");

        ITfsClient client = Substitute.For<ITfsClient>();
        List<string> uploads = [];
        SetupUploads(client, uploads);
        SetupGet(
            client,
            Existing(
                10,
                rev: 4,
                relations:
                [
                    AttachmentRelation("spec.pdf", "Spec"),
                ]));

        SyncPlan plan = CreatePlan(
            directory,
            Item(
                id: 10,
                attachments: [new WorkItemAttachment { Path = "docs/spec.pdf", Comment = "Spec" }]));

        SyncExecutionResult result = await new SyncExecutor(client, BaseUrl)
            .ExecuteAsync(plan, TestContext.Current.CancellationToken);

        result.Items.ShouldHaveSingleItem().Outcome.ShouldBe(SyncItemOutcome.Unchanged);
        uploads.ShouldBeEmpty();
        await client.DidNotReceive().UploadAttachmentAsync(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<Stream>(),
            Arg.Any<CancellationToken>());
        await client.DidNotReceive().UpdateWorkItemAsync(
            Arg.Any<int>(),
            Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_Update_WhenOnlyCommentDiffers_UploadsOnlyMissingAttachment()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        directory.WriteFile("docs/spec.pdf", "pdf-bytes");

        ITfsClient client = Substitute.For<ITfsClient>();
        List<string> uploads = [];
        Dictionary<string, TfsAttachmentReference> references = SetupUploads(client, uploads);
        SetupGet(
            client,
            Existing(10, rev: 1, relations: [AttachmentRelation("spec.pdf", "Old comment")]));
        List<IReadOnlyList<WorkItemPatchOperation>> updates = [];
        SetupUpdate(client, updates);

        SyncPlan plan = CreatePlan(
            directory,
            Item(
                id: 10,
                attachments: [new WorkItemAttachment { Path = "docs/spec.pdf", Comment = "New comment" }]));

        SyncExecutionResult result = await new SyncExecutor(client, BaseUrl)
            .ExecuteAsync(plan, TestContext.Current.CancellationToken);

        result.Items.ShouldHaveSingleItem().Outcome.ShouldBe(SyncItemOutcome.Updated);
        uploads.ShouldBe(["spec.pdf"]);

        List<WorkItemRelationReference> relations = RelationReferences(updates.ShouldHaveSingleItem());
        relations.ShouldHaveSingleItem().ShouldBe(new WorkItemRelationReference
        {
            Rel = AttachmentSyncCoordinator.AttachedFileRelation,
            Url = references["spec.pdf"].Url,
            Comment = "New comment",
        });
    }

    [Fact]
    public async Task ExecuteAsync_Update_WithoutProject_UsesExistingTeamProjectForUpload()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        directory.WriteFile("docs/spec.pdf", "pdf-bytes");

        ITfsClient client = Substitute.For<ITfsClient>();
        List<string> uploads = [];
        SetupUploads(client, uploads);
        SetupGet(
            client,
            Existing(
                10,
                rev: 1,
                fields: Fields(("System.TeamProject", "FallbackProject"))));
        SetupUpdate(client, []);

        SyncPlan plan = CreatePlanWithoutProject(
            directory,
            Item(
                id: 10,
                project: null,
                attachments: [new WorkItemAttachment { Path = "docs/spec.pdf" }]));

        await new SyncExecutor(client, BaseUrl)
            .ExecuteAsync(plan, TestContext.Current.CancellationToken);

        await client.Received(1).UploadAttachmentAsync(
            "FallbackProject",
            "spec.pdf",
            Arg.Any<Stream>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_MissingAttachmentFile_FailsOnlyThatBranch()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();

        ITfsClient client = Substitute.For<ITfsClient>();
        List<string> uploads = [];
        SetupUploads(client, uploads);
        SetupUpdate(client, []);
        SetupCreate(client, []);

        SyncPlan plan = CreatePlan(
            directory,
            Item("a", title: "A", attachments: [new WorkItemAttachment { Path = "missing.pdf" }]),
            Item("b", title: "B"));

        SyncExecutionResult result = await new SyncExecutor(client, BaseUrl)
            .ExecuteAsync(plan, TestContext.Current.CancellationToken);

        result.Items.Select(static item => item.Outcome).ShouldBe(
        [
            SyncItemOutcome.Failed,
            SyncItemOutcome.Created,
        ]);
        string message = result.Items[0].Message ?? string.Empty;
        message.ShouldContain("missing.pdf");
        uploads.ShouldBeEmpty();
    }

    [Fact]
    public async Task Update_UnchangedLocalMarkdownImage_ReusesExistingAttachmentUrlAndReturnsUnchanged()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        directory.WriteFile("arch.png", "png-bytes");

        SyncPlan plan = CreatePlan(directory, Item(id: 10, description: "![arch](./arch.png)"));
        string existingUrl = ExistingImageUrl(ContentAddressedName("arch.png", "png-bytes"));
        string existingDescription = WithImageUrl(plan.Items[0].DescriptionHtml!, existingUrl)
            .Replace(" />", "> ", StringComparison.Ordinal);
        existingDescription.ShouldNotContain("/>");

        ITfsClient client = Substitute.For<ITfsClient>();
        List<string> uploads = [];
        SetupUploads(client, uploads);
        SetupGet(
            client,
            Existing(10, rev: 4, fields: Fields((WorkItemFields.Description, existingDescription))));

        SyncExecutionResult result = await new SyncExecutor(client, BaseUrl)
            .ExecuteAsync(plan, TestContext.Current.CancellationToken);

        result.Items.ShouldHaveSingleItem().Outcome.ShouldBe(SyncItemOutcome.Unchanged);
        uploads.ShouldBeEmpty();
        await client.DidNotReceive().UploadAttachmentAsync(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<Stream>(),
            Arg.Any<CancellationToken>());
        await client.DidNotReceive().UpdateWorkItemAsync(
            Arg.Any<int>(),
            Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Update_ModifiedLocalMarkdownImage_UploadsNewVersionAndUpdatesDescription()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        directory.WriteFile("arch.png", "old-bytes");

        SyncPlan plan = CreatePlan(directory, Item(id: 10, description: "![arch](./arch.png)"));
        string oldUrl = ExistingImageUrl(ContentAddressedName("arch.png", "old-bytes"));
        string existingDescription = WithImageUrl(plan.Items[0].DescriptionHtml!, oldUrl);

        directory.WriteFile("arch.png", "new-bytes");

        ITfsClient client = Substitute.For<ITfsClient>();
        List<string> uploads = [];
        Dictionary<string, TfsAttachmentReference> references = SetupUploads(client, uploads);
        SetupGet(
            client,
            Existing(10, rev: 4, fields: Fields((WorkItemFields.Description, existingDescription))));
        List<IReadOnlyList<WorkItemPatchOperation>> updates = [];
        SetupUpdate(client, updates);

        SyncExecutionResult result = await new SyncExecutor(client, BaseUrl)
            .ExecuteAsync(plan, TestContext.Current.CancellationToken);

        string newFileName = ContentAddressedName("arch.png", "new-bytes");
        result.Items.ShouldHaveSingleItem().Outcome.ShouldBe(SyncItemOutcome.Updated);
        uploads.ShouldBe([newFileName]);

        string description = DescriptionHtml(updates.ShouldHaveSingleItem());
        description.ShouldContain(references[newFileName].Url.AbsoluteUri);
        description.ShouldNotContain("./arch.png");
    }

    [Fact]
    public async Task ExecuteAsync_Create_HtmlEncodedAmpersandImage_UploadsAndRewrites()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        directory.WriteFile("r&d.png", "rd-bytes");

        ITfsClient client = Substitute.For<ITfsClient>();
        List<string> uploads = [];
        Dictionary<string, TfsAttachmentReference> references = SetupUploads(client, uploads);
        List<IReadOnlyList<WorkItemPatchOperation>> creates = [];
        SetupCreate(client, creates);

        SyncPlan plan = CreatePlan(
            directory,
            Item("task", title: "Task", description: "![r](./r&d.png)"));
        plan.Items[0].DescriptionHtml!.ShouldContain("r&amp;d.png");

        SyncExecutionResult result = await new SyncExecutor(client, BaseUrl)
            .ExecuteAsync(plan, TestContext.Current.CancellationToken);

        string fileName = ContentAddressedName("r&d.png", "rd-bytes");
        result.Items.ShouldHaveSingleItem().Outcome.ShouldBe(SyncItemOutcome.Created);
        uploads.ShouldBe([fileName]);

        string description = DescriptionHtml(creates.ShouldHaveSingleItem());
        description.ShouldContain("/_apis/wit/attachments/");
        description.ShouldNotContain("r&amp;d.png");
        description.ShouldNotContain("./r&d.png");
        references.ContainsKey(fileName).ShouldBeTrue();
    }

    [Fact]
    public async Task ExecuteAsync_Create_ImageFileNameWithPercent_UploadsWithoutFormatException()
    {
        using TemporaryDirectory directory = new TemporaryDirectory();
        directory.WriteFile("100%_chart.png", "chart-bytes");

        ITfsClient client = Substitute.For<ITfsClient>();
        List<string> uploads = [];
        SetupUploads(client, uploads);
        List<IReadOnlyList<WorkItemPatchOperation>> creates = [];
        SetupCreate(client, creates);

        SyncPlan plan = CreatePlan(
            directory,
            Item("task", title: "Task", description: "![chart](./100%_chart.png)"));

        SyncExecutionResult result = await new SyncExecutor(client, BaseUrl)
            .ExecuteAsync(plan, TestContext.Current.CancellationToken);

        result.Items.ShouldHaveSingleItem().Outcome.ShouldBe(SyncItemOutcome.Created);
        uploads.ShouldBe([ContentAddressedName("100%_chart.png", "chart-bytes")]);
    }

    private static string ContentAddressedName(string fileName, string content)
    {
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(content)))[..8].ToLowerInvariant();
        string extension = Path.GetExtension(fileName);
        return extension.Length == 0
            ? $"{fileName}.{hash}"
            : $"{fileName[..^extension.Length]}.{hash}{extension}";
    }

    private static string ExistingImageUrl(string fileName) =>
        $"https://dev.azure.com/org/_apis/wit/attachments/{Guid.NewGuid():N}?fileName={Uri.EscapeDataString(fileName)}";

    private static string WithImageUrl(string html, string url) =>
        html.Replace("./arch.png", url, StringComparison.Ordinal);

    private static SyncPlan CreatePlan(TemporaryDirectory directory, params ResolvedWorkItem[] items) =>
        CreatePlan("P", directory, items);

    private static SyncPlan CreatePlanWithoutProject(TemporaryDirectory directory, params ResolvedWorkItem[] items) =>
        CreatePlan(null, directory, items);

    private static SyncPlan CreatePlan(
        string? project,
        TemporaryDirectory directory,
        params ResolvedWorkItem[] items)
    {
        Result<SyncPlan> result = SyncPlanner.Create(
            items,
            project,
            Canonicalizer,
            manifestDirectory: directory.Path);
        result.IsSuccess.ShouldBeTrue();
        return result.Value;
    }

    private static Dictionary<string, TfsAttachmentReference> SetupUploads(ITfsClient client, List<string> uploads)
    {
        Dictionary<string, TfsAttachmentReference> references = new(StringComparer.OrdinalIgnoreCase);
        client.UploadAttachmentAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<Stream>(),
                Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                string fileName = call.ArgAt<string>(1);
                uploads.Add(fileName);
                TfsAttachmentReference reference = new(
                    Guid.NewGuid(),
                    new Uri($"https://dev.azure.com/org/_apis/wit/attachments/{Guid.NewGuid():N}?fileName={fileName}"));
                references[fileName] = reference;
                return Task.FromResult(reference);
            });
        return references;
    }

    private static void SetupCreate(ITfsClient client, List<IReadOnlyList<WorkItemPatchOperation>> creates)
    {
        int nextId = 100;
        client.CreateWorkItemAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
                Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                creates.Add(call.ArgAt<IReadOnlyList<WorkItemPatchOperation>>(2));
                return Task.FromResult(new TfsWorkItem { Id = nextId++, Rev = 1 });
            });
    }

    private static void SetupUpdate(ITfsClient client, List<IReadOnlyList<WorkItemPatchOperation>> updates)
    {
        client.UpdateWorkItemAsync(
                Arg.Any<int>(),
                Arg.Any<IReadOnlyList<WorkItemPatchOperation>>(),
                Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                updates.Add(call.ArgAt<IReadOnlyList<WorkItemPatchOperation>>(1));
                return Task.FromResult(new TfsWorkItem { Id = call.ArgAt<int>(0), Rev = 2 });
            });
    }

    private static void SetupGet(ITfsClient client, TfsWorkItem existing)
    {
        client.GetWorkItemAsync(existing.Id, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(existing));
    }

    private static string DescriptionHtml(IReadOnlyList<WorkItemPatchOperation> operations) =>
        operations
            .Single(static operation => operation.Path == WorkItemPatchOperation.FieldPath(WorkItemFields.Description))
            .Value as string
        ?? throw new InvalidOperationException("The planned description operation has no HTML value.");

    private static List<WorkItemRelationReference> RelationReferences(
        IReadOnlyList<WorkItemPatchOperation> operations) =>
        [.. operations
            .Where(static operation => operation.Path == "/relations/-")
            .Select(static operation => operation.Value.ShouldBeOfType<WorkItemRelationReference>())];

    private static ResolvedWorkItem Item(
        string? localId = null,
        int? id = null,
        string? type = "Task",
        string? title = null,
        string? project = "P",
        string? description = null,
        IReadOnlyList<WorkItemAttachment>? attachments = null)
    {
        WorkItemId itemId = WorkItemId.None;
        if (id is { } tfsId)
        {
            itemId = WorkItemId.FromTfsId(tfsId);
        }
        else if (localId is { } local)
        {
            itemId = WorkItemId.FromLocalId(local);
        }

        return new ResolvedWorkItem
        {
            Id = itemId,
            Project = project,
            Spec = new WorkItemSpec
            {
                WorkItemType = type,
                Title = title,
                Description = description,
                Attachments = attachments ?? [],
            },
        };
    }

    private static TfsWorkItem Existing(
        int id,
        int rev = 1,
        IReadOnlyDictionary<string, string>? fields = null,
        IReadOnlyList<TfsWorkItemRelation>? relations = null) => new()
        {
            Id = id,
            Rev = rev,
            Fields = fields ?? FrozenDictionary<string, string>.Empty,
            Relations = relations ?? [],
        };

    private static Dictionary<string, string> Fields(params (string Key, string Value)[] fields) =>
        fields.ToDictionary(
            static field => field.Key,
            static field => field.Value,
            StringComparer.OrdinalIgnoreCase);

    private static TfsWorkItemRelation AttachmentRelation(string name, string? comment)
    {
        Dictionary<string, string> attributes = new(StringComparer.OrdinalIgnoreCase)
        {
            ["name"] = name,
        };
        if (comment is not null)
        {
            attributes["comment"] = comment;
        }

        return new TfsWorkItemRelation
        {
            Rel = AttachmentSyncCoordinator.AttachedFileRelation,
            Url = new Uri($"https://dev.azure.com/org/_apis/wit/attachments/{Guid.NewGuid():N}?fileName={name}"),
            Attributes = attributes,
        };
    }
}
