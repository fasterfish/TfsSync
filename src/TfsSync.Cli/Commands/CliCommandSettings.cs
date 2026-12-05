using System.ComponentModel;

namespace TfsSync.Cli.Commands;

/// <summary>
/// Base settings that add opt-in diagnostic logging to every command.
/// </summary>
public class CliCommandSettings : CommandSettings
{
    /// <summary>
    /// Gets or sets a value indicating whether step-by-step diagnostic logs are written to stderr.
    /// </summary>
    [CommandOption("-v|--verbose")]
    [Description("Write step-by-step diagnostic logs to stderr.")]
    public bool Verbose { get; set; }
}
