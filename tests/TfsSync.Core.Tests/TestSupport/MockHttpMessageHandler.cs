using System.Net;
using System.Net.Http.Headers;
using System.Text;

namespace TfsSync.Core.Tests.TestSupport;

internal sealed class MockHttpMessageHandler : HttpMessageHandler
{
    private readonly Queue<Func<HttpRequestMessage, HttpResponseMessage>> _responses = new();

    public List<RecordedRequest> Requests { get; } = [];

    public MockHttpMessageHandler Enqueue(Func<HttpRequestMessage, HttpResponseMessage> responder)
    {
        ArgumentNullException.ThrowIfNull(responder);
        _responses.Enqueue(responder);
        return this;
    }

    public MockHttpMessageHandler EnqueueJson(HttpStatusCode statusCode, string json) =>
        Enqueue(_ => new HttpResponseMessage(statusCode)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        });

    public MockHttpMessageHandler EnqueueStatus(HttpStatusCode statusCode) =>
        Enqueue(_ => new HttpResponseMessage(statusCode));

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        string body = request.Content is null
            ? string.Empty
            : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        Requests.Add(new RecordedRequest(
            request.Method,
            request.RequestUri,
            request.Content?.Headers.ContentType?.MediaType,
            request.Headers.Authorization,
            body));

        if (!_responses.TryDequeue(out Func<HttpRequestMessage, HttpResponseMessage>? responder))
        {
            throw new InvalidOperationException("No HTTP response was queued for the request.");
        }

        return responder(request);
    }
}

internal sealed record RecordedRequest(
    HttpMethod Method,
    Uri? RequestUri,
    string? ContentType,
    AuthenticationHeaderValue? Authorization,
    string Body);
