using TfsSync.Core.Application;

namespace TfsSync.Core.Tests.TestSupport;

internal sealed class RecordingDiagnosticLogger : IDiagnosticLogger
{
    public bool IsEnabled => true;

    public List<DiagnosticEntry> Entries { get; } = [];

    public void Log(string stage, string message) => Entries.Add(new DiagnosticEntry(stage, message));
}

internal sealed record DiagnosticEntry(string Stage, string Message);
