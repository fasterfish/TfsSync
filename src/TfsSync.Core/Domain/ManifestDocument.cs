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
    public WorkItemTemplate Defaults { get; init; } = new();

    /// <summary>
    /// Gets the string variables declared under <c>vars</c>, available to <c>{{name}}</c> placeholders.
    /// </summary>
    /// <remarks>
    /// Keys are matched ordinally. Repeatable <c>--var key=value</c> command-line overrides take
    /// precedence over these defaults when the manifest is validated.
    /// </remarks>
    public IReadOnlyDictionary<string, string> Vars { get; init; } = FrozenDictionary<string, string>.Empty;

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
    public IReadOnlyList<Preset> InlinePresets { get; init; } = [];

    /// <summary>
    /// Gets the flat list of work items declared by the manifest.
    /// </summary>
    public IReadOnlyList<WorkItem> Items { get; init; } = [];
}
