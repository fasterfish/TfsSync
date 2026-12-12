using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using TfsSync.Core.Application.Api;

namespace TfsSync.Core.Infrastructure.Http;

public sealed partial class TfsHttpClient
{
    private const int MaxErrorSnippetLength = 250;

    private static HttpRequestMessage CreateRequest(
        HttpMethod method,
        Uri uri,
        string? body,
        string mediaType)
    {
        HttpRequestMessage request = new HttpRequestMessage(method, uri);
        if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, mediaType);
        }

        return request;
    }

    private static bool IsTransient(HttpMethod method, HttpStatusCode statusCode, bool isIdempotent)
    {
        // A POST that creates a work item is not idempotent: retrying after an ambiguous server
        // failure could create duplicates. Only retry when the server explicitly throttles or
        // signals temporary unavailability. Read-only POST calls opt into the GET retry rules.
        if (method == HttpMethod.Post && !isIdempotent)
        {
            return statusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable;
        }

        return statusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests
            || (int)statusCode >= 500;
    }

    private static string? Truncate(string body)
    {
        if (body.Length == 0)
        {
            return null;
        }

        return body.Length <= MaxErrorBodyLength ? body : body[..MaxErrorBodyLength];
    }

    private static string? TruncateForMessage(string body) =>
        body.Length <= MaxErrorSnippetLength ? body : body[..MaxErrorSnippetLength] + "...";

    private static string? TryReadErrorMessage(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            TfsErrorResponse? error = JsonSerializer.Deserialize(body, TfsJsonContext.Default.TfsErrorResponse);
            return string.IsNullOrWhiteSpace(error?.Message) ? null : error.Message;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private async Task<HttpResponseMessage> SendWithRetryAsync(
        HttpMethod method,
        Uri uri,
        string? body,
        CancellationToken cancellationToken,
        string mediaType = JsonPatchMediaType,
        bool isIdempotent = false)
    {
        int attempt = 0;
        while (true)
        {
            using HttpRequestMessage request = CreateRequest(method, uri, body, mediaType);
            long started = Stopwatch.GetTimestamp();
            HttpResponseMessage response = await _httpClient
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);

            HttpStatusCode statusCode = response.StatusCode;
            if (_logger.IsEnabled)
            {
                long elapsedMilliseconds = (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                _logger.Log(
                    "http",
                    $"{method.Method} {uri.AbsoluteUri} -> {(int)statusCode} "
                    + $"{response.ReasonPhrase} ({elapsedMilliseconds}ms)");
            }

            if (response.StatusCode == HttpStatusCode.NonAuthoritativeInformation)
            {
                try
                {
                    throw await CreateApiExceptionAsync(response, uri, cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    response.Dispose();
                }
            }

            if (response.IsSuccessStatusCode)
            {
                return response;
            }

            TimeSpan delay;
            try
            {
                if (attempt >= _options.MaxRetries || !IsTransient(method, response.StatusCode, isIdempotent))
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
                    $"{method.Method} {uri.AbsoluteUri} -> {(int)statusCode}; "
                    + $"retrying in {(long)delay.TotalMilliseconds}ms (attempt {attempt + 1}/{_options.MaxRetries})");
            }

            await Task.Delay(delay, _timeProvider, cancellationToken).ConfigureAwait(false);
            attempt++;
        }
    }

    private static async Task<TfsApiException> CreateApiExceptionAsync(
        HttpResponseMessage response,
        Uri requestUri,
        CancellationToken cancellationToken)
    {
        string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        string? detail = TryReadErrorMessage(body);
        string reason = response.ReasonPhrase ?? "Unknown";

        string message = detail is null
            ? $"TFS request to '{requestUri}' failed with HTTP {(int)response.StatusCode} ({reason})."
            : $"TFS request to '{requestUri}' failed with HTTP {(int)response.StatusCode} ({reason}): {detail}";

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            message += NotFoundHint;
        }
        else if (response.StatusCode == HttpStatusCode.NonAuthoritativeInformation)
        {
            message += " HTTP 203 usually means the server returned a login page instead of the REST API; "
                + "verify the authentication mode and credentials.";
        }

        return new TfsApiException(message, response.StatusCode, Truncate(body));
    }

    private TimeSpan GetRetryDelay(HttpResponseMessage response, int attempt)
    {
        RetryConditionHeaderValue? retryAfter = response.Headers.RetryAfter;
        if (retryAfter?.Delta is { } delta)
        {
            return ClampDelay(delta);
        }

        if (retryAfter?.Date is { } date)
        {
            return ClampDelay(date - _timeProvider.GetUtcNow());
        }

        long multiplier = 1L << Math.Min(attempt, 5);
        return ClampDelay(TimeSpan.FromTicks(_options.RetryBaseDelay.Ticks * multiplier));
    }

    private static TimeSpan ClampDelay(TimeSpan delay)
    {
        if (delay <= TimeSpan.Zero)
        {
            return TimeSpan.Zero;
        }

        return delay > MaxRetryDelay ? MaxRetryDelay : delay;
    }

    private Uri BuildWorkItemUri(int id, bool expandRelations)
    {
        string expand = expandRelations ? "$expand=relations&" : string.Empty;
        return new Uri(
            _baseUrl,
            $"_apis/wit/workitems/{id}?{expand}api-version={Uri.EscapeDataString(_options.ApiVersion)}");
    }

    private Uri BuildCreateUri(string project, string workItemType) =>
        new(
            _baseUrl,
            $"{Uri.EscapeDataString(project)}/_apis/wit/workitems/${Uri.EscapeDataString(workItemType)}"
            + $"?api-version={Uri.EscapeDataString(_options.ApiVersion)}");

    private Uri BuildFieldsUri(string project) =>
        new(
            _baseUrl,
            $"{Uri.EscapeDataString(project)}/_apis/wit/fields"
            + $"?api-version={Uri.EscapeDataString(_options.ApiVersion)}");

    private Uri BuildWorkItemsBatchUri() =>
        new(
            _baseUrl,
            $"_apis/wit/workitemsbatch?api-version={Uri.EscapeDataString(_options.ApiVersion)}");

    private Uri BuildWiqlUri(string project) =>
        new(
            _baseUrl,
            $"{Uri.EscapeDataString(project)}/_apis/wit/wiql"
            + $"?api-version={Uri.EscapeDataString(_options.ApiVersion)}");

    private Uri BuildAttachmentUri(string project, string fileName) =>
        new(
            _baseUrl,
            $"{Uri.EscapeDataString(project.Trim())}/_apis/wit/attachments"
            + $"?fileName={Uri.EscapeDataString(fileName.Trim())}"
            + $"&api-version={Uri.EscapeDataString(_options.ApiVersion)}");
}
