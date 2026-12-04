namespace TfsSync.Core.Application.Api;

/// <summary>
/// Selects how the TFS REST client authenticates against the server.
/// </summary>
public enum TfsAuthMode
{
    /// <summary>
    /// No credentials are sent; the server must allow anonymous access.
    /// </summary>
    None = 0,

    /// <summary>
    /// Sends a Personal Access Token using HTTP Basic authentication (works on-prem and in the cloud).
    /// </summary>
    Pat = 1,

    /// <summary>
    /// Uses the current Windows identity via NTLM (self-hosted TFS / Azure DevOps Server on Windows).
    /// </summary>
    Ntlm = 2,
}

/// <summary>
/// Configures the TFS / Azure DevOps REST client.
/// </summary>
public sealed record TfsClientOptions
{
    /// <summary>
    /// Gets the collection base URL; a trailing slash is added automatically.
    /// </summary>
    /// <remarks>
    /// Self-hosted example: <c>https://tfs.company.local/tfs/DefaultCollection/</c>.
    /// Cloud example: <c>https://dev.azure.com/my-org/</c>.
    /// </remarks>
    public required Uri BaseUrl
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            field = value.IsAbsoluteUri && !value.AbsoluteUri.EndsWith('/')
                ? new Uri(value.AbsoluteUri + "/", UriKind.Absolute)
                : value;
        }
    }

    /// <summary>
    /// Gets the API version sent as the <c>api-version</c> query parameter.
    /// </summary>
    public string ApiVersion { get; init; } = "6.0";

    /// <summary>
    /// Gets the authentication mode used for requests.
    /// </summary>
    public TfsAuthMode AuthMode { get; init; } = TfsAuthMode.None;

    /// <summary>
    /// Gets the Personal Access Token used when <see cref="AuthMode"/> is <see cref="TfsAuthMode.Pat"/>.
    /// </summary>
    public string? PersonalAccessToken { get; init; }

    /// <summary>
    /// Gets the per-request timeout.
    /// </summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(100);

    /// <summary>
    /// Gets the maximum number of retries for transient failures.
    /// </summary>
    public int MaxRetries { get; init; } = 3;

    /// <summary>
    /// Gets the base delay used for exponential backoff when the server does not send <c>Retry-After</c>.
    /// </summary>
    public TimeSpan RetryBaseDelay { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Gets a value indicating whether the client checks certificate revocation lists.
    /// </summary>
    /// <remarks>
    /// Defaults to <see langword="false"/> because self-hosted TFS servers are often isolated from
    /// the internet, where revocation lookups stall or fail.
    /// </remarks>
    public bool CheckCertificateRevocationList { get; init; }

    /// <summary>
    /// Gets a value indicating whether the client should authenticate with the current Windows identity.
    /// </summary>
    public bool UseDefaultCredentials => AuthMode == TfsAuthMode.Ntlm;
}
