using System.Globalization;

namespace TfsSync.Core.Application;

/// <summary>
/// Validates manifest structure and resolves work items against their presets.
/// </summary>
public static class ManifestValidator
{
    private const int Visiting = 1;
    private const int Visited = 2;

    private static readonly FrozenDictionary<string, string> EmptyFields = FrozenDictionary<string, string>.Empty;
    private static readonly FrozenDictionary<string, string> EmptyAliases = FrozenDictionary<string, string>.Empty;

    /// <summary>
    /// Validates <paramref name="manifest"/> and resolves every work item using <paramref name="presets"/>.
    /// </summary>
    /// <param name="manifest">The manifest to validate.</param>
    /// <param name="presets">The resolver that flattens preset <c>presets</c> lists.</param>
    /// <returns>A report containing all issues and, when no errors occurred, the resolved items.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="manifest"/> or <paramref name="presets"/> is <see langword="null"/>.
    /// </exception>
    public static ValidationReport Validate(ManifestDocument manifest, PresetResolver presets)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(presets);

        List<ValidationIssue> issues = [];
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

        DefaultsContext defaults = ResolveDefaults(manifest, presets, issues);

        Dictionary<string, string> declaredKeys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (WorkItemNode node in manifest.Items)
        {
            if (!string.IsNullOrWhiteSpace(node.Key))
            {
                declaredKeys.TryAdd(node.Key, node.Key);
            }
        }

        HashSet<string> keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        List<ResolvedWorkItem> resolved = new List<ResolvedWorkItem>(manifest.Items.Count);
        for (int index = 0; index < manifest.Items.Count; index++)
        {
            ResolvedWorkItem? item = ValidateItem(
                manifest,
                manifest.Items[index],
                $"items[{index}]",
                presets,
                declaredKeys,
                keys,
                defaults,
                issues);
            if (item is not null)
            {
                resolved.Add(item);
            }
        }

        ValidateParents(manifest, issues);

