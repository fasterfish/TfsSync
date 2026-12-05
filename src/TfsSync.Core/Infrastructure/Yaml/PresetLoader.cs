using TfsSync.Core.Application;
using YamlDotNet.Core;
using YamlDotNet.Serialization;

namespace TfsSync.Core.Infrastructure.Yaml;

/// <summary>
/// Loads preset documents from YAML files and directories.
/// </summary>
public sealed class PresetLoader
{
    private static readonly string[] Extensions = [".yaml", ".yml"];
    private readonly IDeserializer _deserializer;

    /// <summary>
    /// Initializes a new preset loader.
    /// </summary>
    public PresetLoader()
    {
        _deserializer = YamlDocumentSupport.CreateDeserializer();
    }

    /// <summary>
    /// Loads the preset stored in <paramref name="path"/>.
    /// </summary>
    /// <param name="path">The path of a YAML preset file.</param>
    /// <returns>A successful result with the preset, or a failed result with parsing issues.</returns>
    public Result<PresetDocument> LoadFile(string path)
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
            return Result.Fail<PresetDocument>([CreateReadIssue(fullPath, exception.Message)]);
        }
        catch (UnauthorizedAccessException exception)
        {
            return Result.Fail<PresetDocument>([CreateReadIssue(fullPath, exception.Message)]);
        }

        return Parse(yaml, fullPath);
    }

    /// <summary>
    /// Parses a preset from YAML text.
    /// </summary>
    /// <param name="yaml">The YAML document.</param>
    /// <param name="sourcePath">An optional source path used in issue locations.</param>
    /// <returns>A successful result with the preset, or a failed result with parsing issues.</returns>
    public Result<PresetDocument> Parse(string yaml, string? sourcePath = null)
    {
        ArgumentNullException.ThrowIfNull(yaml);

        string? normalizedSource = string.IsNullOrWhiteSpace(sourcePath) ? null : Path.GetFullPath(sourcePath);
        PresetYaml? model;
        try
        {
            model = _deserializer.Deserialize<PresetYaml>(yaml);
        }
        catch (YamlException exception)
        {
            return Result.Fail<PresetDocument>([YamlDocumentSupport.CreateParseIssue(normalizedSource, exception)]);
        }

        if (model is null)
        {
            return Result.Fail<PresetDocument>(
            [
                YamlDocumentSupport.CreateSchemaIssue(
                    ValidationCodes.InvalidSchema,
                    "The preset document is empty.",
                    normalizedSource),
            ]);
        }

        List<ValidationIssue> issues = new List<ValidationIssue>();
        string? name = YamlDocumentSupport.NormalizeOptionalText(model.Name);
        if (name is null)
        {
            issues.Add(YamlDocumentSupport.CreateSchemaIssue(
                ValidationCodes.InvalidSchema,
                "A preset must declare a non-empty name.",
                YamlDocumentSupport.CombineLocation(normalizedSource, "name")));
        }

        string extendsLocation = YamlDocumentSupport.CombineLocation(normalizedSource, "extends");
        YamlDocumentSupport.TryNormalizeExtends(model.Extends, extendsLocation, issues, out IReadOnlyList<string> extends);

        string tagsLocation = YamlDocumentSupport.CombineLocation(normalizedSource, "tags");
        YamlDocumentSupport.TryNormalizeTags(model.Tags, tagsLocation, issues, out IReadOnlyList<string> tags);

        string fieldsLocation = YamlDocumentSupport.CombineLocation(normalizedSource, "fields");
        YamlDocumentSupport.TryBuildFields(model.Fields, fieldsLocation, issues, out FrozenDictionary<string, string> fields);

        string aliasesLocation = YamlDocumentSupport.CombineLocation(normalizedSource, "fieldAliases");
        YamlDocumentSupport.TryBuildFieldAliases(model.FieldAliases, aliasesLocation, issues, out FrozenDictionary<string, string> fieldAliases);

        if (issues.Count > 0)
        {
            return Result.Fail<PresetDocument>(issues);
        }

        return Result.Ok(new PresetDocument
        {
            Name = name!,
            Extends = extends,
            WorkItemType = YamlDocumentSupport.NormalizeOptionalText(model.WorkItemType),
            HtmlProfile = YamlDocumentSupport.NormalizeOptionalText(model.HtmlProfile),
            Fields = fields,
            FieldAliases = fieldAliases,
            Tags = tags,
        });
    }

    /// <summary>
    /// Loads every <c>*.yaml</c> and <c>*.yml</c> file directly inside <paramref name="directories"/>.
    /// </summary>
    /// <param name="directories">The preset directories to scan.</param>
    /// <returns>
    /// A successful result with the catalog, or a failed result describing missing directories,
    /// parsing errors, and duplicate preset names.
    /// </returns>
    public Result<PresetCatalog> LoadDirectories(IEnumerable<string> directories)
    {
        ArgumentNullException.ThrowIfNull(directories);

        List<ValidationIssue> issues = new List<ValidationIssue>();
        List<PresetDocument> presets = new List<PresetDocument>();
        Dictionary<string, string> names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (string directory in directories)
        {
            if (string.IsNullOrWhiteSpace(directory))
            {
                issues.Add(YamlDocumentSupport.CreateSchemaIssue(
                    ValidationCodes.InvalidSchema,
                    "Preset directory paths must not be empty.",
                    "presetsPaths"));
                continue;
            }

            string fullPath = Path.GetFullPath(directory);
            if (!Directory.Exists(fullPath))
            {
                issues.Add(YamlDocumentSupport.CreateSchemaIssue(
                    ValidationCodes.MissingPresetDirectory,
                    $"Preset directory '{directory}' does not exist.",
                    fullPath));
                continue;
            }

            IReadOnlyList<string> files = FindPresetFiles(fullPath, issues);
            foreach (string file in files)
            {
                Result<PresetDocument> result = LoadFile(file);
                if (result.IsFailure)
                {
                    issues.AddRange(result.Issues);
                    continue;
                }

                PresetDocument preset = result.Value;
                if (names.TryAdd(preset.Name, file))
                {
                    presets.Add(preset);
                }
                else
                {
                    issues.Add(YamlDocumentSupport.CreateSchemaIssue(
                        ValidationCodes.DuplicatePreset,
                        $"Preset '{preset.Name}' is declared by both '{names[preset.Name]}' and '{file}'.",
                        file));
                }
            }
        }

        if (issues.Count > 0)
        {
            return Result.Fail<PresetCatalog>(issues);
        }

        return Result.Ok(new PresetCatalog(presets));
    }

    private static List<string> FindPresetFiles(string directory, List<ValidationIssue> issues)
    {
        try
        {
            return Directory
                .EnumerateFiles(directory, "*", SearchOption.TopDirectoryOnly)
                .Where(static file => Extensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase))
                .OrderBy(static file => file, StringComparer.Ordinal)
                .ToList();
        }
        catch (IOException exception)
        {
            issues.Add(CreateReadIssue(directory, exception.Message));
            return [];
        }
        catch (UnauthorizedAccessException exception)
        {
            issues.Add(CreateReadIssue(directory, exception.Message));
            return [];
        }
    }

    private static ValidationIssue CreateReadIssue(string path, string message) => new()
    {
        Severity = ValidationSeverity.Error,
        Code = ValidationCodes.InvalidYaml,
        Message = message,
        Location = path,
    };
}
