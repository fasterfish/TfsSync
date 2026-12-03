using System.Reflection;
using NetArchTest.Rules;
using TfsSync.Core;

namespace TfsSync.Architecture.Tests;

public sealed class CoreBoundaryTests
{
    private static readonly Assembly CoreAssembly = typeof(CoreAssembly).Assembly;
    private static readonly Assembly CliAssembly = Assembly.Load("tfssync");

    [Fact]
    public void DomainDoesNotDependOnOuterLayersOrLibraries()
    {
        var result = Types.InAssembly(CoreAssembly)
            .That().ResideInNamespace("TfsSync.Core.Domain")
            .ShouldNot().HaveDependencyOnAny(
                "TfsSync.Core.Application",
                "TfsSync.Core.Infrastructure",
                "TfsSync.Cli",
                "YamlDotNet",
                "Markdig",
                "Spectre.Console",
                "System.Net.Http")
            .GetResult();

        AssertSuccessful(result);
    }

    [Fact]
    public void ApplicationDoesNotDependOnInfrastructureOrCli()
    {
        var result = Types.InAssembly(CoreAssembly)
            .That().ResideInNamespace("TfsSync.Core.Application")
            .ShouldNot().HaveDependencyOnAny("TfsSync.Core.Infrastructure", "TfsSync.Cli")
            .GetResult();

        AssertSuccessful(result);
    }

    [Fact]
    public void ApplicationDoesNotDependOnMarkdig()
    {
        var result = Types.InAssembly(CoreAssembly)
            .That().ResideInNamespace("TfsSync.Core.Application")
            .ShouldNot().HaveDependencyOnAny("Markdig")
            .GetResult();

        AssertSuccessful(result);
    }

    [Fact]
    public void CoreDoesNotDependOnCliOrSpectreConsole()
    {
        var result = Types.InAssembly(CoreAssembly)
            .ShouldNot().HaveDependencyOnAny("TfsSync.Cli", "Spectre.Console")
            .GetResult();

        AssertSuccessful(result);
    }

    [Fact]
    public void CoreAndCliInterfacesStartWithI()
    {
        var result = Types.InAssemblies([CoreAssembly, CliAssembly])
            .That().AreInterfaces()
            .Should().HaveNameStartingWith("I", StringComparison.Ordinal)
            .GetResult();

        AssertSuccessful(result);
    }

    [Fact]
    public void CliCommandsAreSealed()
    {
        var result = Types.InAssembly(CliAssembly)
            .That().ImplementInterface(typeof(Spectre.Console.Cli.ICommand))
            .Should().BeSealed()
            .GetResult();

        AssertSuccessful(result);
    }

    [Fact]
    public void CliCommandsAreNamedWithCommandSuffix()
    {
        var result = Types.InAssembly(CliAssembly)
            .That().ImplementInterface(typeof(Spectre.Console.Cli.ICommand))
            .Should().HaveNameEndingWith("Command", StringComparison.Ordinal)
            .GetResult();

        AssertSuccessful(result);
    }

    [Fact]
    public void CustomExceptionsEndWithException()
    {
        var result = Types.InAssemblies([CoreAssembly, CliAssembly])
            .That().Inherit(typeof(Exception))
            .Should().HaveNameEndingWith("Exception", StringComparison.Ordinal)
            .GetResult();

        AssertSuccessful(result);
    }

    private static void AssertSuccessful(NetArchTest.Rules.TestResult result)
    {
        var failingTypes = result.FailingTypeNames is null
            ? string.Empty
            : string.Join(", ", result.FailingTypeNames);
        result.IsSuccessful.ShouldBeTrue($"Architecture violations: {failingTypes}");
    }
}
