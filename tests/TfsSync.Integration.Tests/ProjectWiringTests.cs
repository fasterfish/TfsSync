using TfsSync.Core;

namespace TfsSync.Integration.Tests;

public sealed class ProjectWiringTests
{
    [Fact]
    public void IntegrationProjectReferencesCore()
    {
        typeof(CoreAssembly).Assembly.GetName().Name.ShouldBe("TfsSync.Core");
    }
}
