using System.Globalization;

namespace TfsSync.Core.Application;

/// <summary>
/// Validates manifest structure and resolves work items against their presets.
/// </summary>
public static class ManifestValidator
{
    private static readonly FrozenDictionary<string, string> EmptyAliases = FrozenDictionary<string, string>.Empty;
    private static readonly FrozenDictionary<string, FieldValue> EmptyFields = FrozenDictionary<string, FieldValue>.Empty;
    private static readonly FrozenDictionary<string, LinkValue> EmptyLinks = FrozenDictionary<string, LinkValue>.Empty;

    /// <summary>
    /// Validates <paramref name="manifest"/> and resolves every work item using <paramref name="presets"/>.
    /// </summary>
    /// <param name="manifest">The manifest to validate.</param>
    /// <param name="presets">The resolver that flattens preset <c>presets</c> lists.</param>
    /// <param name="variableOverrides">
    /// Optional repeatable <c>--var key=value</c> overrides; they win over the manifest <c>vars</c>.
    /// </param>
    /// <returns>A report containing all issues and, when no errors occurred, the resolved items.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="manifest"/> or <paramref name="presets"/> is <see langword="null"/>.
    /// </exception>
    public static ValidationReport Validate(
        ManifestDocument manifest,
        PresetResolver presets,
        IReadOnlyDictionary<string, string>? variableOverrides = null)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(presets);

        List<ValidationIssue> issues = [];
        TemplateInterpolator.ValidateVariables(manifest.Vars, "vars", issues);
        TemplateInterpolator.ValidateVariables(variableOverrides, "--var", issues);
        IReadOnlyDictionary<string, string> variables = ManifestInterpolator.MergeVariables(
            manifest.Vars,
            variableOverrides);
        manifest = ManifestInterpolator.Interpolate(manifest, variables, issues);
        string? manifestDirectory = ResolveManifestDirectory(manifest);
        if (!string.Equals(manifest.Version, "1", StringComparison.Ordinal))
        {
            issues.Add(new ValidationIssue
            {
                Severity = ValidationSeverity.Warning,
                Code = ValidationCodes.UnsupportedVersion,
                Message = $"Manifest version '{manifest.Version}' is not the supported version '1'.",
                Location = "version",
            });
        }

        if (string.IsNullOrWhiteSpace(manifest.Tfs.Project))
        {
            issues.Add(new ValidationIssue
            {
                Severity = ValidationSeverity.Warning,
                Code = ValidationCodes.MissingProject,
                Message = "The manifest does not declare tfs.project; the project must be supplied by the command.",
                Location = "tfs.project",
            });
        }

        if (manifest.Items.Count == 0)
        {
            issues.Add(new ValidationIssue
            {
                Severity = ValidationSeverity.Warning,
                Code = ValidationCodes.EmptyManifest,
                Message = "The manifest does not declare any work items.",
                Location = "items",
            });
        }

        FieldAliasSupport.ReportReservedAliases("defaults", manifest.Defaults.FieldAliases, issues);
        LinkAliasSupport.ReportReservedAliases("defaults", manifest.Defaults.LinkAliases, issues);
        ValidateHtmlProfile(manifest.Defaults.HtmlProfile, "defaults.htmlProfile", issues);

        DefaultsContext defaults = ResolveDefaults(manifest, presets, variables, issues);
        Dictionary<string, string> declaredLocalIds = WorkItemIdValidator.CollectLocalIds(manifest, issues);

        HashSet<string> localIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        List<ResolvedWorkItem> resolved = new List<ResolvedWorkItem>(manifest.Items.Count);
        for (int index = 0; index < manifest.Items.Count; index++)
        {
            ResolvedWorkItem? item = ValidateItem(
                manifest,
                manifest.Items[index],
                $"items[{index}]",
                presets,
                variables,
                declaredLocalIds,
                localIds,
                defaults,
                manifestDirectory,
                issues);
            if (item is not null)
            {
                resolved.Add(item);
            }
        }

        WorkItemLinkValidator.ValidateParents(resolved, issues);

