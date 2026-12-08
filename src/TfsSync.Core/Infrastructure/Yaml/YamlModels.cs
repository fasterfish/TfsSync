using YamlDotNet.Serialization;

namespace TfsSync.Core.Infrastructure.Yaml;

internal interface IPresetBodyYaml
{
    object? Presets { get; }

    string? Type { get; }

    string? HtmlProfile { get; }

    Dictionary<string, object?>? Fields { get; }

    Dictionary<string, object?>? FieldAliases { get; }

    Dictionary<string, object?>? LinkAliases { get; }

    object? Tags { get; }
}

internal sealed class PresetYaml : IPresetBodyYaml
{
    [YamlMember(Alias = "name")]
    public string? Name { get; set; }

    [YamlMember(Alias = "presets")]
    public object? Presets { get; set; }

    [YamlMember(Alias = "type")]
    public string? Type { get; set; }

    [YamlMember(Alias = "htmlProfile")]
    public string? HtmlProfile { get; set; }

    [YamlMember(Alias = "fields")]
    public Dictionary<string, object?>? Fields { get; set; }

    [YamlMember(Alias = "fieldAliases")]
    public Dictionary<string, object?>? FieldAliases { get; set; }

    [YamlMember(Alias = "linkAliases")]
    public Dictionary<string, object?>? LinkAliases { get; set; }

    [YamlMember(Alias = "tags")]
    public object? Tags { get; set; }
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

internal sealed class ManifestDefaultsYaml : IPresetBodyYaml
{
    [YamlMember(Alias = "presets")]
    public object? Presets { get; set; }

    [YamlMember(Alias = "type")]
    public string? Type { get; set; }

    [YamlMember(Alias = "htmlProfile")]
    public string? HtmlProfile { get; set; }

    [YamlMember(Alias = "fields")]
    public Dictionary<string, object?>? Fields { get; set; }

    [YamlMember(Alias = "fieldAliases")]
    public Dictionary<string, object?>? FieldAliases { get; set; }

    [YamlMember(Alias = "linkAliases")]
    public Dictionary<string, object?>? LinkAliases { get; set; }

    [YamlMember(Alias = "tags")]
    public object? Tags { get; set; }
}

/// <summary>
/// Holds the normalized values shared by presets, inline presets, and manifest defaults.
/// </summary>
internal sealed record PresetBody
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
    /// Gets the normalized HTML rendering profile.
    /// </summary>
    public string? HtmlProfile { get; init; }

    /// <summary>
    /// Gets the normalized field values.
    /// </summary>
    public FrozenDictionary<string, string> Fields { get; init; } = FrozenDictionary<string, string>.Empty;

    /// <summary>
    /// Gets the normalized field aliases.
    /// </summary>
    public FrozenDictionary<string, string> FieldAliases { get; init; } = FrozenDictionary<string, string>.Empty;

    /// <summary>
    /// Gets the normalized link aliases.
    /// </summary>
    public FrozenDictionary<string, string> LinkAliases { get; init; } = FrozenDictionary<string, string>.Empty;

    /// <summary>
    /// Gets the normalized tags.
    /// </summary>
    public IReadOnlyList<string> Tags { get; init; } = [];
}

internal sealed class WorkItemYaml
{
    [YamlMember(Alias = "key")]
    public string? Key { get; set; }

    [YamlMember(Alias = "id")]
    public int? Id { get; set; }

    [YamlMember(Alias = "presets")]
    public object? Presets { get; set; }

    [YamlMember(Alias = "type")]
    public string? Type { get; set; }

    [YamlMember(Alias = "title")]
    public string? Title { get; set; }

    [YamlMember(Alias = "descriptionMarkdown")]
    public string? DescriptionMarkdown { get; set; }

    [YamlMember(Alias = "descriptionFile")]
    public string? DescriptionFile { get; set; }

    [YamlMember(Alias = "fields")]
    public Dictionary<string, object?>? Fields { get; set; }

    [YamlMember(Alias = "tags")]
    public object? Tags { get; set; }

    [YamlMember(Alias = "htmlProfile")]
    public string? HtmlProfile { get; set; }

    [YamlMember(Alias = "parent")]
    public string? ParentKey { get; set; }

    [YamlMember(Alias = "parentId")]
    public int? ParentId { get; set; }

    [YamlMember(Alias = "links")]
    public WorkItemLinksYaml? Links { get; set; }
}

/// <summary>
/// Represents a raw <c>links</c> mapping from link type to its declared targets.
/// </summary>
internal sealed class WorkItemLinksYaml : Dictionary<string, List<WorkItemLinkTargetYaml>>
{
}

/// <summary>
/// Represents one raw link target before the manifest key and external identifier are distinguished.
/// </summary>
internal sealed class WorkItemLinkTargetYaml
{
    /// <summary>
    /// Gets the manifest key of the target item.
    /// </summary>
    public string? Key { get; init; }

    /// <summary>
    /// Gets the external work item identifier of the target.
    /// </summary>
    public int? Id { get; init; }

    /// <summary>
    /// Gets a value indicating whether the YAML value was empty or not a scalar.
    /// </summary>
    public bool IsInvalid { get; init; }
}
