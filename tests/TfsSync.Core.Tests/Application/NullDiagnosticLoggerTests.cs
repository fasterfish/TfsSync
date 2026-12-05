using TfsSync.Core.Application;

namespace TfsSync.Core.Tests.Application;

public sealed class NullDiagnosticLoggerTests
{
    [Fact]
    public void Instance_IsDisabled()
    {
        NullDiagnosticLogger.Instance.IsEnabled.ShouldBeFalse();
    }

    [Fact]
    public void Log_IgnoresMessages()
    {
        Should.NotThrow(() => NullDiagnosticLogger.Instance.Log("sync", "ignored"));
    }
}
