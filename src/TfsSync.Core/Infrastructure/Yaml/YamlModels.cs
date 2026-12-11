using YamlDotNet.Serialization;

namespace TfsSync.Core.Infrastructure.Yaml;

/// <summary>
/// The raw YAML shape shared by presets, inline presets, manifest defaults, and work items.
/// </summary>
internal class WorkItemTemplateYaml
{
    private object? _legacyTags;
    private object? _legacyAssignedTo;
    private object? _legacyAreaPath;
    private object? _legacyIterationPath;
    private object? _legacyState;
    private object? _legacyDescriptionMarkdown;

    [YamlMember(Alias = "presets")]
    public object? Presets { get; set; }

    [YamlMember(Alias = "type")]
    public string? Type { get; set; }

    [YamlMember(Alias = "title")]
    public string? Title { get; set; }

    [YamlMember(Alias = "description")]
    public string? Description { get; set; }

    [YamlMember(Alias = "descriptionFile")]
    public string? DescriptionFile { get; set; }

    [YamlMember(Alias = "htmlProfile")]
    public string? HtmlProfile { get; set; }

    [YamlMember(Alias = "attachments")]
    public object? Attachments { get; set; }

    [YamlMember(Alias = "fields")]
    public Dictionary<string, object?>? Fields { get; set; }

    [YamlMember(Alias = "links")]
    public WorkItemLinksYaml? Links { get; set; }

    [YamlMember(Alias = "fieldAliases")]
    public Dictionary<string, object?>? FieldAliases { get; set; }

    [YamlMember(Alias = "linkAliases")]
    public Dictionary<string, object?>? LinkAliases { get; set; }

    [YamlMember(Alias = "inherit")]
    public PolicyYaml? Inherit { get; set; }

    [YamlMember(Alias = "reconcile")]
    public PolicyYaml? Reconcile { get; set; }

    public object? Tags
    {
        get => _legacyTags;
        set
        {
            _legacyTags = value;
            TagsDeclared = true;
        }
    }

    public object? AssignedTo
    {
        get => _legacyAssignedTo;
        set
        {
            _legacyAssignedTo = value;
            AssignedToDeclared = true;
        }
    }

    public object? AreaPath
    {
        get => _legacyAreaPath;
        set
        {
            _legacyAreaPath = value;
            AreaPathDeclared = true;
        }
    }

    public object? IterationPath
    {
        get => _legacyIterationPath;
        set
        {
            _legacyIterationPath = value;
            IterationPathDeclared = true;
        }
    }

    public object? State
    {
        get => _legacyState;
        set
        {
            _legacyState = value;
            StateDeclared = true;
        }
    }

    public object? DescriptionMarkdown
    {
        get => _legacyDescriptionMarkdown;
        set
        {
            _legacyDescriptionMarkdown = value;
            DescriptionMarkdownDeclared = true;
        }
    }

    [YamlIgnore]
    public bool TagsDeclared { get; private set; }

    [YamlIgnore]
    public bool AssignedToDeclared { get; private set; }

    [YamlIgnore]
    public bool AreaPathDeclared { get; private set; }

    [YamlIgnore]
    public bool IterationPathDeclared { get; private set; }

    [YamlIgnore]
    public bool StateDeclared { get; private set; }

    [YamlIgnore]
    public bool DescriptionMarkdownDeclared { get; private set; }
}

internal sealed class PresetYaml : WorkItemTemplateYaml
{
    [YamlMember(Alias = "name")]
    public string? Name { get; set; }
}

internal sealed class PresetNameProbe
{
    [YamlMember(Alias = "name")]
    public string? Name { get; set; }
}

internal sealed class ManifestYaml
{
    private object? _writeBack;

    [YamlMember(Alias = "version")]
    public object? Version { get; set; }

    [YamlMember(Alias = "presetsPaths")]
    public List<object?>? PresetsPaths { get; set; }

    [YamlMember(Alias = "presetPaths")]
    public List<object?>? PresetPaths { get; set; }

    [YamlMember(Alias = "tfs")]
    public TfsSettingsYaml? Tfs { get; set; }

    [YamlMember(Alias = "defaults")]
    public ManifestDefaultsYaml? Defaults { get; set; }

    [YamlMember(Alias = "vars")]
    public Dictionary<string, object?>? Vars { get; set; }

    [YamlMember(Alias = "writeBack")]
    public object? WriteBack
    {
        get => _writeBack;
        set
        {
            _writeBack = value;
            WriteBackDeclared = true;
        }
    }

    [YamlIgnore]
    public bool WriteBackDeclared { get; private set; }

    [YamlMember(Alias = "inlinePresets")]
    public List<PresetYaml>? InlinePresets { get; set; }

    [YamlMember(Alias = "items")]
    public List<WorkItemYaml>? Items { get; set; }
}

internal sealed class TfsSettingsYaml
{
    private object? _pat;

    [YamlMember(Alias = "url")]
    public string? Url { get; set; }

    [YamlMember(Alias = "auth")]
    public string? Auth { get; set; }

    [YamlMember(Alias = "apiVersion")]
    public string? ApiVersion { get; set; }

    [YamlMember(Alias = "project")]
    public string? Project { get; set; }

    [YamlMember(Alias = "pat")]
    public object? Pat
    {
        get => _pat;
        set
        {
            _pat = value;
            PatDeclared = true;
        }
    }

    [YamlIgnore]
    public bool PatDeclared { get; private set; }
}

internal sealed class ManifestDefaultsYaml : WorkItemTemplateYaml
{
}

/// <summary>
/// Represents an <c>inherit</c> or <c>reconcile</c> policy mapping.
/// </summary>
internal sealed class PolicyYaml
{
    [YamlMember(Alias = "fields")]
    public Dictionary<string, object?>? Fields { get; set; }

