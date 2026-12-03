using Spectre.Console.Cli;

namespace TfsSync.Cli.Commands;

/// <summary>
/// Defines the connection options shared by commands that call TFS.
/// </summary>
public class TfsConnectionSettings : CommandSettings
{
    /// <summary>
    /// Gets or sets the collection base URL; overrides <c>TFS_URL</c>.
    /// </summary>
    [CommandOption("--url <URL>")]
    public string? Server { get; set; }

    /// <summary>
    /// Gets or sets the authentication mode (<c>none</c>, <c>pat</c>, or <c>ntlm</c>); overrides <c>TFS_AUTH</c>.
    /// </summary>
    [CommandOption("--auth <MODE>")]
    public string? Auth { get; set; }

    /// <summary>
    /// Gets or sets the API version; overrides <c>TFS_API_VERSION</c>. Defaults to <c>6.0</c>.
    /// </summary>
    [CommandOption("--api-version <VERSION>")]
    public string? ApiVersion { get; set; }
}
