using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using TfsSync.Core.Application.Api;

namespace TfsSync.Core.Infrastructure.Http;

public sealed partial class TfsHttpClient
{
    /// <inheritdoc />
    public async Task<IReadOnlySet<string>> GetReadOnlyFieldReferencesAsync(
        string project,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(project);

        Uri uri = BuildFieldsUri(project);
        using HttpResponseMessage response = await SendWithRetryAsync(HttpMethod.Get, uri, body: null, cancellationToken)
            .ConfigureAwait(false);
        string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(body))
        {
            return FrozenSet<string>.Empty;
        }

        TfsWorkItemFieldsResponse? payload;
        try
        {
            payload = JsonSerializer.Deserialize(body, TfsJsonContext.Default.TfsWorkItemFieldsResponse);
        }
        catch (JsonException exception)
        {
            string? snippet = TruncateForMessage(body);
            throw new TfsApiException(
                $"The TFS server returned a non-JSON field response with HTTP "
                + $"{(int)response.StatusCode} ({response.ReasonPhrase ?? "Unknown"}). Response snippet: {snippet}",
                response.StatusCode,
                Truncate(body),
                exception);
        }

        if (payload?.Value is null)
        {
            return FrozenSet<string>.Empty;
        }

        return payload.Value
            .Where(static field => field.ReadOnly && !string.IsNullOrWhiteSpace(field.ReferenceName))
            .Select(static field => field.ReferenceName!)
            .ToFrozenSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <inheritdoc />
    public async Task<TfsAttachmentReference> UploadAttachmentAsync(
        string project,
        string fileName,
        Stream content,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(project);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentNullException.ThrowIfNull(content);

        Uri uri = BuildAttachmentUri(project, fileName);
        using MemoryStream buffer = new();
        await content.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);

        int attempt = 0;
        while (true)
        {
            using HttpRequestMessage request = new(HttpMethod.Post, uri);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(JsonMediaType));
            using ByteArrayContent streamContent = new(buffer.GetBuffer(), 0, (int)buffer.Length);
            streamContent.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            request.Content = streamContent;

            long started = Stopwatch.GetTimestamp();
            using HttpResponseMessage response = await _httpClient
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);

            HttpStatusCode statusCode = response.StatusCode;
            if (_logger.IsEnabled)
            {
                long elapsedMilliseconds = (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                _logger.Log(
                    "http",
                    $"{HttpMethod.Post.Method} {uri.AbsoluteUri} -> {(int)statusCode} "
                    + $"{response.ReasonPhrase} ({elapsedMilliseconds}ms)");
            }

            if (statusCode == HttpStatusCode.NonAuthoritativeInformation)
            {
                throw await CreateApiExceptionAsync(response, uri, cancellationToken).ConfigureAwait(false);
            }

            if (response.IsSuccessStatusCode)
            {
                return await ReadAttachmentReferenceAsync(response, cancellationToken).ConfigureAwait(false);
            }

            TimeSpan delay;
            try
            {
                if (attempt >= _options.MaxRetries
                    || !IsTransient(HttpMethod.Post, response.StatusCode, isIdempotent: false))
                {
                    throw await CreateApiExceptionAsync(response, uri, cancellationToken).ConfigureAwait(false);
                }

                delay = GetRetryDelay(response, attempt);
            }
            finally
            {
                response.Dispose();
            }

            if (_logger.IsEnabled)
            {
                _logger.Log(
                    "http",
                    $"{HttpMethod.Post.Method} {uri.AbsoluteUri} -> {(int)statusCode}; "
                    + $"retrying in {(long)delay.TotalMilliseconds}ms (attempt {attempt + 1}/{_options.MaxRetries})");
            }

            await Task.Delay(delay, _timeProvider, cancellationToken).ConfigureAwait(false);
            attempt++;
        }
    }

    private static async Task<TfsAttachmentReference> ReadAttachmentReferenceAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(body))
        {
            throw new TfsApiException(
                "The TFS server returned an empty attachment payload.",
                response.StatusCode,
                responseBody: null);
        }

        TfsAttachmentResponse? payload;
        try
        {
            payload = JsonSerializer.Deserialize(body, TfsJsonContext.Default.TfsAttachmentResponse);
        }
        catch (JsonException exception)
        {
            string? snippet = TruncateForMessage(body);
            throw new TfsApiException(
                $"The TFS server returned a non-JSON attachment response with HTTP {(int)response.StatusCode} "
                + $"({response.ReasonPhrase ?? "Unknown"}). Response snippet: {snippet}",
                response.StatusCode,
                Truncate(body),
                exception);
        }

        if (payload is null || payload.Id == Guid.Empty)
        {
            throw new TfsApiException(
                "The TFS server returned an attachment response without a valid id.",
                response.StatusCode,
                Truncate(body));
        }

        if (!Uri.TryCreate(payload.Url, UriKind.Absolute, out Uri? url))
        {
            throw new TfsApiException(
                "The TFS server returned an attachment response without an absolute URL.",
                response.StatusCode,
                Truncate(body));
        }

        return new TfsAttachmentReference(payload.Id, url);
    }
}
