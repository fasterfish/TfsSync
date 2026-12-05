using System.Reflection;

namespace TfsSync.Cli.Tests;

public sealed class CliAssemblyTests
{
    [Fact]
    public void CliAssemblyIsAnExecutableNamedTfssync()
    {
        Assembly assembly = Assembly.Load("tfssync");

        assembly.GetName().Name.ShouldBe("tfssync");
        assembly.EntryPoint.ShouldNotBeNull();
    }
}
