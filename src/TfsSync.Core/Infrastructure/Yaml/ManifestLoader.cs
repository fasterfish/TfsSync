using YamlDotNet.Core;
using YamlDotNet.Core.Events;
using YamlDotNet.Serialization;

namespace TfsSync.Core.Infrastructure.Yaml;

/// <summary>
/// Loads manifest documents from YAML files.
/// </summary>
public sealed class ManifestLoader
{
    private readonly IDeserializer _deserializer;

    /// <summary>
    /// Initializes a new manifest loader.
    /// </summary>
    public ManifestLoader()
    {
        _deserializer = YamlDocumentSupport.CreateDeserializer();
    }

    /// <summary>
    /// Loads the manifest stored in <paramref name="path"/>.
    /// </summary>
    /// <param name="path">The path of a YAML manifest file.</param>
    /// <returns>A successful result with the manifest, or a failed result with parsing issues.</returns>
    public Result<ManifestDocument> Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        string fullPath = Path.GetFullPath(path);
        string yaml;
        try
        {
            yaml = File.ReadAllText(fullPath);
        }
        catch (IOException exception)
        {
            return Result.Fail<ManifestDocument>([CreateReadIssue(fullPath, exception.Message)]);
        }
        catch (UnauthorizedAccessException exception)
        {
            return Result.Fail<ManifestDocument>([CreateReadIssue(fullPath, exception.Message)]);
        }

