using YamlDotNet.Serialization;

namespace TfsSync.Core.Infrastructure.Yaml;

internal sealed class PresetYaml
{
    [YamlMember(Alias = "name")]
    public string? Name { get; set; }

    [YamlMember(Alias = "extends")]
    public object? Extends { get; set; }

    [YamlMember(Alias = "workItemType")]
    public string? WorkItemType { get; set; }

    [YamlMember(Alias = "htmlProfile")]
    public string? HtmlProfile { get; set; }

    [YamlMember(Alias = "fields")]
    public Dictionary<string, object?>? Fields { get; set; }

    [YamlMember(Alias = "fieldAliases")]
    public Dictionary<string, object?>? FieldAliases { get; set; }

    [YamlMember(Alias = "tags")]
    public object? Tags { get; set; }
}

internal sealed class ManifestYaml
{
    [YamlMember(Alias = "version")]
    public object? Version { get; set; }

    [YamlMember(Alias = "presetsPaths")]
    public List<object?>? PresetsPaths { get; set; }

    [YamlMember(Alias = "presetPaths")]
    public List<object?>? PresetPaths { get; set; }

    [YamlMember(Alias = "defaults")]
    public ManifestDefaultsYaml? Defaults { get; set; }

    [YamlMember(Alias = "fieldAliases")]
    public Dictionary<string, object?>? FieldAliases { get; set; }

    [YamlMember(Alias = "items")]
    public List<WorkItemYaml>? Items { get; set; }
}

internal sealed class ManifestDefaultsYaml
{
    [YamlMember(Alias = "project")]
    public string? Project { get; set; }

    [YamlMember(Alias = "htmlProfile")]
    public string? HtmlProfile { get; set; }
}

internal sealed class WorkItemYaml
{
    [YamlMember(Alias = "key")]
    public string? Key { get; set; }

    [YamlMember(Alias = "id")]
    public int? Id { get; set; }

    [YamlMember(Alias = "preset")]
    public string? Preset { get; set; }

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

    [YamlMember(Alias = "parent")]
    public string? ParentKey { get; set; }

    [YamlMember(Alias = "parentId")]
    public int? ParentId { get; set; }
}