    [YamlMember(Alias = "links")]
    public Dictionary<string, object?>? Links { get; set; }
}

/// <summary>
/// Holds the normalized values shared by presets, inline presets, manifest defaults, and work items.
/// </summary>
internal sealed record TemplateBody
{
    /// <summary>
    /// Gets the normalized preset names referenced by the body.
    /// </summary>
    public IReadOnlyList<string> Presets { get; init; } = [];

    /// <summary>
    /// Gets the normalized work item type.
    /// </summary>
    public string? Type { get; init; }

    /// <summary>
    /// Gets the normalized work item title.
    /// </summary>
    public string? Title { get; init; }

    /// <summary>
    /// Gets the normalized inline description.
    /// </summary>
    public string? Description { get; init; }

    /// <summary>
    /// Gets the normalized description file path.
    /// </summary>
    public string? DescriptionFile { get; init; }

    /// <summary>
    /// Gets the normalized HTML rendering profile.
    /// </summary>
    public string? HtmlProfile { get; init; }

    /// <summary>
    /// Gets the normalized attachments.
    /// </summary>
    public IReadOnlyList<WorkItemAttachment> Attachments { get; init; } = [];

    /// <summary>
    /// Gets the normalized field values.
    /// </summary>
    public FrozenDictionary<string, FieldValue> Fields { get; init; } = FrozenDictionary<string, FieldValue>.Empty;

    /// <summary>
    /// Gets the normalized links.
    /// </summary>
    public FrozenDictionary<string, LinkValue> Links { get; init; } = FrozenDictionary<string, LinkValue>.Empty;

    /// <summary>
    /// Gets the normalized field aliases.
    /// </summary>
    public FrozenDictionary<string, string> FieldAliases { get; init; } = FrozenDictionary<string, string>.Empty;

    /// <summary>
    /// Gets the normalized link aliases.
    /// </summary>
    public FrozenDictionary<string, string> LinkAliases { get; init; } = FrozenDictionary<string, string>.Empty;

    /// <summary>
    /// Gets the normalized local composition policy.
    /// </summary>
    public InheritPolicy Inherit { get; init; } = new();

    /// <summary>
    /// Gets the normalized server reconciliation policy.
    /// </summary>
    public ReconcilePolicy Reconcile { get; init; } = new();
}

internal sealed class WorkItemYaml : WorkItemTemplateYaml
{
    private object? _legacyKey;
    private object? _legacyParent;
    private object? _legacyParentId;
    private object? _legacyInline;

    [YamlMember(Alias = "id")]
    public WorkItemIdYaml? Id { get; set; }

    public object? Key
    {
        get => _legacyKey;
        set
        {
            _legacyKey = value;
            KeyDeclared = true;
        }
    }

    public object? Parent
    {
        get => _legacyParent;
        set
        {
            _legacyParent = value;
            ParentDeclared = true;
        }
    }

    public object? ParentId
    {
        get => _legacyParentId;
        set
        {
            _legacyParentId = value;
            ParentIdDeclared = true;
        }
    }

    public object? Inline
    {
        get => _legacyInline;
        set
        {
            _legacyInline = value;
            InlineDeclared = true;
        }
    }

    [YamlIgnore]
    public bool KeyDeclared { get; private set; }

    [YamlIgnore]
    public bool ParentDeclared { get; private set; }

    [YamlIgnore]
    public bool ParentIdDeclared { get; private set; }

    [YamlIgnore]
    public bool InlineDeclared { get; private set; }
}

/// <summary>
/// Represents a raw <c>links</c> mapping from link type to its declared targets.
/// </summary>
internal sealed class WorkItemLinksYaml : Dictionary<string, LinkValueYaml>
{
}

/// <summary>
/// Represents one raw link value before the declaration shape and target identifiers are resolved.
/// </summary>
internal sealed class LinkValueYaml
{
    /// <summary>
    /// Gets a value indicating whether the value was a YAML sequence.
    /// </summary>
    public bool IsSequence { get; init; }

    /// <summary>
    /// Gets the scalar target; <see langword="null"/> represents an explicit YAML <c>null</c>.
    /// </summary>
    public LinkTargetYaml? Target { get; init; }

    /// <summary>
    /// Gets the targets of a sequence declaration.
    /// </summary>
    public IReadOnlyList<LinkTargetYaml> Targets { get; init; } = [];

    /// <summary>
    /// Gets a value indicating whether the value was empty or malformed.
    /// </summary>
    public bool IsInvalid { get; init; }
}

/// <summary>
/// Represents one raw link target before the local id and external identifier are distinguished.
/// </summary>
internal sealed record LinkTargetYaml
{
    /// <summary>
    /// Gets the local manifest id of the target item.
    /// </summary>
    public string? LocalId { get; init; }

    /// <summary>
    /// Gets the external work item identifier of the target.
    /// </summary>
    public int? Id { get; init; }

    /// <summary>
    /// Gets the optional relation comment.
    /// </summary>
    public string? Comment { get; init; }
}

/// <summary>
/// Represents a raw <c>id</c> value before an integer is distinguished from a string.
/// </summary>
internal sealed class WorkItemIdYaml
{
    /// <summary>
    /// Gets the unquoted integer TFS work item identifier.
    /// </summary>
    public int? TfsId { get; init; }

    /// <summary>
    /// Gets the string local manifest identifier.
    /// </summary>
    public string? LocalId { get; init; }

    /// <summary>
    /// Gets a value indicating whether the value was not a scalar.
    /// </summary>
    public bool IsInvalid { get; init; }
}
