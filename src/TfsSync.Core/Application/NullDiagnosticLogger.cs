namespace TfsSync.Core.Application;

/// <summary>
/// An <see cref="IDiagnosticLogger"/> that discards every message.
/// </summary>
public sealed class NullDiagnosticLogger : IDiagnosticLogger
{
    /// <summary>
    /// Gets the shared no-op logger.
    /// </summary>
    public static NullDiagnosticLogger Instance { get; } = new();

    private NullDiagnosticLogger()
    {
    }

    /// <inheritdoc />
    public bool IsEnabled => false;

    /// <inheritdoc />
    public void Log(string stage, string message)
    {
        // Intentionally empty: diagnostic logging is opt-in.
    }
}
