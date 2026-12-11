using System.Diagnostics.CodeAnalysis;
using TfsSync.Core.Application.Api;

namespace TfsSync.Cli.Services;

/// <summary>
/// Resolves TFS connection settings from command-line flags and environment variables.
/// </summary>
internal static class TfsConnectionResolver
{
    /// <summary>The environment variable that holds the collection base URL.</summary>
    public const string UrlVariable = "TFS_URL";

    /// <summary>The environment variable that holds the Personal Access Token.</summary>
    public const string PatVariable = "TFS_PAT";

    /// <summary>The environment variable that holds the default project.</summary>
    public const string ProjectVariable = "TFS_PROJECT";

    /// <summary>The environment variable that holds the authentication mode.</summary>
    public const string AuthVariable = "TFS_AUTH";

    /// <summary>The environment variable that holds the API version.</summary>
    public const string ApiVersionVariable = "TFS_API_VERSION";

    private const string DefaultApiVersion = "6.0";
    private const string CloudHost = "dev.azure.com";

    /// <summary>
    /// Resolves the client options. Precedence is flags, then environment variables, then manifest
    /// defaults, then built-in defaults.
    /// </summary>
    /// <param name="url">The <c>--url</c> flag value.</param>
    /// <param name="auth">The <c>--auth</c> flag value.</param>
    /// <param name="apiVersion">The <c>--api-version</c> flag value.</param>
    /// <param name="readEnvironment">Reads an environment variable by name.</param>
    /// <param name="defaultUrl">The <c>tfs.url</c> fallback from the manifest.</param>
    /// <param name="defaultAuth">The <c>tfs.auth</c> fallback from the manifest.</param>
    /// <param name="defaultApiVersion">The <c>tfs.apiVersion</c> fallback from the manifest.</param>
    /// <returns>The resolved options, or the configuration error that prevents creating them.</returns>
    public static TfsConnectionResolution Resolve(
        string? url,
        string? auth,
        string? apiVersion,
        Func<string, string?> readEnvironment,
        string? defaultUrl = null,
        string? defaultAuth = null,
        string? defaultApiVersion = null)
    {
        ArgumentNullException.ThrowIfNull(readEnvironment);

        string? resolvedUrl = FirstNonBlank(
            FirstNonBlank(url, readEnvironment(UrlVariable)),
            defaultUrl);
        if (resolvedUrl is null)
        {
            return new TfsConnectionResolution(
                null,
                $"A TFS collection URL is required. Pass --url, set {UrlVariable}, or declare tfs.url.");
        }

        if (!TryResolveBaseUrl(resolvedUrl, out Uri? baseUri, out string? urlError))
        {
            return new TfsConnectionResolution(null, urlError);
        }

        string? authValue = FirstNonBlank(
            FirstNonBlank(auth, readEnvironment(AuthVariable)),
            defaultAuth);
        string? patValue = readEnvironment(PatVariable);
        string? pat = string.IsNullOrWhiteSpace(patValue) ? null : patValue.Trim();

        if (!TryParseAuth(authValue, out TfsAuthMode authMode))
        {
            return new TfsConnectionResolution(
                null,
                $"Authentication mode '{authValue}' is not supported. Use none, pat, or ntlm.");
        }

        if (authValue is null)
        {
            authMode = pat is null ? TfsAuthMode.None : TfsAuthMode.Pat;
        }

        if (authMode == TfsAuthMode.Pat && pat is null)
        {
            return new TfsConnectionResolution(
                null,
                $"Authentication mode 'pat' requires the {PatVariable} environment variable.");
        }

        string resolvedApiVersion =
            FirstNonBlank(
                FirstNonBlank(apiVersion, readEnvironment(ApiVersionVariable)),
                defaultApiVersion)
            ?? DefaultApiVersion;

        TfsClientOptions options = new TfsClientOptions
        {
            BaseUrl = baseUri,
            AuthMode = authMode,
            PersonalAccessToken = authMode == TfsAuthMode.Pat ? pat : null,
            ApiVersion = resolvedApiVersion,
        };

        return new TfsConnectionResolution(options, null);
    }

    /// <summary>
    /// Determines whether any source configures a collection URL.
    /// </summary>
    /// <param name="url">The <c>--url</c> flag value.</param>
    /// <param name="readEnvironment">Reads an environment variable by name.</param>
    /// <param name="defaultUrl">The <c>tfs.url</c> fallback from the manifest.</param>
    /// <returns><see langword="true"/> when a non-blank URL is configured anywhere.</returns>
    public static bool IsUrlConfigured(
        string? url,
        Func<string, string?> readEnvironment,
        string? defaultUrl = null)
    {
        ArgumentNullException.ThrowIfNull(readEnvironment);
        return FirstNonBlank(FirstNonBlank(url, readEnvironment(UrlVariable)), defaultUrl) is not null;
    }

