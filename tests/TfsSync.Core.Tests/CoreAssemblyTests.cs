namespace TfsSync.Core.Tests;

public sealed class CoreAssemblyTests
{
    [Fact]
    public void CoreAssemblyHasExpectedName()
    {
        typeof(CoreAssembly).Assembly.GetName().Name.ShouldBe("TfsSync.Core");
    }
}
