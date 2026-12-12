using System.Diagnostics.CodeAnalysis;
using System.Net.Http.Headers;
using System.Text;
using TfsSync.Core.Application;
using TfsSync.Core.Application.Api;

namespace TfsSync.Core.Infrastructure.Http;

/// <summary>
/// Default <see cref="ITfsClient"/> implementation using a direct <see cref="HttpClient"/>.
/// </summary>
public sealed partial class TfsHttpClient : ITfsClient, IDisposable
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
}
