namespace TfsSync.Core.Domain;

/// <summary>
/// Declares a file that is uploaded to TFS and attached to a work item.
/// </summary>
public sealed record WorkItemAttachment
{
    /// <summary>
    /// Gets the manifest-relative or absolute path of the file to upload.
    /// </summary>
    public required string Path { get; init; }

    /// <summary>
    /// Gets the optional attachment file name shown in the TFS web UI.
    /// </summary>
    public string? Name { get; init; }

    /// <summary>
    /// Gets the optional attachment comment.
    /// </summary>
    public string? Comment { get; init; }

    /// <summary>
    /// Gets the file name used for upload, falling back to the file name of <see cref="Path"/>.
    /// </summary>
    public string EffectiveFileName => !string.IsNullOrWhiteSpace(Name)
        ? Name.Trim()
        : System.IO.Path.GetFileName(Path.Replace('\\', '/').Trim());
}