    /// <summary>
    /// Resolves the project with flag-over-environment precedence.
    /// </summary>
    /// <param name="project">The <c>--project</c> flag value.</param>
    /// <param name="readEnvironment">Reads an environment variable by name.</param>
    /// <returns>The resolved project, or <see langword="null"/> when neither source declares one.</returns>
    public static string? ResolveProject(string? project, Func<string, string?> readEnvironment)
    {
        ArgumentNullException.ThrowIfNull(readEnvironment);
        return FirstNonBlank(project, readEnvironment(ProjectVariable));
    }

    /// <summary>
    /// Validates a collection URL and returns its parsed absolute URI.
    /// </summary>
    /// <param name="value">The URL to validate.</param>
    /// <param name="baseUri">The parsed URL when validation succeeds.</param>
    /// <param name="error">The validation error when validation fails.</param>
    /// <returns><see langword="true"/> when the URL is an absolute HTTP(S) collection URL.</returns>
    public static bool TryResolveBaseUrl(
        string value,
        [NotNullWhen(true)] out Uri? baseUri,
        out string? error)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);

        error = null;
        if (!Uri.TryCreate(value, UriKind.Absolute, out Uri? parsed)
            || (parsed.Scheme != Uri.UriSchemeHttp && parsed.Scheme != Uri.UriSchemeHttps))
        {
            baseUri = null;
            error = $"'{value}' is not an absolute HTTP or HTTPS URL.";
            return false;
        }

        if (!string.IsNullOrEmpty(parsed.Query)
            || !string.IsNullOrEmpty(parsed.Fragment)
            || !string.IsNullOrEmpty(parsed.UserInfo))
        {
            baseUri = null;
            error = $"--url / {UrlVariable} must not contain a query string, fragment, or embedded user information.";
            return false;
        }

        if (HasProjectInCloudPath(parsed))
        {
            baseUri = null;
            error = $"--url / {UrlVariable} must be the organization URL (https://dev.azure.com/{{org}}/) without the "
                + $"project name, but '{value}' includes one. Pass the project via --project, "
                + $"{ProjectVariable}, or tfs.project.";
            return false;
        }

        baseUri = parsed;
        return true;
    }

    /// <summary>
    /// Determines whether <paramref name="value"/> is a supported authentication mode.
    /// </summary>
    /// <param name="value">The authentication mode to validate.</param>
    /// <returns><see langword="true"/> when the mode is <c>none</c>, <c>pat</c>, or <c>ntlm</c>.</returns>
    public static bool IsSupportedAuthMode(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        return TryParseAuth(value, out _);
    }

    private static bool TryParseAuth(string? value, out TfsAuthMode authMode)
    {
        if (value is null)
        {
            authMode = TfsAuthMode.None;
            return true;
        }

        if (string.Equals(value, "none", StringComparison.OrdinalIgnoreCase))
        {
            authMode = TfsAuthMode.None;
            return true;
        }

        if (string.Equals(value, "pat", StringComparison.OrdinalIgnoreCase))
        {
            authMode = TfsAuthMode.Pat;
            return true;
        }

        if (string.Equals(value, "ntlm", StringComparison.OrdinalIgnoreCase))
        {
            authMode = TfsAuthMode.Ntlm;
            return true;
        }

        authMode = TfsAuthMode.None;
        return false;
    }

    private static bool HasProjectInCloudPath(Uri uri)
    {
        if (!string.Equals(uri.Host, CloudHost, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        int segments = 0;
        foreach (string segment in uri.Segments)
        {
            if (!string.Equals(segment, "/", StringComparison.Ordinal))
            {
                segments++;
                if (segments >= 2)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static string? FirstNonBlank(string? first, string? second)
    {
        if (!string.IsNullOrWhiteSpace(first))
        {
            return first.Trim();
        }

        return string.IsNullOrWhiteSpace(second) ? null : second.Trim();
    }
}

/// <summary>
/// Represents the outcome of resolving TFS connection settings.
/// </summary>
/// <param name="Options">The resolved client options, or <see langword="null"/> when resolution failed.</param>
/// <param name="Error">The configuration error, or <see langword="null"/> when resolution succeeded.</param>
internal sealed record TfsConnectionResolution(TfsClientOptions? Options, string? Error);
