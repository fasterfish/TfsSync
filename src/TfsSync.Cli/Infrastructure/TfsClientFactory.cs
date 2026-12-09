using TfsSync.Core.Application;
using TfsSync.Core.Application.Api;
using TfsSync.Core.Infrastructure.Http;

namespace TfsSync.Cli.Infrastructure;

/// <summary>
/// Creates the TFS client used by commands.
/// </summary>
internal interface ITfsClientFactory
{
    /// <summary>
    /// Creates a client for the resolved connection options.
    /// </summary>
    /// <param name="options">The validated client options.</param>
    /// <returns>A client owned by the caller and released through <see cref="Release"/>.</returns>
    ITfsClient Create(TfsClientOptions options);

    /// <summary>
    /// Releases the resources owned by a client created by this factory.
    /// </summary>
    /// <param name="client">The client to release.</param>
    void Release(ITfsClient client);
}

/// <summary>
/// Default factory that builds <see cref="TfsHttpClient"/> instances.
/// </summary>
internal sealed class TfsClientFactory : ITfsClientFactory
{
    private readonly IDiagnosticLogger _logger;

    /// <summary>
    /// Initializes the factory.
    /// </summary>
    /// <param name="logger">The diagnostic logger passed to each client.</param>
    /// <exception cref="ArgumentNullException"><paramref name="logger"/> is <see langword="null"/>.</exception>
    public TfsClientFactory(IDiagnosticLogger logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        _logger = logger;
    }

    /// <inheritdoc />
    public ITfsClient Create(TfsClientOptions options) => new TfsHttpClient(options, _logger);

    /// <inheritdoc />
    public void Release(ITfsClient client)
    {
        ArgumentNullException.ThrowIfNull(client);
        (client as IDisposable)?.Dispose();
    }
}
