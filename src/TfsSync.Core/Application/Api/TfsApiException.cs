using System.Net;

namespace TfsSync.Core.Application.Api;

/// <summary>
/// Represents a failed TFS / Azure DevOps REST request.
/// </summary>
public sealed class TfsApiException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TfsApiException"/> class.
    /// </summary>
    public TfsApiException()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="TfsApiException"/> class with a message.
    /// </summary>
    /// <param name="message">The error message.</param>
    public TfsApiException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="TfsApiException"/> class with a message and inner exception.
    /// </summary>
    /// <param name="message">The error message.</param>
    /// <param name="innerException">The exception that caused this failure.</param>
    public TfsApiException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="TfsApiException"/> class with an HTTP status and response body.
    /// </summary>
    /// <param name="message">The error message.</param>
    /// <param name="statusCode">The HTTP status code returned by the server.</param>
    /// <param name="responseBody">The truncated response body, or <see langword="null"/> when empty.</param>
    public TfsApiException(string message, HttpStatusCode statusCode, string? responseBody)
        : base(message)
    {
        StatusCode = statusCode;
        ResponseBody = responseBody;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="TfsApiException"/> class with an HTTP status,
    /// response body, and the exception that caused the failure.
    /// </summary>
    /// <param name="message">The error message.</param>
    /// <param name="statusCode">The HTTP status code returned by the server.</param>
    /// <param name="responseBody">The truncated response body, or <see langword="null"/> when empty.</param>
    /// <param name="innerException">The exception that caused this failure.</param>
    public TfsApiException(
        string message,
        HttpStatusCode statusCode,
        string? responseBody,
        Exception innerException)
        : base(message, innerException)
    {
        StatusCode = statusCode;
        ResponseBody = responseBody;
    }

    /// <summary>
    /// Gets the HTTP status code returned by the server, or <see langword="null"/> when the failure was not an HTTP response.
    /// </summary>
    public HttpStatusCode? StatusCode { get; }

    /// <summary>
    /// Gets the truncated response body, or <see langword="null"/> when the server returned no body.
    /// </summary>
    public string? ResponseBody { get; }
}
