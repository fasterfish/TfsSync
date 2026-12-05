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
    /// Gets the manifest-wide field aliases that override preset aliases, mapping an alias to a TFS field reference name.
    /// </summary>
    public IReadOnlyDictionary<string, string> FieldAliases { get; init; } = FrozenDictionary<string, string>.Empty;

    /// <summary>
    /// Gets the manifest-wide link aliases that override preset aliases, mapping an alias to a TFS relation reference name.
    /// </summary>
    public IReadOnlyDictionary<string, string> LinkAliases { get; init; } = FrozenDictionary<string, string>.Empty;

    /// <summary>
    /// Gets the flat list of work items declared by the manifest.
    /// </summary>
    public IReadOnlyList<WorkItemNode> Items { get; init; } = [];
}
