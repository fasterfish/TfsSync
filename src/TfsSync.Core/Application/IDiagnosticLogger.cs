namespace TfsSync.Core.Application;

/// <summary>
/// Receives opt-in diagnostic messages from the application and infrastructure layers.
/// </summary>
/// <remarks>
/// Implementations must never receive credentials; callers are responsible for logging only
/// non-sensitive values such as request methods, URLs, stages, and outcome summaries.
/// </remarks>
public interface IDiagnosticLogger
{
    /// <summary>
    /// Gets a value indicating whether diagnostic messages are currently collected.
    /// </summary>
    bool IsEnabled { get; }

    /// <summary>
    /// Writes a diagnostic message.
    /// </summary>
    /// <param name="stage">A short stage name, such as <c>sync</c> or <c>http</c>.</param>
    /// <param name="message">The message to write.</param>
    void Log(string stage, string message);
}
