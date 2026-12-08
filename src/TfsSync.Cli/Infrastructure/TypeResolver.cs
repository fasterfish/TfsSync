namespace TfsSync.Cli.Infrastructure;

/// <summary>
/// Resolves command dependencies from the Microsoft dependency injection container.
/// </summary>
internal sealed class TypeResolver : ITypeResolver, IDisposable
{
    private readonly IServiceProvider _provider;

    /// <summary>
    /// Initializes a resolver over <paramref name="provider"/>.
    /// </summary>
    /// <param name="provider">The service provider that owns the resolved services.</param>
    public TypeResolver(IServiceProvider provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        _provider = provider;
    }

    /// <inheritdoc />
    public object? Resolve(Type? type) => type is null ? null : _provider.GetService(type);

    /// <inheritdoc />
    public void Dispose()
    {
        if (_provider is IDisposable disposable)
        {
            disposable.Dispose();
        }
    }
}
