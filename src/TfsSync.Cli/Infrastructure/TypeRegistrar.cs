using Microsoft.Extensions.DependencyInjection;
using Spectre.Console.Cli;

namespace TfsSync.Cli.Infrastructure;

/// <summary>
/// Adapts the Microsoft dependency injection container to Spectre.Console.Cli.
/// </summary>
internal sealed class TypeRegistrar : ITypeRegistrar
{
    private readonly IServiceCollection _services;

    /// <summary>
    /// Initializes a registrar over <paramref name="services"/>.
    /// </summary>
    /// <param name="services">The service collection that receives registrations.</param>
    public TypeRegistrar(IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        _services = services;
    }

    /// <inheritdoc />
    public ITypeResolver Build() => new TypeResolver(_services.BuildServiceProvider());

    /// <inheritdoc />
    public void Register(Type service, Type implementation)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(implementation);
        _services.AddSingleton(service, implementation);
    }

    /// <inheritdoc />
    public void RegisterInstance(Type service, object implementation)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(implementation);
        _services.AddSingleton(service, implementation);
    }

    /// <inheritdoc />
    public void RegisterLazy(Type service, Func<object> factory)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(factory);
        _services.AddSingleton(service, _ => factory());
    }
}
