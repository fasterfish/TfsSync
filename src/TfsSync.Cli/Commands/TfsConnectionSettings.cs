using System.ComponentModel;

namespace TfsSync.Cli.Commands;

/// <summary>
/// Defines the connection options shared by commands that call TFS.
/// </summary>
public class TfsConnectionSettings : CliCommandSettings
{
    /// <summary>
    /// Gets or sets the collection/organization base URL WITHOUT project name
    /// (e.g. https://tfs.local/tfs/DefaultCollection/ or https://dev.azure.com/org/).
    /// Pass project via --project, TFS_PROJECT, or defaults.project. Overrides <c>TFS_URL</c>.
    /// </summary>
    [CommandOption("--url <URL>")]
    [Description(
        "Collection/organization base URL WITHOUT project name "
        + "(e.g. https://tfs.local/tfs/DefaultCollection/ or https://dev.azure.com/org/). "
        + "Pass project via --project, TFS_PROJECT, or defaults.project.")]
    public string? Server { get; set; }

    /// <summary>
    /// Gets or sets the authentication mode (<c>none</c>, <c>pat</c>, or <c>ntlm</c>); overrides <c>TFS_AUTH</c>.
    /// </summary>
    [CommandOption("--auth <MODE>")]
    [Description("Authentication mode: none, pat, or ntlm. Overrides TFS_AUTH.")]
    public string? Auth { get; set; }

    /// <summary>
    /// Gets or sets the API version; overrides <c>TFS_API_VERSION</c>. Defaults to <c>6.0</c>.
    /// </summary>
    [CommandOption("--api-version <VERSION>")]
    [Description("API version query value. Overrides TFS_API_VERSION; defaults to 6.0.")]
    public string? ApiVersion { get; set; }
}
