using TfsSync.Core.Application;

namespace TfsSync.Cli.Infrastructure;

/// <summary>
/// Writes opt-in diagnostic messages to standard error so stdout stays machine-readable.
/// </summary>
internal sealed class StderrDiagnosticLogger : IDiagnosticLogger
{
    private readonly TextWriter _writer;

    /// <summary>
    /// Initializes a logger that writes to <paramref name="writer"/>.
    /// </summary>
    /// <param name="writer">The writer that receives diagnostic lines.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    public StderrDiagnosticLogger(TextWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        _writer = writer;
    }

    /// <inheritdoc />
    public bool IsEnabled { get; set; }

    /// <inheritdoc />
    public void Log(string stage, string message)
    {
        if (!IsEnabled)
        {
            return;
        }

        _writer.WriteLine($"[{stage}] {message}");
    }
}