        bool hasErrors = issues.Exists(static issue => issue.Severity == ValidationSeverity.Error);
        return new ValidationReport(issues, hasErrors ? [] : resolved) { Tfs = manifest.Tfs };
    }

    private static DefaultsContext ResolveDefaults(
        ManifestDocument manifest,
        PresetResolver presets,
        IReadOnlyDictionary<string, string> variables,
        List<ValidationIssue> issues)
    {
        Preset? preset = null;
        if (manifest.Defaults.Presets.Count > 0)
        {
            Result<Preset> result = presets.Resolve(manifest.Defaults.Presets);
            if (result.IsSuccess)
            {
                preset = ManifestInterpolator.InterpolatePreset(result.Value, variables, issues);
            }
            else
            {
                foreach (ValidationIssue issue in result.Issues)
                {
                    issues.Add(issue with { Location = "defaults.presets" });
                }
            }
        }

        FrozenDictionary<string, string> aliases = FieldAliasSupport.MergeWithBuiltIns(
        [
            preset?.FieldAliases ?? EmptyAliases,
            manifest.Defaults.FieldAliases,
        ]);

        FrozenDictionary<string, string> linkAliases = LinkAliasSupport.MergeWithBuiltIns(
        [
            preset?.LinkAliases ?? EmptyAliases,
            manifest.Defaults.LinkAliases,
        ]);

        FieldAliasSupport.ReportCollisions("defaults", manifest.Defaults.Fields, aliases, issues);
        FieldAliasSupport.ReportReservedFields("defaults.fields", manifest.Defaults.Fields, issues);

        InheritPolicy defaultsInherit = PolicySupport.Normalize(
            manifest.Defaults.Inherit,
            aliases,
            linkAliases,
            "defaults.inherit",
            issues);

        ReconcilePolicy defaultsReconcile = PolicySupport.Normalize(
            manifest.Defaults.Reconcile,
            aliases,
            linkAliases,
            "defaults.reconcile",
            issues);

        if (preset is not null)
        {
            defaultsReconcile = ValueMerger.MergePolicies(defaultsReconcile, preset.Reconcile);
        }

        FrozenDictionary<string, FieldValue> normalizedFields =
            FieldAliasSupport.NormalizeFields(manifest.Defaults.Fields, aliases);
        FrozenDictionary<string, LinkValue> normalizedLinks =
            WorkItemLinkValidator.NormalizeLinks(manifest.Defaults.Links, linkAliases, "defaults", issues);

        return new DefaultsContext(
            preset,
            aliases,
            linkAliases,
            new FieldLayer(normalizedFields, defaultsInherit),
            new LinkLayer(normalizedLinks, defaultsInherit),
            defaultsInherit,
            defaultsReconcile);
    }

    private static ResolvedWorkItem? ValidateItem(
        ManifestDocument manifest,
        WorkItem node,
        string path,
        PresetResolver presets,
        IReadOnlyDictionary<string, string> variables,
        IReadOnlyDictionary<string, string> declaredLocalIds,
        HashSet<string> localIds,
        DefaultsContext defaults,
        string? manifestDirectory,
        List<ValidationIssue> issues)
    {
        if (node.Id.LocalId is { } localId && !localIds.Add(localId))
        {
            return null;
        }

        bool usesItemPresets = node.Presets.Count > 0;
        Preset? preset;
        FrozenDictionary<string, string> aliases;
        FrozenDictionary<string, string> linkAliases;

        if (usesItemPresets)
        {
            preset = ResolveItemPresets(node.Presets, $"{path}.presets", presets, variables, issues);
            aliases = FieldAliasSupport.MergeWithBuiltIns(
            [
                defaults.FieldAliases,
                preset?.FieldAliases ?? EmptyAliases,
                node.FieldAliases,
            ]);
            linkAliases = LinkAliasSupport.MergeWithBuiltIns(
            [
                defaults.LinkAliases,
                preset?.LinkAliases ?? EmptyAliases,
                node.LinkAliases,
            ]);
        }
        else
        {
            preset = defaults.Preset;
            aliases = FieldAliasSupport.MergeWithBuiltIns(
            [
                defaults.FieldAliases,
                node.FieldAliases,
            ]);
            linkAliases = LinkAliasSupport.MergeWithBuiltIns(
            [
                defaults.LinkAliases,
                node.LinkAliases,
            ]);
        }

        string? workItemType = usesItemPresets
            ? node.Type ?? preset?.Type ?? manifest.Defaults.Type
            : node.Type ?? manifest.Defaults.Type ?? preset?.Type;

        string? title = usesItemPresets
            ? node.Title ?? preset?.Title ?? manifest.Defaults.Title
            : node.Title ?? manifest.Defaults.Title ?? preset?.Title;

        string? description = usesItemPresets
            ? node.Description ?? preset?.Description ?? manifest.Defaults.Description
            : node.Description ?? manifest.Defaults.Description ?? preset?.Description;

        string? descriptionFile = usesItemPresets
            ? node.DescriptionFile ?? preset?.DescriptionFile ?? manifest.Defaults.DescriptionFile
            : node.DescriptionFile ?? manifest.Defaults.DescriptionFile ?? preset?.DescriptionFile;

        string? htmlProfile = usesItemPresets
            ? node.HtmlProfile ?? preset?.HtmlProfile ?? manifest.Defaults.HtmlProfile
            : node.HtmlProfile ?? manifest.Defaults.HtmlProfile ?? preset?.HtmlProfile;

        ValidateHtmlProfile(node.HtmlProfile, $"{path}.htmlProfile", issues);

        bool creates = node.Id.TfsId is null;

        if (creates && string.IsNullOrWhiteSpace(workItemType))
        {
            issues.Add(new ValidationIssue
            {
                Severity = ValidationSeverity.Error,
                Code = ValidationCodes.MissingRequiredValue,
                Message = $"Work item '{Describe(node.Id, path)}' must declare a type or use a preset or default that declares one.",
                Location = $"{path}.type",
            });
        }

        if (creates && string.IsNullOrWhiteSpace(title))
        {
            issues.Add(new ValidationIssue
            {
                Severity = ValidationSeverity.Error,
                Code = ValidationCodes.MissingRequiredValue,
                Message = $"Work item '{Describe(node.Id, path)}' must declare a title when it is created.",
                Location = $"{path}.title",
            });
        }

        string? resolvedDescriptionFile = null;
        string? descriptionFileContent = null;
        if (!string.IsNullOrWhiteSpace(descriptionFile))
        {
            resolvedDescriptionFile = ResolveDescriptionFile(manifest, descriptionFile);
            if (!File.Exists(resolvedDescriptionFile))
            {
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Error,
                    Code = ValidationCodes.MissingDescriptionFile,
                    Message = $"Description file '{descriptionFile}' does not exist.",
                    Location = $"{path}.descriptionFile",
                });
            }
            else
            {
                descriptionFileContent = ReadDescriptionFile(
                    resolvedDescriptionFile,
                    descriptionFile,
                    $"{path}.descriptionFile",
                    variables,
                    issues);
            }
        }

        if (description is not null && descriptionFile is not null)
        {
            issues.Add(new ValidationIssue
            {
                Severity = ValidationSeverity.Error,
                Code = ValidationCodes.DescriptionConflict,
                Message = $"Work item '{Describe(node.Id, path)}' declares both description and descriptionFile; choose one.",
                Location = path,
            });
        }

        FieldAliasSupport.ReportCollisions(path, node.Fields, aliases, issues);
        FieldAliasSupport.ReportReservedFields($"{path}.fields", node.Fields, issues);
        FieldAliasSupport.ReportReservedAliases(path, node.FieldAliases, issues);
        LinkAliasSupport.ReportReservedAliases(path, node.LinkAliases, issues);

        InheritPolicy itemInherit = PolicySupport.Normalize(
            node.Inherit,
            aliases,
            linkAliases,
            $"{path}.inherit",
            issues);
        ReconcilePolicy itemReconcile = PolicySupport.Normalize(
            node.Reconcile,
            aliases,
            linkAliases,
            $"{path}.reconcile",
            issues);

        InheritPolicy effectiveItemInherit = ValueMerger.MergePolicies(itemInherit, defaults.Inherit);
        ReconcilePolicy effectiveReconcile = usesItemPresets
            ? ValueMerger.MergePolicies(
                itemReconcile,
                ValueMerger.MergePolicies(preset?.Reconcile ?? new ReconcilePolicy(), defaults.Reconcile))
            : ValueMerger.MergePolicies(itemReconcile, defaults.Reconcile);

        FrozenDictionary<string, FieldValue> normalizedItemFields =
            FieldAliasSupport.NormalizeFields(node.Fields, aliases);
        FrozenDictionary<string, LinkValue> normalizedItemLinks =
            WorkItemLinkValidator.NormalizeLinks(node.Links, linkAliases, path, issues);

        FrozenDictionary<string, FieldValue> normalizedPresetFields =
            FieldAliasSupport.NormalizeFields(preset?.Fields ?? EmptyFields, aliases);

        FrozenDictionary<string, FieldValue> fields = usesItemPresets
            ? ValueMerger.MergeFields(
            [
                defaults.Fields,
                new FieldLayer(normalizedPresetFields, new InheritPolicy()),
                new FieldLayer(normalizedItemFields, effectiveItemInherit),
            ])
            : ValueMerger.MergeFields(
            [
                new FieldLayer(normalizedPresetFields, new InheritPolicy()),
                defaults.Fields,
                new FieldLayer(normalizedItemFields, effectiveItemInherit),
            ]);

        FrozenDictionary<string, LinkValue> links = usesItemPresets
            ? ValueMerger.MergeLinks(
            [
                defaults.Links,
                new LinkLayer(preset?.Links ?? EmptyLinks, new InheritPolicy()),
                new LinkLayer(normalizedItemLinks, effectiveItemInherit),
            ])
            : ValueMerger.MergeLinks(
            [
                new LinkLayer(preset?.Links ?? EmptyLinks, new InheritPolicy()),
                defaults.Links,
                new LinkLayer(normalizedItemLinks, effectiveItemInherit),
            ]);

        IReadOnlyList<string> tags = ExtractTags(fields);
        IReadOnlyDictionary<string, string> scalarFields = ExtractScalarFields(fields, $"{path}.fields", issues);

        IReadOnlyList<WorkItemAttachment> attachments = usesItemPresets
            ? AttachmentMerge.Merge(
            [
                defaults.Preset?.Attachments ?? [],
                manifest.Defaults.Attachments,
                preset?.Attachments ?? [],
                node.Attachments,
            ])
            : AttachmentMerge.Merge(
            [
                defaults.Preset?.Attachments ?? [],
                manifest.Defaults.Attachments,
                node.Attachments,
            ]);

        (LinkTarget? parent, bool clearsParent, List<WorkItemLink> resolvedLinks) = WorkItemLinkValidator.ResolveLinks(
            links,
            node.Id,
            declaredLocalIds,
            path,
            issues);

        WorkItemSpec spec = new WorkItemSpec
        {
            WorkItemType = workItemType,
            Title = title,
            Description = description,
            DescriptionFile = resolvedDescriptionFile,
            DescriptionFileContent = descriptionFileContent,
            HtmlProfile = htmlProfile,
            Attachments = attachments,
            Fields = scalarFields,
            Tags = tags,
        };

        ManifestAttachmentValidator.Validate(path, spec, manifestDirectory, issues);

        return new ResolvedWorkItem
        {
            Id = node.Id,
            Project = manifest.Tfs.Project,
            Spec = spec,
            Links = resolvedLinks,
            Parent = parent,
            ClearsParent = clearsParent,
            DeclaresTags = fields.ContainsKey(WorkItemFields.Tags),
            DeclaredLinkTypes = links.Keys
                .Where(static key => !string.Equals(key, LinkAliasSupport.ParentKey, StringComparison.OrdinalIgnoreCase))
                .ToFrozenSet(StringComparer.OrdinalIgnoreCase),
            Reconcile = effectiveReconcile,
        };
    }

    private static Preset? ResolveItemPresets(
        IReadOnlyList<string> presetNames,
        string location,
        PresetResolver presets,
        IReadOnlyDictionary<string, string> variables,
        List<ValidationIssue> issues)
    {
        Result<Preset> result = presets.Resolve(presetNames);
        if (result.IsSuccess)
        {
            return ManifestInterpolator.InterpolatePreset(result.Value, variables, issues);
        }

        foreach (ValidationIssue issue in result.Issues)
        {
            issues.Add(issue with { Location = location });
        }

        return null;
    }

    private static List<string> ExtractTags(FrozenDictionary<string, FieldValue> fields)
    {
        if (!fields.TryGetValue(WorkItemFields.Tags, out FieldValue? tags))
        {
            return [];
        }

        List<string> result = [];
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string value in tags.ToCollection())
        {
            string normalized = value.Trim();
            if (normalized.Length > 0 && seen.Add(normalized))
            {
                result.Add(normalized);
            }
        }

        return result;
    }

    private static FrozenDictionary<string, string> ExtractScalarFields(
        FrozenDictionary<string, FieldValue> fields,
        string location,
        List<ValidationIssue> issues)
    {
        Dictionary<string, string> result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, FieldValue> pair in fields)
        {
            if (FieldAliasSupport.IsCollectionField(pair.Key))
            {
                continue;
            }

            if (pair.Value.IsList)
            {
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Error,
                    Code = ValidationCodes.InvalidSchema,
                    Message = $"Field '{pair.Key}' must have a scalar value; only System.Tags accepts a list.",
                    Location = $"{location}.{pair.Key}",
                });
                continue;
            }

            result[pair.Key] = pair.Value.Scalar ?? string.Empty;
        }

        return result.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    private static void ValidateHtmlProfile(string? profile, string location, List<ValidationIssue> issues)
    {
        if (string.IsNullOrWhiteSpace(profile) || HtmlStyleProfileParser.TryParse(profile, out _))
        {
            return;
        }

        issues.Add(new ValidationIssue
        {
            Severity = ValidationSeverity.Error,
            Code = ValidationCodes.InvalidSchema,
            Message = $"htmlProfile '{profile}' is not a supported profile; use 'plain', 'default', or 'inline-styled'.",
            Location = location,
        });
    }

    private static string Describe(WorkItemId id, string path) =>
        id.LocalId ?? (id.TfsId is { } tfsId ? $"#{tfsId.ToString(CultureInfo.InvariantCulture)}" : path);

    private sealed record DefaultsContext(
        Preset? Preset,
        FrozenDictionary<string, string> FieldAliases,
        FrozenDictionary<string, string> LinkAliases,
        FieldLayer Fields,
        LinkLayer Links,
        InheritPolicy Inherit,
        ReconcilePolicy Reconcile);

    private static string ResolveDescriptionFile(ManifestDocument manifest, string descriptionFile)
    {
        string baseDirectory = manifest.SourcePath is null
            ? Directory.GetCurrentDirectory()
            : Path.GetDirectoryName(manifest.SourcePath) ?? Directory.GetCurrentDirectory();
        return Path.GetFullPath(Path.Combine(baseDirectory, descriptionFile));
    }

    private static string? ReadDescriptionFile(
        string path,
        string descriptionFile,
        string location,
        IReadOnlyDictionary<string, string> variables,
        List<ValidationIssue> issues)
    {
        string content;
        try
        {
            content = File.ReadAllText(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            issues.Add(new ValidationIssue
            {
                Severity = ValidationSeverity.Error,
                Code = ValidationCodes.DescriptionFileUnreadable,
                Message = $"Description file '{descriptionFile}' could not be read.",
                Location = location,
            });
            return null;
        }

        return TemplateInterpolator.Interpolate(content, variables, location, issues);
    }

    private static string? ResolveManifestDirectory(ManifestDocument manifest)
    {
        if (string.IsNullOrWhiteSpace(manifest.SourcePath))
        {
            return null;
        }

        string fullPath = Path.GetFullPath(manifest.SourcePath);
        return Path.GetDirectoryName(fullPath);
    }
}
