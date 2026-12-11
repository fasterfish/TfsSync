using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using TfsSync.Core.Application;
using TfsSync.Core.Application.Api;

namespace TfsSync.Core.Infrastructure.Http;

/// <summary>
/// Default <see cref="ITfsClient"/> implementation using a direct <see cref="HttpClient"/>.
/// </summary>
public sealed class TfsHttpClient : ITfsClient, IDisposable
{
    private const string JsonMediaType = "application/json";
    private const string JsonPatchMediaType = "application/json-patch+json";
    private const int MaxBatchSize = 200;
    private const int MaxErrorBodyLength = 4096;
    private const string NotFoundHint =
        " Verify that --url / TFS_URL points to the collection root (e.g. https://tfs/tfs/DefaultCollection/) and does not include the project name.";
    private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromSeconds(30);

    private readonly TfsClientOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly Uri _baseUrl;
    private readonly HttpClient _httpClient;
    private readonly IDiagnosticLogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="TfsHttpClient"/> class with the default handler wiring.
    /// </summary>
    /// <param name="options">The client options.</param>
    /// <param name="logger">The optional diagnostic logger; when omitted, diagnostics are discarded.</param>
    /// <exception cref="ArgumentException"><paramref name="options"/> contains an invalid setting.</exception>
    public TfsHttpClient(TfsClientOptions options, IDiagnosticLogger? logger = null)
        : this(options, handler: null, TimeProvider.System, disposeHandler: true, logger)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="TfsHttpClient"/> class with a custom message handler.
    /// </summary>
    /// <param name="options">The client options.</param>
    /// <param name="handler">The handler that sends HTTP requests; it remains owned by the caller.</param>
    /// <param name="logger">The optional diagnostic logger; when omitted, diagnostics are discarded.</param>
    /// <exception cref="ArgumentNullException"><paramref name="handler"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="options"/> contains an invalid setting.</exception>
    public TfsHttpClient(TfsClientOptions options, HttpMessageHandler handler, IDiagnosticLogger? logger = null)
        : this(options, handler, TimeProvider.System, disposeHandler: false, logger)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="TfsHttpClient"/> class with a custom message handler and time source.
    /// </summary>
    /// <param name="options">The client options.</param>
    /// <param name="handler">The handler that sends HTTP requests; it remains owned by the caller.</param>
    /// <param name="timeProvider">The time source used for retry backoff.</param>
    /// <param name="logger">The optional diagnostic logger; when omitted, diagnostics are discarded.</param>
    /// <exception cref="ArgumentNullException"><paramref name="handler"/> or <paramref name="timeProvider"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="options"/> contains an invalid setting.</exception>
    public TfsHttpClient(
        TfsClientOptions options,
        HttpMessageHandler handler,
        TimeProvider timeProvider,
        IDiagnosticLogger? logger = null)
        : this(options, handler, timeProvider, disposeHandler: false, logger)
    {
    }

