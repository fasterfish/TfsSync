using NetArchTest.Rules;
using TfsSync.Core;

namespace TfsSync.Architecture.Tests;

public sealed class CoreBoundaryTests
{
    [Fact]
    public void CoreDoesNotDependOnSpectreConsole()
    {
        var result = Types.InAssembly(typeof(CoreAssembly).Assembly)
            .ShouldNot()
            .HaveDependencyOn("Spectre.Console")
            .GetResult();

        result.IsSuccessful.ShouldBeTrue();
    }
}
