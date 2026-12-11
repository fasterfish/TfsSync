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
    private readonly IDeserializer _presetNameDeserializer;

    /// <summary>
    /// Initializes a new preset loader.
    /// </summary>
    public PresetLoader()
    {
        _deserializer = YamlDocumentSupport.CreateDeserializer();
        _presetNameDeserializer = YamlDocumentSupport.CreatePresetNameDeserializer();
    }

    /// <summary>
    /// Loads every preset document stored in <paramref name="path"/>.
    /// </summary>
    /// <param name="path">The path of a YAML preset file that may contain multiple <c>---</c> documents.</param>
    /// <returns>A successful result with the presets, or a failed result with parsing issues.</returns>
    public Result<IReadOnlyList<Preset>> LoadFile(string path)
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
            return Result.Fail<IReadOnlyList<Preset>>([CreateReadIssue(fullPath, exception.Message)]);
        }
        catch (UnauthorizedAccessException exception)
        {
            return Result.Fail<IReadOnlyList<Preset>>([CreateReadIssue(fullPath, exception.Message)]);
        }

        return Parse(yaml, fullPath);
    }

    /// <summary>
    /// Parses every preset document from YAML text, including documents separated by <c>---</c>.
    /// </summary>
    /// <param name="yaml">The YAML stream.</param>
    /// <param name="sourcePath">An optional source path used in issue locations.</param>
    /// <returns>A successful result with the presets, or a failed result with parsing issues.</returns>
    public Result<IReadOnlyList<Preset>> Parse(string yaml, string? sourcePath = null)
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
            return Result.Fail<IReadOnlyList<Preset>>(
                [YamlDocumentSupport.CreateParseIssue(normalizedSource, exception)]);
        }

        if (documents.Count == 0)
        {
            return Result.Fail<IReadOnlyList<Preset>>(
            [
                YamlDocumentSupport.CreateSchemaIssue(
                    ValidationCodes.InvalidSchema,
                    "The preset document is empty.",
                    normalizedSource),
            ]);
        }

        bool multipleDocuments = documents.Count > 1;
        List<ValidationIssue> issues = [];
        List<Preset> presets = new List<Preset>(documents.Count);
        foreach ((PresetYaml model, long line) in documents)
        {
            string? documentSource = multipleDocuments
                ? YamlDocumentSupport.FormatLocation(normalizedSource, line)
                : normalizedSource;
            Preset? preset = BuildDocument(model, documentSource, issues);
            if (preset is not null)
            {
                presets.Add(preset);
            }
        }

        if (issues.Count > 0)
        {
            return Result.Fail<IReadOnlyList<Preset>>(issues);
        }

        return Result.Ok<IReadOnlyList<Preset>>(presets);
    }

    private static Preset? BuildDocument(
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

        if (!YamlDocumentSupport.TryBuildTemplateBody(model, documentSource, issues, out TemplateBody? body))
        {
            return null;
        }

        if (issues.Count > issuesBefore || name is null)
        {
            return null;
        }

        return new Preset
        {
            Name = name,
            Presets = body.Presets,
            Type = body.Type,
            Title = body.Title,
            Description = body.Description,
            DescriptionFile = body.DescriptionFile,
            HtmlProfile = body.HtmlProfile,
            Attachments = body.Attachments,
            Fields = body.Fields,
            Links = body.Links,
            FieldAliases = body.FieldAliases,
            LinkAliases = body.LinkAliases,
            Inherit = body.Inherit,
            Reconcile = body.Reconcile,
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
    /// <remarks>
    /// This method is eager by design; callers that resolve a manifest should use
    /// <see cref="LoadForManifest"/> so only referenced preset files are loaded.
    /// </remarks>
    public Result<PresetCatalog> LoadDirectories(IEnumerable<string> directories)
    {
        ArgumentNullException.ThrowIfNull(directories);

        List<ValidationIssue> issues = [];
        List<string> resolvedDirectories = ResolveDirectories(directories, issues);
        List<Preset> presets = [];
        Dictionary<string, string> names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (string directory in resolvedDirectories)
        {
            foreach (string file in FindPresetFiles(directory, issues))
            {
                Result<IReadOnlyList<Preset>> result = LoadFile(file);
                if (result.IsFailure)
                {
                    issues.AddRange(result.Issues);
                    continue;
                }

                foreach (Preset preset in result.Value)
                {
                    MergePreset(preset, file, presets, names, issues);
                }
            }
        }

        if (issues.Count > 0)
        {
            return Result.Fail<PresetCatalog>(issues);
        }

        return Result.Ok(new PresetCatalog(presets));
    }

    /// <summary>
    /// Loads the preset directories declared by <paramref name="manifest"/> and merges the
    /// manifest's inline presets into the same catalog.
    /// </summary>
    /// <param name="manifest">The manifest whose preset paths and inline presets are loaded.</param>
    /// <returns>
    /// A successful result with the catalog, or a failed result describing missing directories,
    /// parsing errors, and duplicate preset names across files and inline presets.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="manifest"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// Only preset files that declare a name referenced by <see cref="ManifestDocument.Defaults"/>
    /// or a work item, plus the transitive presets those declarations reference, are loaded and
    /// validated. Unreferenced preset files are ignored even when they are malformed.
    /// </remarks>
    public Result<PresetCatalog> LoadForManifest(ManifestDocument manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);

        List<ValidationIssue> issues = [];
        List<Preset> presets = [];
        Dictionary<string, string> names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, Preset> inlinePresets = new Dictionary<string, Preset>(StringComparer.OrdinalIgnoreCase);

        for (int index = 0; index < manifest.InlinePresets.Count; index++)
        {
            Preset preset = manifest.InlinePresets[index];
            string source = YamlDocumentSupport.CombineLocation(manifest.SourcePath, $"inlinePresets[{index}]");
            inlinePresets.TryAdd(preset.Name, preset);
            MergePreset(preset, source, presets, names, issues);
        }

        List<string> directories = ResolveDirectories(manifest.PresetPaths, issues);
        HashSet<string> referenced = CollectReferencedPresetNames(manifest);
        if (referenced.Count > 0)
        {
            ResolveReferencedPresets(referenced, inlinePresets, directories, presets, names, issues);
        }

        if (issues.Count > 0)
        {
            return Result.Fail<PresetCatalog>(issues);
        }

        return Result.Ok(new PresetCatalog(presets));
    }

    private void ResolveReferencedPresets(
        HashSet<string> referenced,
        Dictionary<string, Preset> inlinePresets,
        List<string> directories,
        List<Preset> presets,
        Dictionary<string, string> names,
        List<ValidationIssue> issues)
    {
        Queue<string> pending = new Queue<string>(referenced);
        HashSet<string> processed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        HashSet<string> loadedFiles = new HashSet<string>(StringComparer.Ordinal);
        Dictionary<string, List<string>>? index = null;

        while (pending.Count > 0)
        {
            string presetName = pending.Dequeue();
            if (!processed.Add(presetName))
            {
                continue;
            }

            if (inlinePresets.TryGetValue(presetName, out Preset? inlinePreset))
            {
                EnqueueAll(pending, inlinePreset.Presets);
            }

            if (directories.Count == 0)
            {
                if (!inlinePresets.ContainsKey(presetName))
                {
                    issues.Add(CreateMissingPresetWithoutDirectoryIssue(presetName));
                }

                continue;
            }

            index ??= BuildFileIndex(directories);
            if (!index.TryGetValue(presetName, out List<string>? files))
            {
                continue;
            }

            foreach (string file in files)
            {
                if (!loadedFiles.Add(file))
                {
                    continue;
                }

                Result<IReadOnlyList<Preset>> result = LoadFile(file);
                if (result.IsFailure)
                {
                    issues.AddRange(result.Issues);
                    continue;
                }

                foreach (Preset preset in result.Value)
                {
                    MergePreset(preset, file, presets, names, issues);
                    EnqueueAll(pending, preset.Presets);
                }
            }
        }
    }

    private static void EnqueueAll(Queue<string> pending, IEnumerable<string> presetNames)
    {
        foreach (string name in presetNames)
        {
            pending.Enqueue(name);
        }
    }

    private static HashSet<string> CollectReferencedPresetNames(ManifestDocument manifest)
    {
        HashSet<string> referenced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string name in manifest.Defaults.Presets)
        {
            referenced.Add(name);
        }

        foreach (WorkItem item in manifest.Items)
        {
            foreach (string name in item.Presets)
            {
                referenced.Add(name);
            }
        }

        return referenced;
    }

    private Dictionary<string, List<string>> BuildFileIndex(IEnumerable<string> directories)
    {
        Dictionary<string, List<string>> index = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (string directory in directories)
        {
            foreach (string file in FindPresetFiles(directory, []))
            {
                foreach (string name in ReadPresetNames(file))
                {
                    if (!index.TryGetValue(name, out List<string>? files))
                    {
                        files = [];
                        index[name] = files;
                    }

                    if (!files.Contains(file, StringComparer.Ordinal))
                    {
                        files.Add(file);
                    }
                }
            }
        }

        return index;
    }

    private List<string> ReadPresetNames(string path)
    {
        string yaml;
        try
        {
            yaml = File.ReadAllText(path);
        }
        catch (IOException)
        {
            return [];
        }
        catch (UnauthorizedAccessException)
        {
            return [];
        }

        List<string> names = [];
        try
        {
            using StringReader reader = new(yaml);
            Parser parser = new(reader);
            parser.Consume<StreamStart>();
            while (parser.Accept<DocumentStart>(out _))
            {
                PresetNameProbe? probe = _presetNameDeserializer.Deserialize<PresetNameProbe>(parser);
                string? name = YamlDocumentSupport.NormalizeOptionalText(probe?.Name);
                if (name is not null)
                {
                    names.Add(name);
                }
            }

            parser.Consume<StreamEnd>();
        }
        catch (YamlException)
        {
            // A malformed file cannot declare a resolvable preset; skipping it keeps unreferenced
            // files from failing manifest loading. It is reported only if it becomes loadable.
            return [];
        }

        return names;
    }

    private static List<string> ResolveDirectories(IEnumerable<string> directories, List<ValidationIssue> issues)
    {
        List<string> result = [];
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

            result.Add(fullPath);
        }

        return result;
    }

    private static void MergePreset(
        Preset preset,
        string source,
        List<Preset> presets,
        Dictionary<string, string> names,
        List<ValidationIssue> issues)
    {
        if (names.TryAdd(preset.Name, source))
        {
            presets.Add(preset);
            return;
        }

        issues.Add(YamlDocumentSupport.CreateSchemaIssue(
            ValidationCodes.DuplicatePreset,
            $"Preset '{preset.Name}' is declared by both '{names[preset.Name]}' and '{source}'.",
            source));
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

    private static ValidationIssue CreateMissingPresetWithoutDirectoryIssue(string presetName) => new()
    {
        Severity = ValidationSeverity.Error,
        Code = ValidationCodes.MissingPreset,
        Message = $"Preset '{presetName}' cannot be resolved because no presets directory is configured. " +
            "Declare presetsPaths or define the preset under inlinePresets.",
        Location = presetName,
    };

    private static ValidationIssue CreateReadIssue(string path, string message) => new()
    {
        Severity = ValidationSeverity.Error,
        Code = ValidationCodes.InvalidYaml,
        Message = message,
        Location = path,
    };
}