    private TfsHttpClient(
        TfsClientOptions options,
        HttpMessageHandler? handler,
        TimeProvider timeProvider,
        bool disposeHandler,
        IDiagnosticLogger? logger)
    {
        ValidateOptions(options);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _options = options;
        _timeProvider = timeProvider;
        _baseUrl = options.BaseUrl;
        _logger = logger ?? NullDiagnosticLogger.Instance;
        _httpClient = handler is null
            ? CreateDefaultHttpClient(options)
            : new HttpClient(handler, disposeHandler) { Timeout = options.Timeout };

        if (options.AuthMode == TfsAuthMode.Pat && options.PersonalAccessToken is { } token)
        {
            string credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($":{token}"));
            _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", credentials);
        }
    }

    /// <inheritdoc />
    public async Task<TfsWorkItem> GetWorkItemAsync(int id, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);

        Uri uri = BuildWorkItemUri(id, expandRelations: true);
        using HttpResponseMessage response = await SendWithRetryAsync(HttpMethod.Get, uri, body: null, cancellationToken)
            .ConfigureAwait(false);
        return await ReadWorkItemAsync(response, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<TfsWorkItem> CreateWorkItemAsync(
        string project,
        string workItemType,
        IReadOnlyList<WorkItemPatchOperation> operations,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(project);
        ArgumentException.ThrowIfNullOrWhiteSpace(workItemType);
        ArgumentNullException.ThrowIfNull(operations);

        Uri uri = BuildCreateUri(project, workItemType);
        string body = TfsJsonSerializer.SerializePatch(operations);
        using HttpResponseMessage response = await SendWithRetryAsync(HttpMethod.Post, uri, body, cancellationToken)
            .ConfigureAwait(false);
        return await ReadWorkItemAsync(response, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<TfsWorkItem> UpdateWorkItemAsync(
        int id,
        IReadOnlyList<WorkItemPatchOperation> operations,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);
        ArgumentNullException.ThrowIfNull(operations);

        Uri uri = BuildWorkItemUri(id, expandRelations: false);
        string body = TfsJsonSerializer.SerializePatch(operations);
        using HttpResponseMessage response = await SendWithRetryAsync(HttpMethod.Patch, uri, body, cancellationToken)
            .ConfigureAwait(false);
        return await ReadWorkItemAsync(response, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<TfsWorkItem>> GetWorkItemsBatchAsync(
        IReadOnlyList<int> ids,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids);

        List<int> requested = new List<int>(ids.Count);
        HashSet<int> seen = [];
        foreach (int id in ids)
        {
            if (id <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(ids),
                    id,
                    "Work item identifiers must be positive.");
            }

            if (seen.Add(id))
            {
                requested.Add(id);
            }
        }

        if (requested.Count == 0)
        {
            return [];
        }

        Uri uri = BuildWorkItemsBatchUri();
        Dictionary<int, TfsWorkItem> fetched = new Dictionary<int, TfsWorkItem>(requested.Count);
        List<TfsWorkItem> extra = [];
        for (int offset = 0; offset < requested.Count; offset += MaxBatchSize)
        {
            int take = Math.Min(MaxBatchSize, requested.Count - offset);
            int[] chunk = new int[take];
            requested.CopyTo(offset, chunk, 0, take);

            string body = JsonSerializer.Serialize(
                new TfsWorkItemsBatchRequest(chunk),
                TfsJsonContext.Default.TfsWorkItemsBatchRequest);
            using HttpResponseMessage response = await SendWithRetryAsync(
                HttpMethod.Post,
                uri,
                body,
                cancellationToken,
                JsonMediaType,
                isIdempotent: true).ConfigureAwait(false);

            TfsWorkItemsBatchResponse? payload = await ReadBatchAsync(response, cancellationToken).ConfigureAwait(false);
            if (payload?.Value is not { } values)
            {
                continue;
            }

            foreach (TfsWorkItemResponse value in values)
            {
                TfsWorkItem item = TfsWorkItemMapper.Map(value);
                if (seen.Contains(item.Id))
                {
                    fetched[item.Id] = item;
                }
                else
                {
                    extra.Add(item);
                }
            }
        }

        List<TfsWorkItem> result = new List<TfsWorkItem>(requested.Count + extra.Count);
        foreach (int id in requested)
        {
            if (fetched.TryGetValue(id, out TfsWorkItem? item))
            {
                result.Add(item);
            }
        }

        result.AddRange(extra);
        return result;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<int>> QueryWorkItemIdsAsync(
        string project,
        string wiql,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(project);
        ArgumentException.ThrowIfNullOrWhiteSpace(wiql);

        Uri uri = BuildWiqlUri(project);
        string body = JsonSerializer.Serialize(new TfsWiqlRequest(wiql), TfsJsonContext.Default.TfsWiqlRequest);
        using HttpResponseMessage response = await SendWithRetryAsync(
            HttpMethod.Post,
            uri,
            body,
            cancellationToken,
            JsonMediaType,
            isIdempotent: true).ConfigureAwait(false);

        string payloadText = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        TfsWiqlResponse? payload;
        try
        {
            payload = JsonSerializer.Deserialize(payloadText, TfsJsonContext.Default.TfsWiqlResponse);
        }
        catch (JsonException exception)
        {
            string? snippet = Truncate(payloadText);
            throw new TfsApiException(
                $"The TFS server returned a non-JSON WIQL response with HTTP {(int)response.StatusCode} "
                + $"({response.ReasonPhrase ?? "Unknown"}). Response snippet: {snippet}",
                response.StatusCode,
                snippet,
                exception);
        }

        List<int> result = [];
        HashSet<int> seen = [];
        if (payload?.WorkItems is { Count: > 0 } workItems)
        {
            foreach (TfsWiqlWorkItemReference item in workItems)
            {
                AddWorkItemId(result, seen, item.Id);
            }
        }
        else if (payload?.WorkItemRelations is { Count: > 0 } relations)
        {
            foreach (TfsWiqlRelationReference relation in relations)
            {
                if (relation.Source is { } source)
                {
                    AddWorkItemId(result, seen, source.Id);
                }

                if (relation.Target is { } target)
                {
                    AddWorkItemId(result, seen, target.Id);
                }
            }
        }

        return result;
    }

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
            string? snippet = Truncate(body);
            throw new TfsApiException(
                $"The TFS server returned a non-JSON field response with HTTP "
                + $"{(int)response.StatusCode} ({response.ReasonPhrase ?? "Unknown"}). Response snippet: {snippet}",
                response.StatusCode,
                snippet,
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
        buffer.Position = 0;
        using HttpRequestMessage request = new(HttpMethod.Post, uri);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(JsonMediaType));
        using StreamContent streamContent = new(buffer);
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

        if (statusCode == HttpStatusCode.NonAuthoritativeInformation || !response.IsSuccessStatusCode)
        {
            throw await CreateApiExceptionAsync(response, uri, cancellationToken).ConfigureAwait(false);
        }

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
            string? snippet = Truncate(body);
            throw new TfsApiException(
                $"The TFS server returned a non-JSON attachment response with HTTP {(int)response.StatusCode} "
                + $"({response.ReasonPhrase ?? "Unknown"}). Response snippet: {snippet}",
                response.StatusCode,
                snippet,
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

    /// <summary>
    /// Releases the HTTP resources owned by the client.
    /// </summary>
    public void Dispose()
    {
        _httpClient.Dispose();
        GC.SuppressFinalize(this);
    }

    internal static HttpClientHandler CreateDefaultHandler(TfsClientOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        bool useDefaultCredentials = options.AuthMode == TfsAuthMode.Ntlm;
        return new HttpClientHandler
        {
            UseDefaultCredentials = useDefaultCredentials,
            PreAuthenticate = useDefaultCredentials,
            CheckCertificateRevocationList = options.CheckCertificateRevocationList,
        };
    }

    [SuppressMessage(
        "Reliability",
        "CA2000:Dispose objects before losing scope",
        Justification = "Ownership of the handler is transferred to HttpClient with disposeHandler: true.")]
    private static HttpClient CreateDefaultHttpClient(TfsClientOptions options)
    {
        HttpClientHandler handler = CreateDefaultHandler(options);
        return new HttpClient(handler, disposeHandler: true)
        {
            Timeout = options.Timeout,
        };
    }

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

    private static void ValidateOptions(TfsClientOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (!options.BaseUrl.IsAbsoluteUri
            || (options.BaseUrl.Scheme != Uri.UriSchemeHttp && options.BaseUrl.Scheme != Uri.UriSchemeHttps))
        {
            throw new ArgumentException("BaseUrl must be an absolute HTTP or HTTPS URL.", nameof(options));
        }

        if (string.IsNullOrWhiteSpace(options.ApiVersion))
        {
            throw new ArgumentException("ApiVersion must not be blank.", nameof(options));
        }

        if (!Enum.IsDefined(options.AuthMode))
        {
            throw new ArgumentException("AuthMode is not a defined value.", nameof(options));
        }

        if (options.AuthMode == TfsAuthMode.Pat && string.IsNullOrWhiteSpace(options.PersonalAccessToken))
        {
            throw new ArgumentException("PersonalAccessToken is required when AuthMode is Pat.", nameof(options));
        }

        if (options.Timeout <= TimeSpan.Zero)
        {
            throw new ArgumentException("Timeout must be positive.", nameof(options));
        }

        if (options.MaxRetries < 0)
        {
            throw new ArgumentException("MaxRetries must not be negative.", nameof(options));
        }

        if (options.RetryBaseDelay < TimeSpan.Zero)
        {
            throw new ArgumentException("RetryBaseDelay must not be negative.", nameof(options));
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

    private static async Task<TfsWorkItem> ReadWorkItemAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(body))
        {
            throw new TfsApiException(
                "The TFS server returned an empty work item payload.",
                response.StatusCode,
                responseBody: null);
        }

        TfsWorkItemResponse? payload;
        try
        {
            payload = JsonSerializer.Deserialize(body, TfsJsonContext.Default.TfsWorkItemResponse);
        }
        catch (JsonException exception)
        {
            string? snippet = Truncate(body);
            throw new TfsApiException(
                $"The TFS server returned a non-JSON work item response with HTTP {(int)response.StatusCode} "
                + $"({response.ReasonPhrase ?? "Unknown"}). Response snippet: {snippet}",
                response.StatusCode,
                snippet,
                exception);
        }

        return payload is null
            ? throw new TfsApiException("The TFS server returned an empty work item payload.", response.StatusCode, responseBody: null)
            : TfsWorkItemMapper.Map(payload);
    }

    private static async Task<TfsWorkItemsBatchResponse?> ReadBatchAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return JsonSerializer.Deserialize(body, TfsJsonContext.Default.TfsWorkItemsBatchResponse);
        }
        catch (JsonException exception)
        {
            string? snippet = Truncate(body);
            throw new TfsApiException(
                $"The TFS server returned a non-JSON work items batch response with HTTP "
                + $"{(int)response.StatusCode} ({response.ReasonPhrase ?? "Unknown"}). Response snippet: {snippet}",
                response.StatusCode,
                snippet,
                exception);
        }
    }

    private static void AddWorkItemId(List<int> ids, HashSet<int> seen, int id)
    {
        if (id > 0 && seen.Add(id))
        {
            ids.Add(id);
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
