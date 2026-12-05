namespace TfsSync.Core.Domain;

/// <summary>
/// Stable machine-readable codes used by validation issues.
/// </summary>
public static class ValidationCodes
{
    /// <summary>YAML cannot be parsed or contains duplicate mapping keys.</summary>
    public const string InvalidYaml = "TFSSYNC1000";

    /// <summary>The document does not match the supported manifest or preset schema.</summary>
    public const string InvalidSchema = "TFSSYNC1001";

    /// <summary>A referenced preset directory does not exist.</summary>
    public const string MissingPresetDirectory = "TFSSYNC1002";

    /// <summary>A referenced description file does not exist.</summary>
    public const string MissingDescriptionFile = "TFSSYNC1003";

    /// <summary>A work item declares both <c>descriptionMarkdown</c> and <c>descriptionFile</c>.</summary>
    public const string DescriptionConflict = "TFSSYNC1004";

    /// <summary>A description file exists but cannot be read.</summary>
    public const string DescriptionFileUnreadable = "TFSSYNC1005";

    /// <summary>A work item references a preset that is not defined.</summary>
    public const string MissingPreset = "TFSSYNC1006";

    /// <summary>Preset inheritance contains a cycle.</summary>
    public const string PresetCycle = "TFSSYNC1007";

    /// <summary>Two preset files declare the same preset name.</summary>
    public const string DuplicatePreset = "TFSSYNC1008";

    /// <summary>Two work items declare the same key.</summary>
    public const string DuplicateWorkItemKey = "TFSSYNC1009";

    /// <summary>A required value is missing or invalid.</summary>
    public const string MissingRequiredValue = "TFSSYNC1010";

    /// <summary>A work item declares both <c>parent</c> and <c>parentId</c>.</summary>
    public const string ParentConflict = "TFSSYNC1011";

    /// <summary>A work item declares a <c>parentId</c> that is not a positive integer.</summary>
    public const string InvalidParentId = "TFSSYNC1012";

    /// <summary>A work item references a <c>parent</c> key that is not declared in <c>items</c>.</summary>
    public const string UnknownParent = "TFSSYNC1013";

    /// <summary>The parent references of a manifest contain a self-reference or a cycle.</summary>
    public const string ParentCycle = "TFSSYNC1014";

    /// <summary>A field alias targets a reserved top-level field.</summary>
    public const string ReservedFieldAlias = "TFSSYNC1015";

    /// <summary>A fields block declares both a field alias and its target reference name.</summary>
    public const string FieldAliasCollision = "TFSSYNC1016";

    /// <summary>A fields block declares a reserved top-level field such as <c>System.Title</c>.</summary>
    public const string ReservedField = "TFSSYNC1017";

    /// <summary>The manifest declares an unsupported schema version.</summary>
    public const string UnsupportedVersion = "TFSSYNC2000";

    /// <summary>The manifest does not declare a default project.</summary>
    public const string MissingProject = "TFSSYNC2001";

    /// <summary>The manifest does not declare any work items.</summary>
    public const string EmptyManifest = "TFSSYNC2002";
}
