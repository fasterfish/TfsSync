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
        TfsSettings tfs = BuildTfsSettings(model.Tfs, normalizedSource, issues);
        ManifestDefaults defaults = BuildDefaults(model.Defaults, normalizedSource, issues);
        bool writeBack = ReadWriteBack(model, normalizedSource, issues);
        IReadOnlyList<PresetDocument> inlinePresets = BuildInlinePresets(
            model.InlinePresets,
            normalizedSource,
            issues);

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
            Tfs = tfs,
            WriteBack = writeBack,
            InlinePresets = inlinePresets,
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

    private static TfsSettings BuildTfsSettings(
        TfsSettingsYaml? model,
        string? sourcePath,
        List<ValidationIssue> issues)
    {
        if (model is null)
        {
            return new TfsSettings();
        }

        string location = YamlDocumentSupport.CombineLocation(sourcePath, "tfs");
        if (model.PatDeclared)
        {
            issues.Add(YamlDocumentSupport.CreateSchemaIssue(
                ValidationCodes.InvalidSchema,
                "Personal access tokens must not be stored in manifests; use the TFS_PAT environment variable.",
                $"{location}.pat"));
        }

        return new TfsSettings
        {
            Url = YamlDocumentSupport.NormalizeOptionalText(model.Url),
            Auth = YamlDocumentSupport.NormalizeOptionalText(model.Auth),
            ApiVersion = YamlDocumentSupport.NormalizeOptionalText(model.ApiVersion),
            Project = YamlDocumentSupport.NormalizeOptionalText(model.Project),
        };
    }

    private static bool ReadWriteBack(
        ManifestYaml model,
        string? sourcePath,
        List<ValidationIssue> issues)
    {
        if (!model.WriteBackDeclared)
        {
            return false;
        }

        if (TryConvertBoolean(model.WriteBack, out bool value))
        {
            return value;
        }

        issues.Add(YamlDocumentSupport.CreateSchemaIssue(
            ValidationCodes.InvalidSchema,
            "writeBack must be a boolean (true or false).",
            YamlDocumentSupport.CombineLocation(sourcePath, "writeBack")));
        return false;
    }

    private static List<PresetDocument> BuildInlinePresets(
        List<PresetYaml>? models,
        string? sourcePath,
        List<ValidationIssue> issues)
    {
        List<PresetDocument> presets = new(models?.Count ?? 0);
        if (models is null)
        {
            return presets;
        }

        for (int index = 0; index < models.Count; index++)
        {
            string location = YamlDocumentSupport.CombineLocation(sourcePath, $"inlinePresets[{index}]");
            PresetYaml? model = models[index];
            if (model is null)
            {
                issues.Add(YamlDocumentSupport.CreateSchemaIssue(
                    ValidationCodes.InvalidSchema,
                    "An inline preset must declare a non-empty name.",
                    $"{location}.name"));
                continue;
            }

            string? name = YamlDocumentSupport.NormalizeOptionalText(model.Name);
            if (name is null)
            {
                issues.Add(YamlDocumentSupport.CreateSchemaIssue(
                    ValidationCodes.InvalidSchema,
                    "An inline preset must declare a non-empty name.",
                    $"{location}.name"));
                continue;
            }

            if (!YamlDocumentSupport.TryBuildPresetBody(model, location, issues, out PresetBody? body))
            {
                continue;
            }

            presets.Add(new PresetDocument
            {
                Name = name,
                Presets = body.Presets,
                Type = body.Type,
                HtmlProfile = body.HtmlProfile,
                Fields = body.Fields,
                FieldAliases = body.FieldAliases,
                LinkAliases = body.LinkAliases,
                Tags = body.Tags,
            });
        }

        return presets;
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
        if (!YamlDocumentSupport.TryBuildPresetBody(model, defaultsLocation, issues, out PresetBody? body))
        {
            return new ManifestDefaults();
        }

        return new ManifestDefaults
        {
            Presets = body.Presets,
            Type = body.Type,
            HtmlProfile = body.HtmlProfile,
            Fields = body.Fields,
            FieldAliases = body.FieldAliases,
            LinkAliases = body.LinkAliases,
            Tags = body.Tags,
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
