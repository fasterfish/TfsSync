using System.Net;
using System.Net.Http.Headers;
using System.Text;
using TfsSync.Core.Application.Api;
using TfsSync.Core.Domain;
using TfsSync.Core.Infrastructure.Http;
using TfsSync.Core.Tests.TestSupport;

namespace TfsSync.Core.Tests.Infrastructure.Http;

public sealed class TfsHttpClientTests
{
    private const string WorkItemJson = """
        {
          "id": 42,
          "rev": 3,
          "url": "https://dev.azure.com/org/_apis/wit/workItems/42",
          "fields": {
            "System.Title": "Hello",
            "System.Tags": "alpha; beta",
            "Microsoft.VSTS.Common.Priority": 2
          },
          "relations": [
            {
              "rel": "System.LinkTypes.Hierarchy-Reverse",
              "url": "https://dev.azure.com/org/_apis/wit/workItems/7",
              "attributes": { "isLocked": false }
            }
          ]
        }
        """;

    [Fact]
    public async Task GetWorkItemAsync_WithServerUrl_BuildsExpectedUriAndMapsResponse()
    {
        using var handler = new MockHttpMessageHandler().EnqueueJson(HttpStatusCode.OK, WorkItemJson);
        using var client = new TfsHttpClient(CreateOptions("https://tfs.local/tfs/DefaultCollection"), handler);

        TfsWorkItem item = await client.GetWorkItemAsync(42, TestContext.Current.CancellationToken);

        item.Id.ShouldBe(42);
        item.Rev.ShouldBe(3);
        item.Url!.AbsoluteUri.ShouldBe("https://dev.azure.com/org/_apis/wit/workItems/42");
        item.Fields["System.Title"].ShouldBe("Hello");
        item.Fields["Microsoft.VSTS.Common.Priority"].ShouldBe("2");
        item.Relations.ShouldHaveSingleItem().Rel.ShouldBe(WorkItemFields.ParentRelation);
        item.Relations[0].Url!.AbsoluteUri.ShouldBe("https://dev.azure.com/org/_apis/wit/workItems/7");
        item.Relations[0].Attributes["isLocked"].ShouldBe("false");

        RecordedRequest request = handler.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Get);
        request.RequestUri!.AbsoluteUri.ShouldBe(
            "https://tfs.local/tfs/DefaultCollection/_apis/wit/workitems/42?$expand=relations&api-version=6.0");
    }

    [Fact]
    public async Task GetWorkItemAsync_WithCloudUrlNormalizesBaseUrl()
    {
        using var handler = new MockHttpMessageHandler().EnqueueJson(HttpStatusCode.OK, WorkItemJson);
        using var client = new TfsHttpClient(CreateOptions("https://dev.azure.com/org"), handler);

        await client.GetWorkItemAsync(42, TestContext.Current.CancellationToken);

        handler.Requests.ShouldHaveSingleItem().RequestUri!.AbsoluteUri.ShouldBe(
            "https://dev.azure.com/org/_apis/wit/workitems/42?$expand=relations&api-version=6.0");
    }

    [Fact]
    public async Task GetWorkItemAsync_WithPat_SendsBasicAuthorizationHeader()
    {
        using var handler = new MockHttpMessageHandler().EnqueueJson(HttpStatusCode.OK, WorkItemJson);
        using var client = new TfsHttpClient(CreateOptions(), handler);

        await client.GetWorkItemAsync(42, TestContext.Current.CancellationToken);

        AuthenticationHeaderValue authorization = handler.Requests.ShouldHaveSingleItem().Authorization.ShouldNotBeNull();
        authorization.Scheme.ShouldBe("Basic");
        authorization.Parameter.ShouldBe(Convert.ToBase64String(Encoding.UTF8.GetBytes(":test-pat")));
    }

    [Fact]
    public async Task GetWorkItemAsync_WithNtlm_DoesNotSendAuthorizationHeader()
    {
        using var handler = new MockHttpMessageHandler().EnqueueJson(HttpStatusCode.OK, WorkItemJson);
        using var client = new TfsHttpClient(CreateOptions(authMode: TfsAuthMode.Ntlm, pat: null), handler);

        await client.GetWorkItemAsync(42, TestContext.Current.CancellationToken);

        handler.Requests.ShouldHaveSingleItem().Authorization.ShouldBeNull();
    }

    [Fact]
    public async Task CreateWorkItemAsync_EscapesProjectAndTypeAndSendsJsonPatch()
    {
        using var handler = new MockHttpMessageHandler().EnqueueJson(HttpStatusCode.OK, WorkItemJson);
        using var client = new TfsHttpClient(CreateOptions(), handler);
        WorkItemPatchOperation[] operations =
        [
            WorkItemPatchOperation.AddField(WorkItemFields.Title, "Hello"),
        ];

        TfsWorkItem created = await client.CreateWorkItemAsync(
            "My Project",
            "User Story",
            operations,
            TestContext.Current.CancellationToken);

        created.Id.ShouldBe(42);

        RecordedRequest request = handler.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Post);
        request.ContentType.ShouldBe("application/json-patch+json");
        request.RequestUri!.AbsoluteUri.ShouldBe(
            "https://dev.azure.com/org/My%20Project/_apis/wit/workitems/$User%20Story?api-version=6.0");
        request.Body.ShouldBe("""[{"op":"add","path":"/fields/System.Title","value":"Hello"}]""");
    }

    [Fact]
    public async Task UpdateWorkItemAsync_SendsPatchWithoutExpand()
    {
        using var handler = new MockHttpMessageHandler().EnqueueJson(HttpStatusCode.OK, WorkItemJson);
        using var client = new TfsHttpClient(CreateOptions(), handler);
        WorkItemPatchOperation[] operations =
        [
            WorkItemPatchOperation.ReplaceField(WorkItemFields.Title, "Updated"),
        ];

        await client.UpdateWorkItemAsync(42, operations, TestContext.Current.CancellationToken);

        RecordedRequest request = handler.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Patch);
        request.ContentType.ShouldBe("application/json-patch+json");
        request.RequestUri!.AbsoluteUri.ShouldBe(
            "https://dev.azure.com/org/_apis/wit/workitems/42?api-version=6.0");
        request.Body.ShouldBe("""[{"op":"replace","path":"/fields/System.Title","value":"Updated"}]""");
    }

    [Fact]
    public async Task UpdateWorkItemAsync_WithRelation_SerializesRelationValue()
    {
        using var handler = new MockHttpMessageHandler().EnqueueJson(HttpStatusCode.OK, WorkItemJson);
        using var client = new TfsHttpClient(CreateOptions(), handler);
        WorkItemPatchOperation[] operations =
        [
            WorkItemPatchBuilder.BuildParentLink(7, new Uri("https://dev.azure.com/org/")),
        ];

        await client.UpdateWorkItemAsync(42, operations, TestContext.Current.CancellationToken);

        handler.Requests.ShouldHaveSingleItem().Body.ShouldBe(
            """[{"op":"add","path":"/relations/-","value":{"rel":"System.LinkTypes.Hierarchy-Reverse","url":"https://dev.azure.com/org/_apis/wit/workItems/7"}}]""");
    }

    [Fact]
    public async Task DeleteWorkItemAsync_SendsDeleteRequest()
    {
        using var handler = new MockHttpMessageHandler().EnqueueStatus(HttpStatusCode.NoContent);
        using var client = new TfsHttpClient(CreateOptions(), handler);

        await client.DeleteWorkItemAsync(42, TestContext.Current.CancellationToken);

        RecordedRequest request = handler.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Delete);
        request.RequestUri!.AbsoluteUri.ShouldBe(
            "https://dev.azure.com/org/_apis/wit/workitems/42?api-version=6.0");
        request.Body.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task GetWorkItemAsync_WithErrorStatus_ThrowsTfsApiException(HttpStatusCode statusCode)
    {
        using var handler = new MockHttpMessageHandler().EnqueueJson(
            statusCode,
            """{"message":"TF400813: Access denied","errorCode":401}""");
        using var client = new TfsHttpClient(CreateOptions(), handler);

        TfsApiException exception = await Should.ThrowAsync<TfsApiException>(
            () => client.GetWorkItemAsync(1, TestContext.Current.CancellationToken));

        exception.StatusCode.ShouldBe(statusCode);
        exception.Message.ShouldContain("TF400813: Access denied");
        exception.ResponseBody.ShouldNotBeNull();
        handler.Requests.Count.ShouldBe(1);
    }

    [Fact]
    public async Task GetWorkItemAsync_WithNotFound_ExplainsCollectionRootExpectation()
    {
        using var handler = new MockHttpMessageHandler().EnqueueStatus(HttpStatusCode.NotFound);
        using var client = new TfsHttpClient(CreateOptions(), handler);

        TfsApiException exception = await Should.ThrowAsync<TfsApiException>(
            () => client.GetWorkItemAsync(1, TestContext.Current.CancellationToken));

        exception.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        exception.Message.ShouldContain("points to the collection root");
        exception.Message.ShouldContain("does not include the project name");
    }

    [Fact]
    public async Task GetWorkItemAsync_WithOtherErrorStatus_DoesNotMentionCollectionRoot()
    {
        using var handler = new MockHttpMessageHandler().EnqueueStatus(HttpStatusCode.BadRequest);
        using var client = new TfsHttpClient(CreateOptions(), handler);

        TfsApiException exception = await Should.ThrowAsync<TfsApiException>(
            () => client.GetWorkItemAsync(1, TestContext.Current.CancellationToken));

        exception.Message.ShouldNotContain("collection root");
    }

    [Fact]
    public async Task GetWorkItemAsync_WithTooManyRequests_HonorsRetryAfterAndSucceeds()
    {
        using var handler = new MockHttpMessageHandler()
            .Enqueue(_ =>
            {
                var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
                response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.Zero);
                return response;
            })
            .EnqueueJson(HttpStatusCode.OK, WorkItemJson);
        using var client = new TfsHttpClient(CreateOptions(maxRetries: 2), handler);

        TfsWorkItem item = await client.GetWorkItemAsync(42, TestContext.Current.CancellationToken);

        item.Id.ShouldBe(42);
        handler.Requests.Count.ShouldBe(2);
    }

    [Fact]
    public async Task GetWorkItemAsync_WithTransientServerErrors_RetriesThenThrows()
    {
        using var handler = new MockHttpMessageHandler()
            .EnqueueStatus(HttpStatusCode.InternalServerError)
            .EnqueueStatus(HttpStatusCode.BadGateway)
            .EnqueueStatus(HttpStatusCode.ServiceUnavailable);
        using var client = new TfsHttpClient(CreateOptions(maxRetries: 2), handler);

        await Should.ThrowAsync<TfsApiException>(
            () => client.GetWorkItemAsync(42, TestContext.Current.CancellationToken));

        handler.Requests.Count.ShouldBe(3);
    }

    [Fact]
    public async Task GetWorkItemAsync_WithCancelledToken_ThrowsOperationCanceledException()
    {
        using var handler = new MockHttpMessageHandler();
        using var client = new TfsHttpClient(CreateOptions(), handler);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(
            () => client.GetWorkItemAsync(42, cancellation.Token));

        handler.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(TfsAuthMode.Ntlm, true)]
    [InlineData(TfsAuthMode.Pat, false)]
    [InlineData(TfsAuthMode.None, false)]
    public void CreateDefaultHandler_MapsAuthModeToDefaultCredentials(TfsAuthMode authMode, bool expected)
    {
        using HttpClientHandler handler = TfsHttpClient.CreateDefaultHandler(
            CreateOptions(authMode: authMode, pat: authMode == TfsAuthMode.Pat ? "pat" : null));

        handler.UseDefaultCredentials.ShouldBe(expected);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CreateDefaultHandler_MapsCertificateRevocationListOption(bool checkRevocation)
    {
        TfsClientOptions options = CreateOptions() with { CheckCertificateRevocationList = checkRevocation };

        using HttpClientHandler handler = TfsHttpClient.CreateDefaultHandler(options);

        handler.CheckCertificateRevocationList.ShouldBe(checkRevocation);
    }

    [Theory]
    [InlineData(HttpStatusCode.RequestTimeout)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.GatewayTimeout)]
    public async Task CreateWorkItemAsync_WithAmbiguousTransientStatus_DoesNotRetryPost(HttpStatusCode statusCode)
    {
        using var handler = new MockHttpMessageHandler()
            .EnqueueStatus(statusCode)
            .EnqueueJson(HttpStatusCode.OK, WorkItemJson);
        using var client = new TfsHttpClient(CreateOptions(maxRetries: 2), handler);
        WorkItemPatchOperation[] operations = [WorkItemPatchOperation.AddField(WorkItemFields.Title, "Hello")];

        TfsApiException exception = await Should.ThrowAsync<TfsApiException>(
            () => client.CreateWorkItemAsync("My Project", "Task", operations, TestContext.Current.CancellationToken));

        exception.StatusCode.ShouldBe(statusCode);
        handler.Requests.ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task CreateWorkItemAsync_WithExplicitRetrySignal_RetriesPost(HttpStatusCode statusCode)
    {
        using var handler = new MockHttpMessageHandler()
            .EnqueueStatus(statusCode)
            .EnqueueJson(HttpStatusCode.OK, WorkItemJson);
        using var client = new TfsHttpClient(CreateOptions(maxRetries: 2), handler);
        WorkItemPatchOperation[] operations = [WorkItemPatchOperation.AddField(WorkItemFields.Title, "Hello")];

        TfsWorkItem created = await client.CreateWorkItemAsync(
            "My Project",
            "Task",
            operations,
            TestContext.Current.CancellationToken);

        created.Id.ShouldBe(42);
        handler.Requests.Count.ShouldBe(2);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task GetWorkItemAsync_WithNonPositiveId_ThrowsArgumentOutOfRangeException(int id)
    {
        using var handler = new MockHttpMessageHandler();
        using var client = new TfsHttpClient(CreateOptions(), handler);

        await Should.ThrowAsync<ArgumentOutOfRangeException>(
            () => client.GetWorkItemAsync(id, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task CreateWorkItemAsync_WithBlankProject_ThrowsArgumentException()
    {
        using var handler = new MockHttpMessageHandler();
        using var client = new TfsHttpClient(CreateOptions(), handler);
        WorkItemPatchOperation[] operations = [WorkItemPatchOperation.AddField("System.Title", "x")];

        await Should.ThrowAsync<ArgumentException>(
            () => client.CreateWorkItemAsync(" ", "Task", operations, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Constructor_WithRelativeBaseUrl_ThrowsArgumentException()
    {
        var options = new TfsClientOptions { BaseUrl = new Uri("/relative", UriKind.Relative) };
        using var handler = new MockHttpMessageHandler();

        Should.Throw<ArgumentException>(() => new TfsHttpClient(options, handler));
    }

    [Fact]
    public void Constructor_WithPatModeButNoToken_ThrowsArgumentException()
    {
        TfsClientOptions options = CreateOptions(pat: null);
        using var handler = new MockHttpMessageHandler();

        Should.Throw<ArgumentException>(() => new TfsHttpClient(options, handler));
    }

    [Fact]
    public void Constructor_WithBlankApiVersion_ThrowsArgumentException()
    {
        TfsClientOptions options = CreateOptions() with { ApiVersion = " " };
        using var handler = new MockHttpMessageHandler();

        Should.Throw<ArgumentException>(() => new TfsHttpClient(options, handler));
    }

    [Fact]
    public void Constructor_WithNegativeRetries_ThrowsArgumentException()
    {
        TfsClientOptions options = CreateOptions() with { MaxRetries = -1 };
        using var handler = new MockHttpMessageHandler();

        Should.Throw<ArgumentException>(() => new TfsHttpClient(options, handler));
    }

    [Fact]
    public void Constructor_WithNonPositiveTimeout_ThrowsArgumentException()
    {
        TfsClientOptions options = CreateOptions() with { Timeout = TimeSpan.Zero };
        using var handler = new MockHttpMessageHandler();

        Should.Throw<ArgumentException>(() => new TfsHttpClient(options, handler));
    }

    private static TfsClientOptions CreateOptions(
        string baseUrl = "https://dev.azure.com/org/",
        TfsAuthMode authMode = TfsAuthMode.Pat,
        string? pat = "test-pat",
        int maxRetries = 0) =>
        new()
        {
            BaseUrl = new Uri(baseUrl),
            AuthMode = authMode,
            PersonalAccessToken = pat,
            MaxRetries = maxRetries,
            RetryBaseDelay = TimeSpan.Zero,
        };
}
