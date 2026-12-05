using TfsSync.Core.Application;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;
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
    /// Loads every preset document stored in <paramref name="path"/>.
    /// </summary>
    /// <param name="path">The path of a YAML preset file that may contain multiple <c>---</c> documents.</param>
    /// <returns>A successful result with the presets, or a failed result with parsing issues.</returns>
    public Result<IReadOnlyList<PresetDocument>> LoadFile(string path)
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
            return Result.Fail<IReadOnlyList<PresetDocument>>([CreateReadIssue(fullPath, exception.Message)]);
        }
        catch (UnauthorizedAccessException exception)
        {
            return Result.Fail<IReadOnlyList<PresetDocument>>([CreateReadIssue(fullPath, exception.Message)]);
        }

        return Parse(yaml, fullPath);
    }

    /// <summary>
    /// Parses every preset document from YAML text, including documents separated by <c>---</c>.
    /// </summary>
    /// <param name="yaml">The YAML stream.</param>
    /// <param name="sourcePath">An optional source path used in issue locations.</param>
    /// <returns>A successful result with the presets, or a failed result with parsing issues.</returns>
    public Result<IReadOnlyList<PresetDocument>> Parse(string yaml, string? sourcePath = null)
    {
        ArgumentNullException.ThrowIfNull(yaml);

        string? normalizedSource = string.IsNullOrWhiteSpace(sourcePath) ? null : Path.GetFullPath(sourcePath);
        List<(PresetYaml Model, long Line)> documents = [];
        try
        {
            using StringReader reader = new(yaml);
            Parser parser = new(reader);
            parser.Consume<StreamStart>();
            while (parser.Accept<DocumentStart>(out DocumentStart? documentStart))
            {
                PresetYaml? model = _deserializer.Deserialize<PresetYaml>(parser);
                if (model is not null)
                {
                    documents.Add((model, documentStart.Start.Line));
                }
            }

            parser.Consume<StreamEnd>();
        }
        catch (YamlException exception)
        {
            return Result.Fail<IReadOnlyList<PresetDocument>>(
                [YamlDocumentSupport.CreateParseIssue(normalizedSource, exception)]);
        }

        if (documents.Count == 0)
        {
            return Result.Fail<IReadOnlyList<PresetDocument>>(
            [
                YamlDocumentSupport.CreateSchemaIssue(
                    ValidationCodes.InvalidSchema,
                    "The preset document is empty.",
                    normalizedSource),
            ]);
        }

        bool multipleDocuments = documents.Count > 1;
        List<ValidationIssue> issues = [];
        List<PresetDocument> presets = new List<PresetDocument>(documents.Count);
        foreach ((PresetYaml model, long line) in documents)
        {
            string? documentSource = multipleDocuments
                ? YamlDocumentSupport.FormatLocation(normalizedSource, line)
                : normalizedSource;
            PresetDocument? preset = BuildDocument(model, documentSource, issues);
            if (preset is not null)
            {
                presets.Add(preset);
            }
        }

        if (issues.Count > 0)
        {
            return Result.Fail<IReadOnlyList<PresetDocument>>(issues);
        }

        return Result.Ok<IReadOnlyList<PresetDocument>>(presets);
    }

    private static PresetDocument? BuildDocument(
        PresetYaml model,
        string? documentSource,
        List<ValidationIssue> issues)
    {
        int issuesBefore = issues.Count;

        string? name = YamlDocumentSupport.NormalizeOptionalText(model.Name);
        if (name is null)
        {
            issues.Add(YamlDocumentSupport.CreateSchemaIssue(
                ValidationCodes.InvalidSchema,
                "A preset must declare a non-empty name.",
                YamlDocumentSupport.CombineLocation(documentSource, "name")));
        }

        string presetsLocation = YamlDocumentSupport.CombineLocation(documentSource, "presets");
        YamlDocumentSupport.TryNormalizePresets(model.Presets, presetsLocation, issues, out IReadOnlyList<string> presets);

        string tagsLocation = YamlDocumentSupport.CombineLocation(documentSource, "tags");
        YamlDocumentSupport.TryNormalizeTags(model.Tags, tagsLocation, issues, out IReadOnlyList<string> tags);

        string fieldsLocation = YamlDocumentSupport.CombineLocation(documentSource, "fields");
        YamlDocumentSupport.TryBuildFields(model.Fields, fieldsLocation, issues, out FrozenDictionary<string, string> fields);

        string aliasesLocation = YamlDocumentSupport.CombineLocation(documentSource, "fieldAliases");
        YamlDocumentSupport.TryBuildFieldAliases(model.FieldAliases, aliasesLocation, issues, out FrozenDictionary<string, string> fieldAliases);

        string linkAliasesLocation = YamlDocumentSupport.CombineLocation(documentSource, "linkAliases");
        YamlDocumentSupport.TryBuildLinkAliases(model.LinkAliases, linkAliasesLocation, issues, out FrozenDictionary<string, string> linkAliases);

        if (issues.Count > issuesBefore)
        {
            return null;
        }

        return new PresetDocument
        {
            Name = name!,
            Presets = presets,
            Type = YamlDocumentSupport.NormalizeOptionalText(model.Type),
            HtmlProfile = YamlDocumentSupport.NormalizeOptionalText(model.HtmlProfile),
            Fields = fields,
            FieldAliases = fieldAliases,
            LinkAliases = linkAliases,
            Tags = tags,
        };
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

        List<ValidationIssue> issues = [];
        List<PresetDocument> presets = [];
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
                Result<IReadOnlyList<PresetDocument>> result = LoadFile(file);
                if (result.IsFailure)
                {
                    issues.AddRange(result.Issues);
                    continue;
                }

                foreach (PresetDocument preset in result.Value)
                {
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
            return
            [
                .. Directory
                    .EnumerateFiles(directory, "*", SearchOption.TopDirectoryOnly)
                    .Where(static file =>
                        Extensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase))
                    .OrderBy(static file => file, StringComparer.Ordinal)
            ];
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