        bool hasErrors = issues.Exists(static issue => issue.Severity == ValidationSeverity.Error);
        return new ValidationReport(issues, hasErrors ? [] : resolved);
    }

    private static DefaultsContext ResolveDefaults(
        ManifestDocument manifest,
        PresetResolver presets,
        List<ValidationIssue> issues)
    {
        PresetDocument? preset = null;
        if (manifest.Defaults.Presets.Count > 0)
        {
            Result<PresetDocument> result = presets.Resolve(manifest.Defaults.Presets);
            if (result.IsSuccess)
            {
                preset = result.Value;
            }
            else
            {
                foreach (ValidationIssue issue in result.Issues)
                {
                    issues.Add(issue with { Location = "defaults.presets" });
                }
            }
        }

        FrozenDictionary<string, string> aliases = FieldAliasSupport.Merge(
        [
            preset?.FieldAliases ?? EmptyAliases,
            manifest.Defaults.FieldAliases,
        ]);

        FieldAliasSupport.ReportCollisions("defaults", manifest.Defaults.Fields, aliases, issues);
        FieldAliasSupport.ReportReservedFields("defaults.fields", manifest.Defaults.Fields, issues);

        return new DefaultsContext(
            preset,
            aliases,
            LinkAliasSupport.MergeWithBuiltIns(
            [
                preset?.LinkAliases ?? EmptyAliases,
                manifest.Defaults.LinkAliases,
            ]),
            FieldAliasSupport.NormalizeFields(manifest.Defaults.Fields, aliases));
    }

    private static ResolvedWorkItem? ValidateItem(
        ManifestDocument manifest,
        WorkItemNode node,
        string path,
        PresetResolver presets,
        IReadOnlyDictionary<string, string> declaredKeys,
        HashSet<string> keys,
        DefaultsContext defaults,
        List<ValidationIssue> issues)
    {
        if (string.IsNullOrWhiteSpace(node.Key))
        {
            issues.Add(new ValidationIssue
            {
                Severity = ValidationSeverity.Error,
                Code = ValidationCodes.MissingRequiredValue,
                Message = "Every work item must declare a non-empty key.",
                Location = path,
            });
            return null;
        }

        if (!keys.Add(node.Key))
        {
            issues.Add(new ValidationIssue
            {
                Severity = ValidationSeverity.Error,
                Code = ValidationCodes.DuplicateWorkItemKey,
                Message = $"Work item key '{node.Key}' is declared more than once.",
                Location = $"{path}.key",
            });
            return null;
        }

        bool usesItemPresets = node.Presets.Count > 0;
        PresetDocument? preset;
        FrozenDictionary<string, string> aliases;
        FrozenDictionary<string, string> linkAliases;

        if (usesItemPresets)
        {
            preset = ResolveItemPresets(node.Presets, $"{path}.presets", presets, issues);
            aliases = FieldAliasSupport.Merge(
            [
                preset?.FieldAliases ?? EmptyAliases,
                manifest.Defaults.FieldAliases,
            ]);
            linkAliases = LinkAliasSupport.MergeWithBuiltIns(
            [
                preset?.LinkAliases ?? EmptyAliases,
                manifest.Defaults.LinkAliases,
            ]);
        }
        else
        {
            preset = defaults.Preset;
            aliases = defaults.FieldAliases;
            linkAliases = defaults.LinkAliases;
        }

        if (node.Id is <= 0)
        {
            issues.Add(new ValidationIssue
            {
                Severity = ValidationSeverity.Error,
                Code = ValidationCodes.MissingRequiredValue,
                Message = $"Work item '{node.Key}' declares an invalid id '{node.Id}'.",
                Location = $"{path}.id",
            });
        }

        string? workItemType = usesItemPresets
            ? node.WorkItemType ?? preset?.Type ?? manifest.Defaults.Type
            : node.WorkItemType ?? manifest.Defaults.Type ?? preset?.Type;

        if (node.Id is null && string.IsNullOrWhiteSpace(workItemType))
        {
            issues.Add(new ValidationIssue
            {
                Severity = ValidationSeverity.Error,
                Code = ValidationCodes.MissingRequiredValue,
                Message = $"Work item '{node.Key}' must declare a type or use a preset or default that declares one.",
                Location = $"{path}.type",
            });
        }

        if (node.Id is null && string.IsNullOrWhiteSpace(node.Title))
        {
            issues.Add(new ValidationIssue
            {
                Severity = ValidationSeverity.Error,
                Code = ValidationCodes.MissingRequiredValue,
                Message = $"Work item '{node.Key}' must declare a title when it is created.",
                Location = $"{path}.title",
            });
        }

        string? descriptionFile = null;
        if (!string.IsNullOrWhiteSpace(node.DescriptionFile))
        {
            descriptionFile = ResolveDescriptionFile(manifest, node.DescriptionFile);
            if (!File.Exists(descriptionFile))
            {
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Error,
                    Code = ValidationCodes.MissingDescriptionFile,
                    Message = $"Description file '{node.DescriptionFile}' does not exist.",
                    Location = $"{path}.descriptionFile",
                });
            }
        }

        if (node.HasConflictingDescriptionSources)
        {
            issues.Add(new ValidationIssue
            {
                Severity = ValidationSeverity.Error,
                Code = ValidationCodes.DescriptionConflict,
                Message = $"Work item '{node.Key}' declares both descriptionMarkdown and descriptionFile; choose one.",
                Location = path,
            });
        }

        FieldAliasSupport.ReportCollisions(path, node.Fields, aliases, issues);
        FieldAliasSupport.ReportReservedFields($"{path}.fields", node.Fields, issues);

        List<WorkItemLink> links = ValidateLinks(node, path, linkAliases, declaredKeys, issues);

        FrozenDictionary<string, string> normalizedItemFields = FieldAliasSupport.NormalizeFields(node.Fields, aliases);
        IReadOnlyDictionary<string, string> presetFields = preset?.Fields ?? EmptyFields;
        FrozenDictionary<string, string> normalizedPresetFields = FieldAliasSupport.NormalizeFields(presetFields, aliases);
        FrozenDictionary<string, string> fields = usesItemPresets
            ? ValueMerger.MergeFields([defaults.Fields, normalizedPresetFields, normalizedItemFields])
            : ValueMerger.MergeFields([normalizedPresetFields, defaults.Fields, normalizedItemFields]);

        IReadOnlyList<string> tags = usesItemPresets
            ? ValueMerger.MergeTags([manifest.Defaults.Tags, preset?.Tags ?? [], node.Tags])
            : ValueMerger.MergeTags([preset?.Tags ?? [], manifest.Defaults.Tags, node.Tags]);

        string? htmlProfile = usesItemPresets
            ? node.HtmlProfile ?? preset?.HtmlProfile ?? manifest.Defaults.HtmlProfile
            : node.HtmlProfile ?? manifest.Defaults.HtmlProfile ?? preset?.HtmlProfile;

        WorkItemSpec spec = new WorkItemSpec
        {
            WorkItemType = workItemType,
            Title = node.Title,
            DescriptionMarkdown = node.DescriptionMarkdown,
            DescriptionFile = descriptionFile,
            HtmlProfile = htmlProfile,
            Fields = fields,
            Tags = tags,
        };

        return new ResolvedWorkItem
        {
            Key = node.Key,
            Project = manifest.Tfs.Project,
            Id = node.Id,
            Spec = spec,
            Links = links,
            ParentKey = Normalize(node.ParentKey),
            ParentId = node.ParentId,
        };
    }

    private static PresetDocument? ResolveItemPresets(
        IReadOnlyList<string> presetNames,
        string location,
        PresetResolver presets,
        List<ValidationIssue> issues)
    {
        Result<PresetDocument> result = presets.Resolve(presetNames);
        if (result.IsSuccess)
        {
            return result.Value;
        }

        foreach (ValidationIssue issue in result.Issues)
        {
            issues.Add(issue with { Location = location });
        }

        return null;
    }

    private static List<WorkItemLink> ValidateLinks(
        WorkItemNode node,
        string path,
        IReadOnlyDictionary<string, string> aliases,
        IReadOnlyDictionary<string, string> declaredKeys,
        List<ValidationIssue> issues)
    {
        List<WorkItemLink> resolved = [];
        if (node.Links.Count == 0)
        {
            return resolved;
        }

        LinkAliasSupport.ReportCollisions(path, node.Links.Keys, aliases, issues);

        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, IReadOnlyList<WorkItemLinkTarget>> pair in
            node.Links.OrderBy(static link => link.Key, StringComparer.Ordinal))
        {
            string declaredType = pair.Key.Trim();
            string location = $"{path}.links.{declaredType}";

            if (LinkAliasSupport.IsReserved(declaredType))
            {
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Error,
                    Code = ValidationCodes.ReservedLinkType,
                    Message = $"Work item '{node.Key}' declares the reserved link type '{declaredType}'; declare parent links with parent or parentId instead.",
                    Location = location,
                });
                continue;
            }

            string? relationType = LinkAliasSupport.Resolve(declaredType, aliases);
            if (relationType is null)
            {
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Error,
                    Code = ValidationCodes.UnknownLinkType,
                    Message = $"Link type '{declaredType}' is not a built-in alias, a declared linkAliases entry, or a reference name containing '.'.",
                    Location = location,
                });
                continue;
            }

            foreach (WorkItemLinkTarget target in pair.Value)
            {
                if (target.Id is { } targetId)
                {
                    if (targetId <= 0)
                    {
                        issues.Add(new ValidationIssue
                        {
                            Severity = ValidationSeverity.Error,
                            Code = ValidationCodes.InvalidLinkTargetId,
                            Message = $"Work item '{node.Key}' declares link target id '{targetId}'; link ids must be positive integers.",
                            Location = location,
                        });
                        continue;
                    }

                    if (node.Id is { } selfId && selfId == targetId)
                    {
                        issues.Add(new ValidationIssue
                        {
                            Severity = ValidationSeverity.Error,
                            Code = ValidationCodes.SelfLink,
                            Message = $"Work item '{node.Key}' links to itself through id '{targetId}'.",
                            Location = location,
                        });
                        continue;
                    }

                    if (seen.Add($"id:{relationType}:{targetId.ToString(CultureInfo.InvariantCulture)}"))
                    {
                        resolved.Add(new WorkItemLink { RelationType = relationType, TargetId = targetId });
                    }

                    continue;
                }

                string? targetKey = Normalize(target.Key);
                if (targetKey is null)
                {
                    issues.Add(new ValidationIssue
                    {
                        Severity = ValidationSeverity.Error,
                        Code = ValidationCodes.InvalidSchema,
                        Message = $"Work item '{node.Key}' declares a link target without a work item key or positive id.",
                        Location = location,
                    });
                    continue;
                }

                if (string.Equals(targetKey, node.Key, StringComparison.OrdinalIgnoreCase))
                {
                    issues.Add(new ValidationIssue
                    {
                        Severity = ValidationSeverity.Error,
                        Code = ValidationCodes.SelfLink,
                        Message = $"Work item '{node.Key}' links to itself through key '{targetKey}'.",
                        Location = location,
                    });
                    continue;
                }

                if (!declaredKeys.TryGetValue(targetKey, out string? canonicalKey))
                {
                    issues.Add(new ValidationIssue
                    {
                        Severity = ValidationSeverity.Error,
                        Code = ValidationCodes.UnknownLinkTarget,
                        Message = $"Work item '{node.Key}' references unknown link target key '{targetKey}'.",
                        Location = location,
                    });
                    continue;
                }

                if (seen.Add($"key:{relationType}:{canonicalKey}"))
                {
                    resolved.Add(new WorkItemLink { RelationType = relationType, TargetKey = canonicalKey });
                }
            }
        }

        return resolved;
    }

    private static void ValidateParents(ManifestDocument manifest, List<ValidationIssue> issues)
    {
        Dictionary<string, WorkItemNode> declared = new Dictionary<string, WorkItemNode>(StringComparer.OrdinalIgnoreCase);
        for (int index = 0; index < manifest.Items.Count; index++)
        {
            WorkItemNode node = manifest.Items[index];
            if (string.IsNullOrWhiteSpace(node.Key))
            {
                continue;
            }

            string path = $"items[{index}]";
            string? parentKey = Normalize(node.ParentKey);

            if (parentKey is not null && node.ParentId is not null)
            {
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Error,
                    Code = ValidationCodes.ParentConflict,
                    Message = $"Work item '{node.Key}' declares both parent '{parentKey}' and parentId '{node.ParentId}'; choose one.",
                    Location = path,
                });
            }

            if (node.ParentId is <= 0)
            {
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Error,
                    Code = ValidationCodes.InvalidParentId,
                    Message = $"Work item '{node.Key}' declares an invalid parentId '{node.ParentId}'; parentId must be a positive integer.",
                    Location = $"{path}.parentId",
                });
            }

            declared.TryAdd(node.Key, node);
        }

        foreach (WorkItemNode node in declared.Values)
        {
            if (node.ParentId is not null)
            {
                continue;
            }

            string? parentKey = Normalize(node.ParentKey);
            if (parentKey is not null && !declared.ContainsKey(parentKey))
            {
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Error,
                    Code = ValidationCodes.UnknownParent,
                    Message = $"Work item '{node.Key}' references unknown parent key '{parentKey}'.",
                    Location = $"{node.Key}.parent",
                });
            }
        }

        ValidateParentCycles(declared, issues);
    }

    private static void ValidateParentCycles(
        Dictionary<string, WorkItemNode> declared,
        List<ValidationIssue> issues)
    {
        Dictionary<string, int> state = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        List<string> chain = [];

        foreach (string key in declared.Keys)
        {
            Visit(key, declared, state, chain, issues);
        }
    }

    private static void Visit(
        string key,
        Dictionary<string, WorkItemNode> declared,
        Dictionary<string, int> state,
        List<string> chain,
        List<ValidationIssue> issues)
    {
        if (state.TryGetValue(key, out int status))
        {
            if (status == Visiting)
            {
                ReportCycle(key, chain, issues);
            }

            return;
        }

        state[key] = Visiting;
        chain.Add(key);

        string? parentKey = Normalize(declared[key].ParentKey);
        if (parentKey is not null && declared[key].ParentId is null)
        {
            string canonicalParent = declared.TryGetValue(parentKey, out WorkItemNode? parent)
                ? parent.Key
                : parentKey;

            if (string.Equals(canonicalParent, key, StringComparison.OrdinalIgnoreCase))
            {
                ReportCycle(key, chain, issues);
            }
            else if (declared.ContainsKey(canonicalParent))
            {
                Visit(canonicalParent, declared, state, chain, issues);
            }
        }

        chain.RemoveAt(chain.Count - 1);
        state[key] = Visited;
    }

    private static void ReportCycle(string repeatedKey, List<string> chain, List<ValidationIssue> issues)
    {
        int start = chain.FindIndex(item => string.Equals(item, repeatedKey, StringComparison.OrdinalIgnoreCase));
        if (start < 0)
        {
            return;
        }

        List<string> cycle = new List<string>(chain.Count - start + 1);
        cycle.AddRange(chain.Skip(start));
        cycle.Add(chain[start]);

        issues.Add(new ValidationIssue
        {
            Severity = ValidationSeverity.Error,
            Code = ValidationCodes.ParentCycle,
            Message = $"Work item parent cycle detected: {string.Join(" -> ", cycle)}.",
            Location = chain[start],
        });
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private sealed record DefaultsContext(
        PresetDocument? Preset,
        FrozenDictionary<string, string> FieldAliases,
        FrozenDictionary<string, string> LinkAliases,
        FrozenDictionary<string, string> Fields);

    private static string ResolveDescriptionFile(ManifestDocument manifest, string descriptionFile)
    {
        string baseDirectory = manifest.SourcePath is null
            ? Directory.GetCurrentDirectory()
            : Path.GetDirectoryName(manifest.SourcePath) ?? Directory.GetCurrentDirectory();
        return Path.GetFullPath(Path.Combine(baseDirectory, descriptionFile));
    }
}
