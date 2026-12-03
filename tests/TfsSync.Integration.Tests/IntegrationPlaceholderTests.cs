namespace TfsSync.Integration.Tests;

public sealed class IntegrationPlaceholderTests
{
    [Fact]
    [Trait("Category", "Integration")]
    public void PlaceholderIsSkippedByDefaultTestRun()
    {
        true.ShouldBeTrue();
    }
}
