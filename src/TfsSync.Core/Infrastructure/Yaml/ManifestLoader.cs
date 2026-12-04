using YamlDotNet.Core;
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
            model = _deserializer.Deserialize<ManifestYaml>(yaml);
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

        var issues = new List<ValidationIssue>();
        string? version = ReadVersion(model.Version, normalizedSource, issues);

        IReadOnlyList<string> presetPaths = BuildPresetPaths(model, normalizedSource, issues);
        var items = new List<WorkItemNode>(model.Items?.Count ?? 0);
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
            Defaults = new ManifestDefaults
            {
                Project = YamlDocumentSupport.NormalizeOptionalText(model.Defaults?.Project),
                HtmlProfile = YamlDocumentSupport.NormalizeOptionalText(model.Defaults?.HtmlProfile),
            },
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

    private static List<string> BuildPresetPaths(
        ManifestYaml model,
        string? sourcePath,
        List<ValidationIssue> issues)
    {
        var configured = new List<object?>();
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

        var result = new List<string>(configured.Count);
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
        YamlDocumentSupport.TryBuildFields(model.Fields, fieldsLocation, issues, out var fields);

        string tagsLocation = $"{location}.tags";
        YamlDocumentSupport.TryNormalizeTags(model.Tags, tagsLocation, issues, out IReadOnlyList<string> tags);

        var children = new List<WorkItemNode>(model.Children?.Count ?? 0);
        if (model.Children is not null)
        {
            for (int index = 0; index < model.Children.Count; index++)
            {
                WorkItemNode? child = BuildNode(model.Children[index], $"{location}.children[{index}]", issues);
                if (child is not null)
                {
                    children.Add(child);
                }
            }
        }

        if (issues.Count > issuesBefore)
        {
            return null;
        }

        return new WorkItemNode
        {
            Key = YamlDocumentSupport.NormalizeOptionalText(model.Key) ?? string.Empty,
            Id = model.Id,
            Preset = YamlDocumentSupport.NormalizeOptionalText(model.Preset),
            WorkItemType = YamlDocumentSupport.NormalizeOptionalText(model.Type),
            Title = YamlDocumentSupport.NormalizeOptionalText(model.Title),
            DescriptionMarkdown = YamlDocumentSupport.NormalizeDescription(model.DescriptionMarkdown),
            DescriptionFile = YamlDocumentSupport.NormalizeOptionalText(model.DescriptionFile),
            Fields = fields,
            Tags = tags,
            Children = children,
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
