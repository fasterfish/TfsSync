using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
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

    private const string IdentityWorkItemJson = """
        {
          "id": 7,
          "rev": 1,
          "fields": {
            "System.AssignedTo": {
              "displayName": "Ivanov Ivan",
              "uniqueName": "DOMAIN\\i.ivanov",
              "id": "8f3c"
            },
            "Microsoft.VSTS.Common.ResolvedBy": {
              "displayName": "Petrov Petr",
              "uniqueName": "p.petrov@corp.local"
            },
            "Custom.Reviewer": {
              "displayName": "Sidorov Sid"
            }
          }
        }
        """;

    [Fact]
    public async Task GetWorkItemAsync_WithServerUrl_BuildsExpectedUriAndMapsResponse()
    {
        using MockHttpMessageHandler handler = new MockHttpMessageHandler().EnqueueJson(HttpStatusCode.OK, WorkItemJson);
        using TfsHttpClient client = new TfsHttpClient(CreateOptions("https://tfs.local/tfs/DefaultCollection"), handler);

        TfsWorkItem item = await client.GetWorkItemAsync(42, TestContext.Current.CancellationToken);

        item.Id.ShouldBe(42);
        item.Rev.ShouldBe(3);
        item.Url!.AbsoluteUri.ShouldBe("https://dev.azure.com/org/_apis/wit/workItems/42");
        item.Fields["System.Title"].ShouldBe("Hello");
        item.Fields["Microsoft.VSTS.Common.Priority"].ShouldBe("2");
        item.Relations.ShouldHaveSingleItem().Rel.ShouldBe(WorkItemFields.ParentRelation);
        item.Relations[0].Index.ShouldBe(0);
        item.Relations[0].TargetId.ShouldBe(7);
        item.Relations[0].Url!.AbsoluteUri.ShouldBe("https://dev.azure.com/org/_apis/wit/workItems/7");
        item.Relations[0].Attributes["isLocked"].ShouldBe("false");

        RecordedRequest request = handler.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Get);
        request.RequestUri!.AbsoluteUri.ShouldBe(
            "https://tfs.local/tfs/DefaultCollection/_apis/wit/workitems/42?$expand=relations&api-version=6.0");
    }

    [Fact]
    public async Task GetWorkItemAsync_WithMultipleRelations_PreservesIndexTypeAndTargetId()
    {
        const string json = """
        {
          "id": 42,
          "rev": 1,
          "fields": {},
          "relations": [
            { "rel": "System.LinkTypes.Related", "url": "https://dev.azure.com/org/_apis/wit/workItems/7" },
            { "rel": "System.LinkTypes.Dependency-Reverse", "url": "https://dev.azure.com/org/_apis/wit/workItems/9" }
          ]
        }
        """;
        using MockHttpMessageHandler handler = new MockHttpMessageHandler().EnqueueJson(HttpStatusCode.OK, json);
        using TfsHttpClient client = new TfsHttpClient(CreateOptions(), handler);

        TfsWorkItem item = await client.GetWorkItemAsync(42, TestContext.Current.CancellationToken);

        item.Relations.Count.ShouldBe(2);
        item.Relations[0].Index.ShouldBe(0);
        item.Relations[0].Rel.ShouldBe("System.LinkTypes.Related");
        item.Relations[0].TargetId.ShouldBe(7);
        item.Relations[1].Index.ShouldBe(1);
        item.Relations[1].Rel.ShouldBe("System.LinkTypes.Dependency-Reverse");
        item.Relations[1].TargetId.ShouldBe(9);
    }

    [Fact]
    public async Task GetWorkItemAsync_WithIdentityFields_MapsDisplayNameAndUniqueName()
    {
        using MockHttpMessageHandler handler = new MockHttpMessageHandler()
            .EnqueueJson(HttpStatusCode.OK, IdentityWorkItemJson);
        using TfsHttpClient client = new TfsHttpClient(CreateOptions(), handler);

        TfsWorkItem item = await client.GetWorkItemAsync(7, TestContext.Current.CancellationToken);

        item.Fields["System.AssignedTo"].ShouldBe(@"Ivanov Ivan <DOMAIN\i.ivanov>");
        item.Fields["Microsoft.VSTS.Common.ResolvedBy"].ShouldBe("Petrov Petr <p.petrov@corp.local>");
        item.Fields["Custom.Reviewer"].ShouldBe("Sidorov Sid");
    }

    [Fact]
    public async Task GetWorkItemAsync_WithCloudUrlNormalizesBaseUrl()
    {
        using MockHttpMessageHandler handler = new MockHttpMessageHandler().EnqueueJson(HttpStatusCode.OK, WorkItemJson);
        using TfsHttpClient client = new TfsHttpClient(CreateOptions("https://dev.azure.com/org"), handler);

        await client.GetWorkItemAsync(42, TestContext.Current.CancellationToken);

        handler.Requests.ShouldHaveSingleItem().RequestUri!.AbsoluteUri.ShouldBe(
            "https://dev.azure.com/org/_apis/wit/workitems/42?$expand=relations&api-version=6.0");
    }

    [Fact]
    public async Task GetWorkItemAsync_WithPat_SendsBasicAuthorizationHeader()
    {
        using MockHttpMessageHandler handler = new MockHttpMessageHandler().EnqueueJson(HttpStatusCode.OK, WorkItemJson);
        using TfsHttpClient client = new TfsHttpClient(CreateOptions(), handler);

        await client.GetWorkItemAsync(42, TestContext.Current.CancellationToken);

        AuthenticationHeaderValue authorization = handler.Requests.ShouldHaveSingleItem().Authorization.ShouldNotBeNull();
        authorization.Scheme.ShouldBe("Basic");
        authorization.Parameter.ShouldBe(Convert.ToBase64String(Encoding.UTF8.GetBytes(":test-pat")));
    }

    [Fact]
    public async Task GetWorkItemAsync_WithNtlm_DoesNotSendAuthorizationHeader()
    {
        using MockHttpMessageHandler handler = new MockHttpMessageHandler().EnqueueJson(HttpStatusCode.OK, WorkItemJson);
        using TfsHttpClient client = new TfsHttpClient(CreateOptions(authMode: TfsAuthMode.Ntlm, pat: null), handler);

        await client.GetWorkItemAsync(42, TestContext.Current.CancellationToken);

        handler.Requests.ShouldHaveSingleItem().Authorization.ShouldBeNull();
    }

    [Fact]
    public async Task CreateWorkItemAsync_EscapesProjectAndTypeAndSendsJsonPatch()
    {
        using MockHttpMessageHandler handler = new MockHttpMessageHandler().EnqueueJson(HttpStatusCode.OK, WorkItemJson);
        using TfsHttpClient client = new TfsHttpClient(CreateOptions(), handler);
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
        using MockHttpMessageHandler handler = new MockHttpMessageHandler().EnqueueJson(HttpStatusCode.OK, WorkItemJson);
        using TfsHttpClient client = new TfsHttpClient(CreateOptions(), handler);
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
        using MockHttpMessageHandler handler = new MockHttpMessageHandler().EnqueueJson(HttpStatusCode.OK, WorkItemJson);
        using TfsHttpClient client = new TfsHttpClient(CreateOptions(), handler);
        WorkItemPatchOperation[] operations =
        [
            WorkItemPatchBuilder.BuildParentLink(7, new Uri("https://dev.azure.com/org/")),
        ];

        await client.UpdateWorkItemAsync(42, operations, TestContext.Current.CancellationToken);

        handler.Requests.ShouldHaveSingleItem().Body.ShouldBe(
            """[{"op":"add","path":"/relations/-","value":{"rel":"System.LinkTypes.Hierarchy-Reverse","url":"https://dev.azure.com/org/_apis/wit/workItems/7"}}]""");
    }

    [Fact]
    public async Task GetReadOnlyFieldReferencesAsync_EscapesProjectAndReturnsReadOnlyNames()
    {
        const string json = """
        {
          "count": 3,
          "value": [
            { "referenceName": "System.Id", "readOnly": true },
            { "referenceName": "System.State", "readOnly": false },
            { "referenceName": "Custom.Locked", "readOnly": true }
          ]
        }
        """;
        using MockHttpMessageHandler handler = new MockHttpMessageHandler().EnqueueJson(HttpStatusCode.OK, json);
        using TfsHttpClient client = new TfsHttpClient(CreateOptions(), handler);

        IReadOnlySet<string> readOnlyFields = await client.GetReadOnlyFieldReferencesAsync(
            "My Project",
            TestContext.Current.CancellationToken);

        readOnlyFields.Count.ShouldBe(2);
        readOnlyFields.Contains("System.Id").ShouldBeTrue();
        readOnlyFields.Contains("Custom.Locked").ShouldBeTrue();
        readOnlyFields.Contains("System.State").ShouldBeFalse();
        RecordedRequest request = handler.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Get);
        request.RequestUri!.AbsoluteUri.ShouldBe(
            "https://dev.azure.com/org/My%20Project/_apis/wit/fields?api-version=6.0");
    }

    [Fact]
    public async Task GetReadOnlyFieldReferencesAsync_WithBlankProject_ThrowsArgumentException()
    {
        using MockHttpMessageHandler handler = new MockHttpMessageHandler();
        using TfsHttpClient client = new TfsHttpClient(CreateOptions(), handler);

        await Should.ThrowAsync<ArgumentException>(
            () => client.GetReadOnlyFieldReferencesAsync(" ", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task GetWorkItemsBatchAsync_PostsSingleBatchWithRelationsExpand()
    {
        const string json = """
        {
          "count": 2,
          "value": [
            { "id": 42, "rev": 1, "fields": { "System.Title": "A" } },
            { "id": 7, "rev": 2, "fields": { "System.Title": "B" } }
          ]
        }
        """;
        using MockHttpMessageHandler handler = new MockHttpMessageHandler().EnqueueJson(HttpStatusCode.OK, json);
        using TfsHttpClient client = new TfsHttpClient(CreateOptions(), handler);

        IReadOnlyList<TfsWorkItem> items = await client.GetWorkItemsBatchAsync(
            [42, 7],
            TestContext.Current.CancellationToken);

        items.Count.ShouldBe(2);
        items[0].Id.ShouldBe(42);
        items[0].Fields["System.Title"].ShouldBe("A");
        items[1].Id.ShouldBe(7);
        items[1].Rev.ShouldBe(2);

        RecordedRequest request = handler.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Post);
        request.ContentType.ShouldBe("application/json");
        request.RequestUri!.AbsoluteUri.ShouldBe(
            "https://dev.azure.com/org/_apis/wit/workitemsbatch?api-version=6.0");
        request.Body.ShouldBe("""{"ids":[42,7],"$expand":"relations"}""");
    }

    [Fact]
    public async Task GetWorkItemsBatchAsync_WithMoreThan200Ids_SendsChunkedRequests()
    {
        int[] ids = Enumerable.Range(1, 205).ToArray();
        using MockHttpMessageHandler handler = new MockHttpMessageHandler()
            .EnqueueJson(HttpStatusCode.OK, """{"count":0,"value":[]}""")
            .EnqueueJson(HttpStatusCode.OK, """{"count":0,"value":[]}""");
        using TfsHttpClient client = new TfsHttpClient(CreateOptions(), handler);

        IReadOnlyList<TfsWorkItem> items = await client.GetWorkItemsBatchAsync(
            ids,
            TestContext.Current.CancellationToken);

        items.ShouldBeEmpty();
        handler.Requests.Count.ShouldBe(2);

        using JsonDocument first = JsonDocument.Parse(handler.Requests[0].Body);
        JsonElement firstIds = first.RootElement.GetProperty("ids");
        firstIds.GetArrayLength().ShouldBe(200);
        firstIds[0].GetInt32().ShouldBe(1);
        firstIds[199].GetInt32().ShouldBe(200);

        using JsonDocument second = JsonDocument.Parse(handler.Requests[1].Body);
        JsonElement secondIds = second.RootElement.GetProperty("ids");
        secondIds.GetArrayLength().ShouldBe(5);
        secondIds[0].GetInt32().ShouldBe(201);
        secondIds[4].GetInt32().ShouldBe(205);
    }

    [Fact]
    public async Task GetWorkItemsBatchAsync_DeduplicatesIdsAndReturnsRequestedOrder()
    {
        const string json = """
        {
          "count": 3,
          "value": [
            { "id": 9, "rev": 1, "fields": { "System.Title": "Nine" } },
            { "id": 5, "rev": 1, "fields": { "System.Title": "Five" } },
            { "id": 3, "rev": 1, "fields": { "System.Title": "Three" } }
          ]
        }
        """;
        using MockHttpMessageHandler handler = new MockHttpMessageHandler().EnqueueJson(HttpStatusCode.OK, json);
        using TfsHttpClient client = new TfsHttpClient(CreateOptions(), handler);

        IReadOnlyList<TfsWorkItem> items = await client.GetWorkItemsBatchAsync(
            [5, 3, 5, 9, 3],
            TestContext.Current.CancellationToken);

        items.Select(static item => item.Id).ShouldBe([5, 3, 9]);
        handler.Requests.ShouldHaveSingleItem().Body.ShouldBe("""{"ids":[5,3,9],"$expand":"relations"}""");
    }

    [Fact]
    public async Task GetWorkItemsBatchAsync_WithEmptyIds_MakesNoRequest()
    {
        using MockHttpMessageHandler handler = new MockHttpMessageHandler();
        using TfsHttpClient client = new TfsHttpClient(CreateOptions(), handler);

        IReadOnlyList<TfsWorkItem> items = await client.GetWorkItemsBatchAsync(
            [],
            TestContext.Current.CancellationToken);

        items.ShouldBeEmpty();
        handler.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task GetWorkItemsBatchAsync_WithNonPositiveId_ThrowsArgumentOutOfRangeException(int id)
    {
        using MockHttpMessageHandler handler = new MockHttpMessageHandler();
        using TfsHttpClient client = new TfsHttpClient(CreateOptions(), handler);

        await Should.ThrowAsync<ArgumentOutOfRangeException>(
            () => client.GetWorkItemsBatchAsync([id], TestContext.Current.CancellationToken));

        handler.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task GetWorkItemsBatchAsync_WithTransientServerError_RetriesAndSucceeds()
    {
        const string json = """{"count":1,"value":[{"id":42,"rev":1,"fields":{}}]}""";
        using MockHttpMessageHandler handler = new MockHttpMessageHandler()
            .EnqueueStatus(HttpStatusCode.ServiceUnavailable)
            .EnqueueJson(HttpStatusCode.OK, json);
        using TfsHttpClient client = new TfsHttpClient(CreateOptions(maxRetries: 2), handler);

        IReadOnlyList<TfsWorkItem> items = await client.GetWorkItemsBatchAsync(
            [42],
            TestContext.Current.CancellationToken);

        items.ShouldHaveSingleItem().Id.ShouldBe(42);
        handler.Requests.Count.ShouldBe(2);
    }

    [Fact]
    public async Task GetWorkItemsBatchAsync_WithServerUrl_BuildsCollectionUri()
    {
        using MockHttpMessageHandler handler = new MockHttpMessageHandler()
            .EnqueueJson(HttpStatusCode.OK, """{"count":0,"value":[]}""");
        using TfsHttpClient client = new TfsHttpClient(
            CreateOptions("https://tfs.local/tfs/DefaultCollection"),
            handler);

        await client.GetWorkItemsBatchAsync([42], TestContext.Current.CancellationToken);

        handler.Requests.ShouldHaveSingleItem().RequestUri!.AbsoluteUri.ShouldBe(
            "https://tfs.local/tfs/DefaultCollection/_apis/wit/workitemsbatch?api-version=6.0");
    }

    [Fact]
    public async Task GetWorkItemsBatchAsync_WithCloudUrl_BuildsOrganizationUri()
    {
        using MockHttpMessageHandler handler = new MockHttpMessageHandler()
            .EnqueueJson(HttpStatusCode.OK, """{"count":0,"value":[]}""");
        using TfsHttpClient client = new TfsHttpClient(CreateOptions("https://dev.azure.com/org"), handler);

        await client.GetWorkItemsBatchAsync([42], TestContext.Current.CancellationToken);

        handler.Requests.ShouldHaveSingleItem().RequestUri!.AbsoluteUri.ShouldBe(
            "https://dev.azure.com/org/_apis/wit/workitemsbatch?api-version=6.0");
    }

    [Fact]
    public async Task QueryWorkItemIdsAsync_WithFlatQuery_ReturnsOrderedDistinctIds()
    {
        const string json = """
        {
          "queryType": "flat",
          "workItems": [ { "id": 3 }, { "id": 1 }, { "id": 3 } ]
        }
        """;
        using MockHttpMessageHandler handler = new MockHttpMessageHandler().EnqueueJson(HttpStatusCode.OK, json);
        using TfsHttpClient client = new TfsHttpClient(CreateOptions(), handler);

        IReadOnlyList<int> ids = await client.QueryWorkItemIdsAsync(
            "My Project",
            "SELECT [System.Id] FROM WorkItems",
            TestContext.Current.CancellationToken);

        ids.ShouldBe([3, 1]);
        RecordedRequest request = handler.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Post);
        request.ContentType.ShouldBe("application/json");
        request.RequestUri!.AbsoluteUri.ShouldBe(
            "https://dev.azure.com/org/My%20Project/_apis/wit/wiql?api-version=6.0");
        request.Body.ShouldBe("""{"query":"SELECT [System.Id] FROM WorkItems"}""");
    }

    [Fact]
    public async Task QueryWorkItemIdsAsync_WithTreeQuery_ReadsSourceAndTargetIdsWithoutDuplicates()
    {
        const string json = """
        {
          "queryType": "tree",
          "workItemRelations": [
            { "target": { "id": 1 } },
            { "source": { "id": 1 }, "target": { "id": 2 } },
            { "source": { "id": 2 }, "target": { "id": 2 } }
          ]
        }
        """;
        using MockHttpMessageHandler handler = new MockHttpMessageHandler().EnqueueJson(HttpStatusCode.OK, json);
        using TfsHttpClient client = new TfsHttpClient(CreateOptions(), handler);

        IReadOnlyList<int> ids = await client.QueryWorkItemIdsAsync(
            "Demo",
            "SELECT [System.Id] FROM WorkItemLinks",
            TestContext.Current.CancellationToken);

        ids.ShouldBe([1, 2]);
    }

    [Fact]
    public async Task QueryWorkItemIdsAsync_WithEmptyResponse_ReturnsNoIds()
    {
        using MockHttpMessageHandler handler = new MockHttpMessageHandler()
            .EnqueueJson(HttpStatusCode.OK, "{}");
        using TfsHttpClient client = new TfsHttpClient(CreateOptions(), handler);

        IReadOnlyList<int> ids = await client.QueryWorkItemIdsAsync(
            "Demo",
            "SELECT [System.Id] FROM WorkItems",
            TestContext.Current.CancellationToken);

        ids.ShouldBeEmpty();
    }

    [Fact]
    public async Task QueryWorkItemIdsAsync_WithNonJsonBody_ThrowsTfsApiException()
    {
        using MockHttpMessageHandler handler = new MockHttpMessageHandler()
            .EnqueueJson(HttpStatusCode.OK, "<html><body>Sign in to TFS</body></html>");
        using TfsHttpClient client = new TfsHttpClient(CreateOptions(), handler);

        TfsApiException exception = await Should.ThrowAsync<TfsApiException>(
            () => client.QueryWorkItemIdsAsync(
                "Demo",
                "SELECT [System.Id] FROM WorkItems",
                TestContext.Current.CancellationToken));

        exception.StatusCode.ShouldBe(HttpStatusCode.OK);
        exception.ResponseBody.ShouldNotBeNull().ShouldContain("Sign in to TFS");
        exception.InnerException.ShouldBeOfType<JsonException>();
    }

    [Fact]
    public async Task QueryWorkItemIdsAsync_WithBlankArguments_ThrowsArgumentException()
    {
        using MockHttpMessageHandler handler = new MockHttpMessageHandler();
        using TfsHttpClient client = new TfsHttpClient(CreateOptions(), handler);

        await Should.ThrowAsync<ArgumentException>(
            () => client.QueryWorkItemIdsAsync(" ", "SELECT [System.Id] FROM WorkItems", TestContext.Current.CancellationToken));
        await Should.ThrowAsync<ArgumentException>(
            () => client.QueryWorkItemIdsAsync("Demo", " ", TestContext.Current.CancellationToken));
        handler.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task GetWorkItemAsync_WithNonAuthoritativeInformation_ThrowsAuthenticationFailure()
    {
        using MockHttpMessageHandler handler = new MockHttpMessageHandler()
            .EnqueueStatus(HttpStatusCode.NonAuthoritativeInformation);
        using TfsHttpClient client = new TfsHttpClient(CreateOptions(), handler);

        TfsApiException exception = await Should.ThrowAsync<TfsApiException>(
            () => client.GetWorkItemAsync(1, TestContext.Current.CancellationToken));

        exception.StatusCode.ShouldBe(HttpStatusCode.NonAuthoritativeInformation);
        exception.Message.ShouldContain("login page", Case.Insensitive);
        handler.Requests.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task GetWorkItemAsync_WithNonJsonBody_ThrowsTfsApiExceptionWithSnippet()
    {
        using MockHttpMessageHandler handler = new MockHttpMessageHandler()
            .EnqueueJson(HttpStatusCode.OK, "<html><body>Sign in to TFS</body></html>");
        using TfsHttpClient client = new TfsHttpClient(CreateOptions(), handler);

        TfsApiException exception = await Should.ThrowAsync<TfsApiException>(
            () => client.GetWorkItemAsync(1, TestContext.Current.CancellationToken));

        exception.StatusCode.ShouldBe(HttpStatusCode.OK);
        exception.ResponseBody.ShouldNotBeNull();
        exception.ResponseBody.ShouldContain("Sign in to TFS");
        exception.Message.ShouldContain("Sign in to TFS");
        exception.InnerException.ShouldBeOfType<JsonException>();
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task GetWorkItemAsync_WithErrorStatus_ThrowsTfsApiException(HttpStatusCode statusCode)
    {
        using MockHttpMessageHandler handler = new MockHttpMessageHandler().EnqueueJson(
            statusCode,
            """{"message":"TF400813: Access denied","errorCode":401}""");
        using TfsHttpClient client = new TfsHttpClient(CreateOptions(), handler);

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
        using MockHttpMessageHandler handler = new MockHttpMessageHandler().EnqueueStatus(HttpStatusCode.NotFound);
        using TfsHttpClient client = new TfsHttpClient(CreateOptions(), handler);

        TfsApiException exception = await Should.ThrowAsync<TfsApiException>(
            () => client.GetWorkItemAsync(1, TestContext.Current.CancellationToken));

        exception.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        exception.Message.ShouldContain("points to the collection root");
        exception.Message.ShouldContain("does not include the project name");
    }

    [Fact]
    public async Task GetWorkItemAsync_WithOtherErrorStatus_DoesNotMentionCollectionRoot()
    {
        using MockHttpMessageHandler handler = new MockHttpMessageHandler().EnqueueStatus(HttpStatusCode.BadRequest);
        using TfsHttpClient client = new TfsHttpClient(CreateOptions(), handler);

        TfsApiException exception = await Should.ThrowAsync<TfsApiException>(
            () => client.GetWorkItemAsync(1, TestContext.Current.CancellationToken));

        exception.Message.ShouldNotContain("collection root");
    }

    [Fact]
    public async Task GetWorkItemAsync_WithTooManyRequests_HonorsRetryAfterAndSucceeds()
    {
        using MockHttpMessageHandler handler = new MockHttpMessageHandler()
            .Enqueue(_ =>
            {
                HttpResponseMessage response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
                response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.Zero);
                return response;
            })
            .EnqueueJson(HttpStatusCode.OK, WorkItemJson);
        using TfsHttpClient client = new TfsHttpClient(CreateOptions(maxRetries: 2), handler);

        TfsWorkItem item = await client.GetWorkItemAsync(42, TestContext.Current.CancellationToken);

        item.Id.ShouldBe(42);
        handler.Requests.Count.ShouldBe(2);
    }

    [Fact]
    public async Task GetWorkItemAsync_WithTransientServerErrors_RetriesThenThrows()
    {
        using MockHttpMessageHandler handler = new MockHttpMessageHandler()
            .EnqueueStatus(HttpStatusCode.InternalServerError)
            .EnqueueStatus(HttpStatusCode.BadGateway)
            .EnqueueStatus(HttpStatusCode.ServiceUnavailable);
        using TfsHttpClient client = new TfsHttpClient(CreateOptions(maxRetries: 2), handler);

        await Should.ThrowAsync<TfsApiException>(
            () => client.GetWorkItemAsync(42, TestContext.Current.CancellationToken));

        handler.Requests.Count.ShouldBe(3);
    }

    [Fact]
    public async Task GetWorkItemAsync_WithCancelledToken_ThrowsOperationCanceledException()
    {
        using MockHttpMessageHandler handler = new MockHttpMessageHandler();
        using TfsHttpClient client = new TfsHttpClient(CreateOptions(), handler);
        using CancellationTokenSource cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(
            () => client.GetWorkItemAsync(42, cancellation.Token));

        handler.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task GetWorkItemAsync_WithLogger_WritesRequestLineWithoutCredentials()
    {
        using MockHttpMessageHandler handler = new MockHttpMessageHandler().EnqueueJson(HttpStatusCode.OK, WorkItemJson);
        RecordingDiagnosticLogger logger = new();
        using TfsHttpClient client = new TfsHttpClient(CreateOptions(pat: "secret-pat-value"), handler, logger);

        await client.GetWorkItemAsync(42, TestContext.Current.CancellationToken);

        logger.Entries.ShouldHaveSingleItem().Stage.ShouldBe("http");
        string message = logger.Entries[0].Message;
        message.ShouldStartWith("GET https://dev.azure.com/org/_apis/wit/workitems/42?");
        message.ShouldContain("-> 200 OK (");
        message.ShouldContain("ms)");
        message.ShouldNotContain("secret-pat-value");
        message.ShouldNotContain("Authorization", Case.Insensitive);
    }

    [Fact]
    public async Task GetWorkItemAsync_TransientFailure_LogsRetryAndFinalRequest()
    {
        using MockHttpMessageHandler handler = new MockHttpMessageHandler()
            .EnqueueStatus(HttpStatusCode.ServiceUnavailable)
            .EnqueueJson(HttpStatusCode.OK, WorkItemJson);
        RecordingDiagnosticLogger logger = new();
        using TfsHttpClient client = new TfsHttpClient(CreateOptions(maxRetries: 1), handler, logger);

        await client.GetWorkItemAsync(42, TestContext.Current.CancellationToken);

        logger.Entries.Count.ShouldBe(3);
        logger.Entries.ShouldAllBe(static entry => entry.Stage == "http");
        logger.Entries[0].Message.ShouldContain("-> 503 Service Unavailable");
        logger.Entries[1].Message.ShouldContain("-> 503; retrying in 0ms (attempt 1/1)");
        logger.Entries[2].Message.ShouldContain("-> 200 OK");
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
        using MockHttpMessageHandler handler = new MockHttpMessageHandler()
            .EnqueueStatus(statusCode)
            .EnqueueJson(HttpStatusCode.OK, WorkItemJson);
        using TfsHttpClient client = new TfsHttpClient(CreateOptions(maxRetries: 2), handler);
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
        using MockHttpMessageHandler handler = new MockHttpMessageHandler()
            .EnqueueStatus(statusCode)
            .EnqueueJson(HttpStatusCode.OK, WorkItemJson);
        using TfsHttpClient client = new TfsHttpClient(CreateOptions(maxRetries: 2), handler);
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
        using MockHttpMessageHandler handler = new MockHttpMessageHandler();
        using TfsHttpClient client = new TfsHttpClient(CreateOptions(), handler);

        await Should.ThrowAsync<ArgumentOutOfRangeException>(
            () => client.GetWorkItemAsync(id, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task CreateWorkItemAsync_WithBlankProject_ThrowsArgumentException()
    {
        using MockHttpMessageHandler handler = new MockHttpMessageHandler();
        using TfsHttpClient client = new TfsHttpClient(CreateOptions(), handler);
        WorkItemPatchOperation[] operations = [WorkItemPatchOperation.AddField("System.Title", "x")];

        await Should.ThrowAsync<ArgumentException>(
            () => client.CreateWorkItemAsync(" ", "Task", operations, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Constructor_WithRelativeBaseUrl_ThrowsArgumentException()
    {
        TfsClientOptions options = new TfsClientOptions { BaseUrl = new Uri("/relative", UriKind.Relative) };
        using MockHttpMessageHandler handler = new MockHttpMessageHandler();

        Should.Throw<ArgumentException>(() => new TfsHttpClient(options, handler));
    }

    [Fact]
    public void Constructor_WithPatModeButNoToken_ThrowsArgumentException()
    {
        TfsClientOptions options = CreateOptions(pat: null);
        using MockHttpMessageHandler handler = new MockHttpMessageHandler();

        Should.Throw<ArgumentException>(() => new TfsHttpClient(options, handler));
    }

    [Fact]
    public void Constructor_WithBlankApiVersion_ThrowsArgumentException()
    {
        TfsClientOptions options = CreateOptions() with { ApiVersion = " " };
        using MockHttpMessageHandler handler = new MockHttpMessageHandler();

        Should.Throw<ArgumentException>(() => new TfsHttpClient(options, handler));
    }

    [Fact]
    public void Constructor_WithNegativeRetries_ThrowsArgumentException()
    {
        TfsClientOptions options = CreateOptions() with { MaxRetries = -1 };
        using MockHttpMessageHandler handler = new MockHttpMessageHandler();

        Should.Throw<ArgumentException>(() => new TfsHttpClient(options, handler));
    }

    [Fact]
    public void Constructor_WithNonPositiveTimeout_ThrowsArgumentException()
    {
        TfsClientOptions options = CreateOptions() with { Timeout = TimeSpan.Zero };
        using MockHttpMessageHandler handler = new MockHttpMessageHandler();

        Should.Throw<ArgumentException>(() => new TfsHttpClient(options, handler));
    }

    [Fact]
    public async Task UploadAttachmentAsync_WithServerUrl_PostsOctetStreamAndParsesReference()
    {
        const string json = """
        {
          "id": "11111111-2222-3333-4444-555555555555",
          "url": "https://tfs.local/tfs/DefaultCollection/_apis/wit/attachments/11111111-2222-3333-4444-555555555555?fileName=my%20file.txt"
        }
        """;
        using MockHttpMessageHandler handler = new MockHttpMessageHandler().EnqueueJson(HttpStatusCode.OK, json);
        using TfsHttpClient client = new TfsHttpClient(
            CreateOptions("https://tfs.local/tfs/DefaultCollection"),
            handler);
        using MemoryStream content = new MemoryStream(Encoding.UTF8.GetBytes("hello"));

        TfsAttachmentReference reference = await client.UploadAttachmentAsync(
            "My Project",
            "my file.txt",
            content,
            TestContext.Current.CancellationToken);

        reference.Id.ShouldBe(Guid.Parse("11111111-2222-3333-4444-555555555555"));
        reference.Url.AbsoluteUri.ShouldBe(
            "https://tfs.local/tfs/DefaultCollection/_apis/wit/attachments/11111111-2222-3333-4444-555555555555?fileName=my%20file.txt");

        RecordedRequest request = handler.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Post);
        request.ContentType.ShouldBe("application/octet-stream");
        request.RequestUri!.AbsoluteUri.ShouldBe(
            "https://tfs.local/tfs/DefaultCollection/My%20Project/_apis/wit/attachments?fileName=my%20file.txt&api-version=6.0");
        request.Body.ShouldBe("hello");

        content.CanRead.ShouldBeTrue("the caller owns the uploaded stream");
        content.Position = 0;
        using StreamReader reader = new StreamReader(content);
        (await reader.ReadToEndAsync(TestContext.Current.CancellationToken)).ShouldBe("hello");
    }

    [Fact]
    public async Task UploadAttachmentAsync_WithCloudUrl_BuildsOrganizationUri()
    {
        const string json = """
        {
          "id": "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee",
          "url": "https://dev.azure.com/org/_apis/wit/attachments/aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee?fileName=diagram.png"
        }
        """;
        using MockHttpMessageHandler handler = new MockHttpMessageHandler().EnqueueJson(HttpStatusCode.OK, json);
        using TfsHttpClient client = new TfsHttpClient(CreateOptions("https://dev.azure.com/org"), handler);
        using MemoryStream content = new MemoryStream(Encoding.UTF8.GetBytes("image"));

        await client.UploadAttachmentAsync(
            "Demo",
            "diagram.png",
            content,
            TestContext.Current.CancellationToken);

        handler.Requests.ShouldHaveSingleItem().RequestUri!.AbsoluteUri.ShouldBe(
            "https://dev.azure.com/org/Demo/_apis/wit/attachments?fileName=diagram.png&api-version=6.0");
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task UploadAttachmentAsync_WithErrorStatus_ThrowsTfsApiException(HttpStatusCode statusCode)
    {
        using MockHttpMessageHandler handler = new MockHttpMessageHandler().EnqueueJson(
            statusCode,
            """{"message":"TF400813: Access denied","errorCode":401}""");
        using TfsHttpClient client = new TfsHttpClient(CreateOptions(), handler);
        using MemoryStream content = new MemoryStream(Encoding.UTF8.GetBytes("data"));

        TfsApiException exception = await Should.ThrowAsync<TfsApiException>(
            () => client.UploadAttachmentAsync("Demo", "file.bin", content, TestContext.Current.CancellationToken));

        exception.StatusCode.ShouldBe(statusCode);
        exception.Message.ShouldContain("TF400813: Access denied");
        handler.Requests.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task UploadAttachmentAsync_WithNonAuthoritativeInformation_ThrowsAuthenticationFailure()
    {
        using MockHttpMessageHandler handler = new MockHttpMessageHandler()
            .EnqueueStatus(HttpStatusCode.NonAuthoritativeInformation);
        using TfsHttpClient client = new TfsHttpClient(CreateOptions(), handler);
        using MemoryStream content = new MemoryStream(Encoding.UTF8.GetBytes("data"));

        TfsApiException exception = await Should.ThrowAsync<TfsApiException>(
            () => client.UploadAttachmentAsync("Demo", "file.bin", content, TestContext.Current.CancellationToken));

        exception.StatusCode.ShouldBe(HttpStatusCode.NonAuthoritativeInformation);
        exception.Message.ShouldContain("login page", Case.Insensitive);
    }

    [Fact]
    public async Task UploadAttachmentAsync_WithNonJsonBody_ThrowsTfsApiExceptionWithSnippet()
    {
        using MockHttpMessageHandler handler = new MockHttpMessageHandler()
            .EnqueueJson(HttpStatusCode.OK, "<html><body>Sign in to TFS</body></html>");
        using TfsHttpClient client = new TfsHttpClient(CreateOptions(), handler);
        using MemoryStream content = new MemoryStream(Encoding.UTF8.GetBytes("data"));

        TfsApiException exception = await Should.ThrowAsync<TfsApiException>(
            () => client.UploadAttachmentAsync("Demo", "file.bin", content, TestContext.Current.CancellationToken));

        exception.StatusCode.ShouldBe(HttpStatusCode.OK);
        exception.ResponseBody.ShouldNotBeNull().ShouldContain("Sign in to TFS");
        exception.InnerException.ShouldBeOfType<JsonException>();
    }

    [Fact]
    public async Task UploadAttachmentAsync_WithEmptyGuid_ThrowsTfsApiException()
    {
        const string json = """
        {
          "id": "00000000-0000-0000-0000-000000000000",
          "url": "https://dev.azure.com/org/_apis/wit/attachments/empty"
        }
        """;
        using MockHttpMessageHandler handler = new MockHttpMessageHandler().EnqueueJson(HttpStatusCode.OK, json);
        using TfsHttpClient client = new TfsHttpClient(CreateOptions(), handler);
        using MemoryStream content = new MemoryStream(Encoding.UTF8.GetBytes("data"));

        TfsApiException exception = await Should.ThrowAsync<TfsApiException>(
            () => client.UploadAttachmentAsync("Demo", "file.bin", content, TestContext.Current.CancellationToken));

        exception.Message.ShouldContain("valid id");
    }

    [Fact]
    public async Task UploadAttachmentAsync_WithBlankArguments_ThrowsArgumentException()
    {
        using MockHttpMessageHandler handler = new MockHttpMessageHandler();
        using TfsHttpClient client = new TfsHttpClient(CreateOptions(), handler);
        using MemoryStream content = new MemoryStream(Encoding.UTF8.GetBytes("data"));

        await Should.ThrowAsync<ArgumentException>(
            () => client.UploadAttachmentAsync(" ", "file.bin", content, TestContext.Current.CancellationToken));
        await Should.ThrowAsync<ArgumentException>(
            () => client.UploadAttachmentAsync("Demo", " ", content, TestContext.Current.CancellationToken));
        await Should.ThrowAsync<ArgumentNullException>(
            () => client.UploadAttachmentAsync("Demo", "file.bin", null!, TestContext.Current.CancellationToken));

        handler.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task UploadAttachmentAsync_WithTransientStatus_RetriesAndSucceeds(HttpStatusCode statusCode)
    {
        const string json = """
        {
          "id": "11111111-2222-3333-4444-555555555555",
          "url": "https://dev.azure.com/org/_apis/wit/attachments/x?fileName=file.bin"
        }
        """;
        using MockHttpMessageHandler handler = new MockHttpMessageHandler()
            .Enqueue(_ =>
            {
                HttpResponseMessage response = new(statusCode);
                response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.Zero);
                return response;
            })
            .EnqueueJson(HttpStatusCode.OK, json);
        using TfsHttpClient client = new TfsHttpClient(CreateOptions(maxRetries: 2), handler);
        using MemoryStream content = new MemoryStream(Encoding.UTF8.GetBytes("data"));

        TfsAttachmentReference reference = await client.UploadAttachmentAsync(
            "Demo",
            "file.bin",
            content,
            TestContext.Current.CancellationToken);

        reference.Id.ShouldBe(Guid.Parse("11111111-2222-3333-4444-555555555555"));
        handler.Requests.Count.ShouldBe(2);
        handler.Requests.ShouldAllBe(static request =>
            request.Method == HttpMethod.Post && request.Body == "data");
    }

    [Fact]
    public async Task UploadAttachmentAsync_WithInternalServerError_DoesNotRetry()
    {
        const string json = """
        {
          "id": "11111111-2222-3333-4444-555555555555",
          "url": "https://dev.azure.com/org/_apis/wit/attachments/x?fileName=file.bin"
        }
        """;
        using MockHttpMessageHandler handler = new MockHttpMessageHandler()
            .EnqueueJson(HttpStatusCode.InternalServerError, """{"message":"boom"}""")
            .EnqueueJson(HttpStatusCode.OK, json);
        using TfsHttpClient client = new TfsHttpClient(CreateOptions(maxRetries: 2), handler);
        using MemoryStream content = new MemoryStream(Encoding.UTF8.GetBytes("data"));

        TfsApiException exception = await Should.ThrowAsync<TfsApiException>(
            () => client.UploadAttachmentAsync("Demo", "file.bin", content, TestContext.Current.CancellationToken));

        exception.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        handler.Requests.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task GetWorkItemAsync_WithLongNonJsonBody_TruncatesMessageSnippetButKeepsResponseBody()
    {
        string body = "<html>" + new string('x', 400) + "</html>";
        using MockHttpMessageHandler handler = new MockHttpMessageHandler()
            .EnqueueJson(HttpStatusCode.OK, body);
        using TfsHttpClient client = new TfsHttpClient(CreateOptions(), handler);

        TfsApiException exception = await Should.ThrowAsync<TfsApiException>(
            () => client.GetWorkItemAsync(1, TestContext.Current.CancellationToken));

        exception.Message.ShouldContain(body[..250] + "...");
        exception.Message.ShouldNotContain(body);
        exception.ResponseBody.ShouldBe(body);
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