        return Parse(yaml, fullPath);
    }

    /// <summary>
    /// Parses a manifest from YAML text.
    /// </summary>
    /// <param name="yaml">The YAML document.</param>
    /// <param name="sourcePath">An optional source path used to resolve relative paths and issue locations.</param>
    /// <returns>A successful result with the manifest, or a failed result with parsing issues.</returns>
    public Result<ManifestDocument> Parse(string yaml, string? sourcePath = null)
    {
        ArgumentNullException.ThrowIfNull(yaml);

        string? normalizedSource = string.IsNullOrWhiteSpace(sourcePath) ? null : Path.GetFullPath(sourcePath);
        ManifestYaml? model;
        try
        {
            using StringReader reader = new(yaml);
            Parser parser = new(reader);
            parser.Consume<StreamStart>();
            model = parser.Accept<DocumentStart>(out _) ? _deserializer.Deserialize<ManifestYaml>(parser) : null;
            if (parser.Accept<DocumentStart>(out DocumentStart? secondDocument))
            {
                return Result.Fail<ManifestDocument>(
                [
                    YamlDocumentSupport.CreateSchemaIssue(
                        ValidationCodes.InvalidSchema,
                        "Manifest files must contain a single YAML document.",
                        YamlDocumentSupport.FormatLocation(normalizedSource, secondDocument.Start.Line)),
                ]);
            }

            parser.Consume<StreamEnd>();
        }
        catch (YamlException exception)
        {
            return Result.Fail<ManifestDocument>([YamlDocumentSupport.CreateParseIssue(normalizedSource, exception)]);
        }

        if (model is null)
        {
            return Result.Fail<ManifestDocument>(
            [
                YamlDocumentSupport.CreateSchemaIssue(
                    ValidationCodes.InvalidSchema,
                    "The manifest document is empty.",
                    normalizedSource),
            ]);
        }

        List<ValidationIssue> issues = [];
        string? version = ReadVersion(model.Version, normalizedSource, issues);

        IReadOnlyList<string> presetPaths = BuildPresetPaths(model, normalizedSource, issues);
        ManifestDefaults defaults = BuildDefaults(model.Defaults, normalizedSource, issues);

        string aliasesLocation = YamlDocumentSupport.CombineLocation(normalizedSource, "fieldAliases");
        YamlDocumentSupport.TryBuildFieldAliases(model.FieldAliases, aliasesLocation, issues, out FrozenDictionary<string, string> fieldAliases);

        string linkAliasesLocation = YamlDocumentSupport.CombineLocation(normalizedSource, "linkAliases");
        YamlDocumentSupport.TryBuildLinkAliases(model.LinkAliases, linkAliasesLocation, issues, out FrozenDictionary<string, string> linkAliases);

        List<WorkItemNode> items = new List<WorkItemNode>(model.Items?.Count ?? 0);
        if (model.Items is not null)
        {
            for (int index = 0; index < model.Items.Count; index++)
            {
                WorkItemNode? item = BuildNode(
                    model.Items[index],
                    YamlDocumentSupport.CombineLocation(normalizedSource, $"items[{index}]"),
                    issues);
                if (item is not null)
                {
                    items.Add(item);
                }
            }
        }

        if (issues.Count > 0)
        {
            return Result.Fail<ManifestDocument>(issues);
        }

        return Result.Ok(new ManifestDocument
        {
            Version = version!,
            PresetPaths = presetPaths,
            SourcePath = normalizedSource,
            Defaults = defaults,
            FieldAliases = fieldAliases,
            LinkAliases = linkAliases,
            Items = items,
        });
    }

    private static string? ReadVersion(object? raw, string? sourcePath, List<ValidationIssue> issues)
    {
        if (!YamlDocumentSupport.TryConvertScalar(raw, out string version) || version.Trim().Length == 0)
        {
            issues.Add(YamlDocumentSupport.CreateSchemaIssue(
                ValidationCodes.InvalidSchema,
                "The manifest must declare a non-empty version.",
                YamlDocumentSupport.CombineLocation(sourcePath, "version")));
            return null;
        }

        return version.Trim();
    }

    private static ManifestDefaults BuildDefaults(
        ManifestDefaultsYaml? model,
        string? sourcePath,
        List<ValidationIssue> issues)
    {
        if (model is null)
        {
            return new ManifestDefaults();
        }

        string defaultsLocation = YamlDocumentSupport.CombineLocation(sourcePath, "defaults");

        if (model.PatDeclared)
        {
            issues.Add(YamlDocumentSupport.CreateSchemaIssue(
                ValidationCodes.InvalidSchema,
                "Personal access tokens must not be stored in manifest defaults; use the TFS_PAT environment variable.",
                $"{defaultsLocation}.pat"));
        }

        bool writeBack = false;
        if (model.WriteBackDeclared && !TryConvertBoolean(model.WriteBack, out writeBack))
        {
            issues.Add(YamlDocumentSupport.CreateSchemaIssue(
                ValidationCodes.InvalidSchema,
                "defaults.writeBack must be a boolean (true or false).",
                $"{defaultsLocation}.writeBack"));
        }

        YamlDocumentSupport.TryNormalizePresets(
            model.Presets,
            $"{defaultsLocation}.presets",
            issues,
            out IReadOnlyList<string> presets);

        return new ManifestDefaults
        {
            Project = YamlDocumentSupport.NormalizeOptionalText(model.Project),
            Presets = presets,
            Type = YamlDocumentSupport.NormalizeOptionalText(model.Type),
            HtmlProfile = YamlDocumentSupport.NormalizeOptionalText(model.HtmlProfile),
            Url = YamlDocumentSupport.NormalizeOptionalText(model.Url),
            Auth = YamlDocumentSupport.NormalizeOptionalText(model.Auth),
            ApiVersion = YamlDocumentSupport.NormalizeOptionalText(model.ApiVersion),
            WriteBack = writeBack,
        };
    }

    private static bool TryConvertBoolean(object? raw, out bool value)
    {
        value = false;
        return YamlDocumentSupport.TryConvertScalar(raw, out string text) && bool.TryParse(text.Trim(), out value);
    }

    private static List<string> BuildPresetPaths(
        ManifestYaml model,
        string? sourcePath,
        List<ValidationIssue> issues)
    {
        List<object?> configured = [];
        if (model.PresetsPaths is not null)
        {
            configured.AddRange(model.PresetsPaths);
        }

        if (model.PresetPaths is not null)
        {
            configured.AddRange(model.PresetPaths);
        }

        string baseDirectory = sourcePath is null
            ? Directory.GetCurrentDirectory()
            : Path.GetDirectoryName(sourcePath) ?? Directory.GetCurrentDirectory();

        if (configured.Count == 0)
        {
            // The implicit ./presets directory is optional: a manifest that declares no preset
            // paths loads cleanly when the directory is absent. Only explicitly declared paths
            // are required, so MissingPresetDirectory points at a real user mistake.
            if (sourcePath is null)
            {
                return [];
            }

            string implicitDirectory = Path.Combine(baseDirectory, "presets");
            return Directory.Exists(implicitDirectory) ? [implicitDirectory] : [];
        }

        List<string> result = new List<string>(configured.Count);
        foreach (object? raw in configured)
        {
            if (!YamlDocumentSupport.TryConvertScalar(raw, out string path) || path.Trim().Length == 0)
            {
                issues.Add(YamlDocumentSupport.CreateSchemaIssue(
                    ValidationCodes.InvalidSchema,
                    "Preset paths must be non-empty strings.",
                    YamlDocumentSupport.CombineLocation(sourcePath, "presetsPaths")));
                continue;
            }

            result.Add(Path.GetFullPath(Path.Combine(baseDirectory, path.Trim())));
        }

        return result;
    }

    private static WorkItemNode? BuildNode(WorkItemYaml model, string location, List<ValidationIssue> issues)
    {
        int issuesBefore = issues.Count;

        string fieldsLocation = $"{location}.fields";
        YamlDocumentSupport.TryBuildFields(model.Fields, fieldsLocation, issues, out FrozenDictionary<string, string> fields);

        string tagsLocation = $"{location}.tags";
        YamlDocumentSupport.TryNormalizeTags(model.Tags, tagsLocation, issues, out IReadOnlyList<string> tags);

        string presetsLocation = $"{location}.presets";
        YamlDocumentSupport.TryNormalizePresets(model.Presets, presetsLocation, issues, out IReadOnlyList<string> presets);

        string linksLocation = $"{location}.links";
        YamlDocumentSupport.TryBuildLinks(model.Links, linksLocation, issues, out FrozenDictionary<string, IReadOnlyList<WorkItemLinkTarget>> links);

        if (issues.Count > issuesBefore)
        {
            return null;
        }

        return new WorkItemNode
        {
            Key = YamlDocumentSupport.NormalizeOptionalText(model.Key) ?? string.Empty,
            Id = model.Id,
            Presets = presets,
            WorkItemType = YamlDocumentSupport.NormalizeOptionalText(model.Type),
            Title = YamlDocumentSupport.NormalizeOptionalText(model.Title),
            DescriptionMarkdown = YamlDocumentSupport.NormalizeDescription(model.DescriptionMarkdown),
            DescriptionFile = YamlDocumentSupport.NormalizeOptionalText(model.DescriptionFile),
            Fields = fields,
            Tags = tags,
            HtmlProfile = YamlDocumentSupport.NormalizeOptionalText(model.HtmlProfile),
            Links = links,
            ParentKey = YamlDocumentSupport.NormalizeOptionalText(model.ParentKey),
            ParentId = model.ParentId,
        };
    }

    private static ValidationIssue CreateReadIssue(string path, string message) => new()
    {
        Severity = ValidationSeverity.Error,
        Code = ValidationCodes.InvalidYaml,
        Message = message,
        Location = path,
    };
}
