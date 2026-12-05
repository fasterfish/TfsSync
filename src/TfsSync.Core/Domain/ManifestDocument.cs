namespace TfsSync.Core.Domain;

/// <summary>
/// Represents a parsed manifest document and its work item tree.
/// </summary>
public sealed record ManifestDocument
{
    /// <summary>
    /// Gets the manifest schema version.
    /// </summary>
    public required string Version { get; init; }

    /// <summary>
    /// Gets the directories that contain preset files.
    /// </summary>
    /// <remarks>
    /// Paths are normalized to absolute paths relative to <see cref="SourcePath"/> when the
    /// document is produced by the manifest loader.
    /// </remarks>
    public IReadOnlyList<string> PresetPaths { get; init; } = [];

    /// <summary>
    /// Gets the absolute path of the manifest file, or <see langword="null"/> for in-memory documents.
    /// </summary>
    public string? SourcePath { get; init; }

    /// <summary>
    /// Gets the manifest-wide defaults.
    /// </summary>
    public ManifestDefaults Defaults { get; init; } = new();

    /// <summary>
    /// Gets the connection and project settings declared under <c>tfs</c>.
    /// </summary>
    public TfsSettings Tfs { get; init; } = new();

    /// <summary>
    /// Gets a value indicating whether created work item identifiers are written back into the
    /// manifest after a successful <c>apply</c>.
    /// </summary>
    public bool WriteBack { get; init; }

    /// <summary>
    /// Gets the presets declared inline in the manifest, available to items and defaults by name.
    /// </summary>
    public IReadOnlyList<PresetDocument> InlinePresets { get; init; } = [];

    /// <summary>
    /// Gets the flat list of work items declared by the manifest.
    /// </summary>
    public IReadOnlyList<WorkItemNode> Items { get; init; } = [];
}
