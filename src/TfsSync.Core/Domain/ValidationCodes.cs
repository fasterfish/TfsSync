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

    /// <summary>A work item declares both <c>description</c> and <c>descriptionFile</c>.</summary>
    public const string DescriptionConflict = "TFSSYNC1004";

    /// <summary>A description file exists but cannot be read.</summary>
    public const string DescriptionFileUnreadable = "TFSSYNC1005";

    /// <summary>A work item references a preset that is not defined.</summary>
    public const string MissingPreset = "TFSSYNC1006";

    /// <summary>Preset inheritance contains a cycle.</summary>
    public const string PresetCycle = "TFSSYNC1007";

    /// <summary>Two preset files declare the same preset name.</summary>
    public const string DuplicatePreset = "TFSSYNC1008";

    /// <summary>Two work items declare the same local <c>id</c>.</summary>
    public const string DuplicateWorkItemKey = "TFSSYNC1009";

    /// <summary>A required value is missing or invalid.</summary>
    public const string MissingRequiredValue = "TFSSYNC1010";

    /// <summary>A work item declares both <c>parent</c> and <c>parentId</c>.</summary>
    /// <remarks>Retired in v0.8; legacy parent properties are rejected with <see cref="InvalidSchema"/>.</remarks>
    public const string ParentConflict = "TFSSYNC1011";

    /// <summary>A work item declares a <c>parentId</c> that is not a positive integer.</summary>
    /// <remarks>Retired in v0.8; legacy parent properties are rejected with <see cref="InvalidSchema"/>.</remarks>
    public const string InvalidParentId = "TFSSYNC1012";

    /// <summary>A work item references a <c>links.parent</c> local id that is not declared in <c>items</c>.</summary>
    public const string UnknownParent = "TFSSYNC1013";

    /// <summary>The parent references of a manifest contain a self-reference or a cycle.</summary>
    public const string ParentCycle = "TFSSYNC1014";

    /// <summary>A field alias targets a reserved top-level field.</summary>
    public const string ReservedFieldAlias = "TFSSYNC1015";

    /// <summary>A fields block declares both a field alias and its target reference name.</summary>
    public const string FieldAliasCollision = "TFSSYNC1016";

    /// <summary>A fields block declares <c>System.Title</c> or <c>System.Description</c>, which conflict with <c>title</c> / <c>description</c>.</summary>
    public const string ReservedField = "TFSSYNC1017";

    /// <summary>A <c>links</c> block or <c>linkAliases</c> map uses the reserved <c>parent</c> link type.</summary>
    /// <remarks>Retired in v0.8; <c>links.parent</c> is supported and alias conflicts are reported with <see cref="InvalidSchema"/>.</remarks>
    public const string ReservedLinkType = "TFSSYNC1018";

    /// <summary>A <c>links</c> target declares a numeric work item identifier that is not positive.</summary>
    public const string InvalidLinkTargetId = "TFSSYNC1019";

    /// <summary>A <c>links</c> target references a local id that is not declared in <c>items</c>.</summary>
    public const string UnknownLinkTarget = "TFSSYNC1020";

    /// <summary>A work item links to itself by local id or external identifier.</summary>
    public const string SelfLink = "TFSSYNC1021";

    /// <summary>A link type is not a built-in alias, a declared alias, or a reference name containing <c>.</c>.</summary>
    public const string UnknownLinkType = "TFSSYNC1022";

    /// <summary>A <c>links</c> block declares both an alias and its target reference name.</summary>
    public const string LinkAliasCollision = "TFSSYNC1023";

    /// <summary>An <c>id</c> is a quoted numeric string, so it is ambiguous between a TFS id and a local id.</summary>
    public const string AmbiguousNumericId = "TFSSYNC1024";

    /// <summary>The scalar <c>links.parent</c> link declares a sequence of targets.</summary>
    public const string ParentLinkSequence = "TFSSYNC1025";

    /// <summary>An <c>inherit</c> or <c>reconcile</c> policy targets a scalar field or the scalar <c>parent</c> link.</summary>
    public const string PolicyOnScalar = "TFSSYNC1026";

    /// <summary>A declared attachment or local Markdown image file is missing or cannot be read.</summary>
    public const string AttachmentFileNotFound = "TFSSYNC1027";

    /// <summary>An attachment path is absolute, uses a <c>file:</c> URI, or escapes the manifest directory.</summary>
    public const string AttachmentPathOutOfBounds = "TFSSYNC1028";

    /// <summary>A <c>{{name}}</c> placeholder references a variable that is not declared in <c>vars</c> or <c>--var</c>.</summary>
    public const string UndefinedVariable = "TFSSYNC1029";

    /// <summary>A variable name, <c>vars</c> entry, placeholder, or <c>--var</c> argument is malformed.</summary>
    public const string InvalidVariable = "TFSSYNC1030";

    /// <summary>The manifest declares an unsupported schema version.</summary>
    public const string UnsupportedVersion = "TFSSYNC2000";

    /// <summary>The manifest does not declare a default project.</summary>
    public const string MissingProject = "TFSSYNC2001";

    /// <summary>The manifest does not declare any work items.</summary>
    public const string EmptyManifest = "TFSSYNC2002";
}
