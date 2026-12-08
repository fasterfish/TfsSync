using System.Globalization;

namespace TfsSync.Core.Application;

/// <summary>
/// Validates manifest structure and resolves work items against their presets.
/// </summary>
public static class ManifestValidator
{
    private const int Visiting = 1;
    private const int Visited = 2;

    private static readonly FrozenDictionary<string, string> EmptyAliases = FrozenDictionary<string, string>.Empty;
    private static readonly FrozenDictionary<string, FieldValue> EmptyFields = FrozenDictionary<string, FieldValue>.Empty;
    private static readonly FrozenDictionary<string, LinkValue> EmptyLinks = FrozenDictionary<string, LinkValue>.Empty;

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
        ValidateHtmlProfile(manifest.Defaults.HtmlProfile, "defaults.htmlProfile", issues);

        DefaultsContext defaults = ResolveDefaults(manifest, presets, issues);
        Dictionary<string, string> declaredLocalIds = CollectLocalIds(manifest, issues);

        HashSet<string> localIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        List<ResolvedWorkItem> resolved = new List<ResolvedWorkItem>(manifest.Items.Count);
        for (int index = 0; index < manifest.Items.Count; index++)
        {
            ResolvedWorkItem? item = ValidateItem(
                manifest,
                manifest.Items[index],
                $"items[{index}]",
                presets,
                declaredLocalIds,
                localIds,
                defaults,
                issues);
            if (item is not null)
            {
                resolved.Add(item);
            }
        }

        ValidateParents(resolved, issues);

        bool hasErrors = issues.Exists(static issue => issue.Severity == ValidationSeverity.Error);
        return new ValidationReport(issues, hasErrors ? [] : resolved);
    }

    private static DefaultsContext ResolveDefaults(
        ManifestDocument manifest,
        PresetResolver presets,
        List<ValidationIssue> issues)
    {
        Preset? preset = null;
        if (manifest.Defaults.Presets.Count > 0)
        {
            Result<Preset> result = presets.Resolve(manifest.Defaults.Presets);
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
            NormalizeLinks(manifest.Defaults.Links, linkAliases, "defaults", issues);

        return new DefaultsContext(
            preset,
            aliases,
            linkAliases,
            new FieldLayer(normalizedFields, defaultsInherit),
            new LinkLayer(normalizedLinks, defaultsInherit),
            defaultsInherit,
            defaultsReconcile);
    }

    private static Dictionary<string, string> CollectLocalIds(
        ManifestDocument manifest,
        List<ValidationIssue> issues)
    {
        Dictionary<string, string> declared = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        HashSet<int> seenTfsIds = [];

        for (int index = 0; index < manifest.Items.Count; index++)
        {
            WorkItem item = manifest.Items[index];
            string path = $"items[{index}].id";

            if (item.Id.TfsId is { } tfsId && tfsId > 0 && !seenTfsIds.Add(tfsId))
            {
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Error,
                    Code = ValidationCodes.DuplicateWorkItemKey,
                    Message = $"Work item id '{tfsId.ToString(CultureInfo.InvariantCulture)}' is declared more than once.",
                    Location = path,
                });
            }

            if (item.Id.TfsId is <= 0)
            {
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Error,
                    Code = ValidationCodes.InvalidSchema,
                    Message = $"Work item id '{item.Id.TfsId}' must be a positive integer TFS id.",
                    Location = path,
                });
            }

            if (item.Id.LocalId is not { } localId)
            {
                continue;
            }

            string normalized = localId.Trim();
            if (normalized.Length == 0)
            {
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Error,
                    Code = ValidationCodes.InvalidSchema,
                    Message = "A local work item id must not be empty.",
                    Location = path,
                });
                continue;
            }

            if (IsNumeric(normalized))
            {
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Error,
                    Code = ValidationCodes.AmbiguousNumericId,
                    Message = $"Work item id '{localId}' is a quoted numeric string; use an unquoted integer for a TFS id or a non-numeric local id.",
                    Location = path,
                });
            }

            if (!seen.Add(normalized))
            {
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Error,
                    Code = ValidationCodes.DuplicateWorkItemKey,
                    Message = $"Work item id '{normalized}' is declared more than once.",
                    Location = path,
                });
                continue;
            }

            declared.TryAdd(normalized, normalized);
        }

        return declared;
    }

    private static ResolvedWorkItem? ValidateItem(
        ManifestDocument manifest,
        WorkItem node,
        string path,
        PresetResolver presets,
        IReadOnlyDictionary<string, string> declaredLocalIds,
        HashSet<string> localIds,
        DefaultsContext defaults,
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
            preset = ResolveItemPresets(node.Presets, $"{path}.presets", presets, issues);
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
            NormalizeLinks(node.Links, linkAliases, path, issues);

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

        (LinkTarget? parent, bool clearsParent, List<WorkItemLink> resolvedLinks) = ResolveLinks(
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
            HtmlProfile = htmlProfile,
            Fields = scalarFields,
            Tags = tags,
        };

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
        List<ValidationIssue> issues)
    {
        Result<Preset> result = presets.Resolve(presetNames);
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

    private static FrozenDictionary<string, LinkValue> NormalizeLinks(
        IReadOnlyDictionary<string, LinkValue> links,
        IReadOnlyDictionary<string, string> aliases,
        string path,
        List<ValidationIssue> issues)
    {
        LinkAliasSupport.ReportCollisions(path, links.Keys, aliases, issues);

        Dictionary<string, LinkValue> normalized = new(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, LinkValue> pair in links)
        {
            string? canonical = LinkAliasSupport.ResolveCanonical(pair.Key, aliases);
            if (canonical is null)
            {
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Error,
                    Code = ValidationCodes.UnknownLinkType,
                    Message = $"Link type '{pair.Key}' is not a built-in alias, a declared linkAliases entry, or a reference name containing '.'.",
                    Location = $"{path}.links.{pair.Key}",
                });
                continue;
            }

            if (string.Equals(canonical, LinkAliasSupport.ParentKey, StringComparison.OrdinalIgnoreCase)
                && pair.Value.Kind == LinkValueKind.Sequence)
            {
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Error,
                    Code = ValidationCodes.ParentLinkSequence,
                    Message = "links.parent accepts a single work item id, local id, or null; a sequence is not allowed.",
                    Location = $"{path}.links.{pair.Key}",
                });
                continue;
            }

            if (!string.Equals(canonical, LinkAliasSupport.ParentKey, StringComparison.OrdinalIgnoreCase)
                && pair.Value.IsNull)
            {
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Error,
                    Code = ValidationCodes.InvalidSchema,
                    Message = $"Link '{pair.Key}' must declare targets; only links.parent accepts null.",
                    Location = $"{path}.links.{pair.Key}",
                });
                continue;
            }

            normalized[canonical] = pair.Value;
        }

        return normalized.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    private static (LinkTarget? Parent, bool ClearsParent, List<WorkItemLink> Links) ResolveLinks(
        IReadOnlyDictionary<string, LinkValue> links,
        WorkItemId id,
        IReadOnlyDictionary<string, string> declaredLocalIds,
        string path,
        List<ValidationIssue> issues)
    {
        LinkTarget? parent = null;
        bool clearsParent = false;
        List<WorkItemLink> resolved = [];
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (KeyValuePair<string, LinkValue> pair in links.OrderBy(static link => link.Key, StringComparer.Ordinal))
        {
            string location = $"{path}.links.{pair.Key}";

            if (string.Equals(pair.Key, LinkAliasSupport.ParentKey, StringComparison.OrdinalIgnoreCase))
            {
                if (pair.Value.IsNull)
                {
                    clearsParent = true;
                    continue;
                }

                if (pair.Value.Target is not { } parentTarget)
                {
                    issues.Add(new ValidationIssue
                    {
                        Severity = ValidationSeverity.Error,
                        Code = ValidationCodes.InvalidSchema,
                        Message = "links.parent must declare a work item id, a local id, or null.",
                        Location = location,
                    });
                    continue;
                }

                if (ResolveParentTarget(parentTarget, id, declaredLocalIds, location, issues) is { } resolvedParent)
                {
                    parent = resolvedParent;
                }

                continue;
            }

            string relationType = pair.Key;
            foreach (LinkTarget target in pair.Value.ToTargets())
            {
                if (ResolveLinkTarget(target, id, declaredLocalIds, relationType, location, issues) is not { } resolvedTarget)
                {
                    continue;
                }

                string key = resolvedTarget.TargetId is { } targetId
                    ? $"{relationType}:id:{targetId.ToString(CultureInfo.InvariantCulture)}"
                    : $"{relationType}:local:{resolvedTarget.TargetLocalId}";

                if (seen.Add(key))
                {
                    resolved.Add(resolvedTarget);
                }
            }
        }

        return (parent, clearsParent, resolved);
    }

    private static LinkTarget? ResolveParentTarget(
        LinkTarget target,
        WorkItemId id,
        IReadOnlyDictionary<string, string> declaredLocalIds,
        string location,
        List<ValidationIssue> issues)
    {
        if (target.LocalId is { } localId)
        {
            if (id.LocalId is { } selfId && string.Equals(selfId, localId, StringComparison.OrdinalIgnoreCase))
            {
                return new LinkTarget { LocalId = selfId };
            }

            if (!declaredLocalIds.TryGetValue(localId, out string? canonical))
            {
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Error,
                    Code = ValidationCodes.UnknownParent,
                    Message = $"Work item references unknown parent local id '{localId}'.",
                    Location = location,
                });
                return null;
            }

            return new LinkTarget { LocalId = canonical };
        }

        if (target.Id is { } parentId)
        {
            if (parentId <= 0)
            {
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Error,
                    Code = ValidationCodes.InvalidLinkTargetId,
                    Message = $"links.parent declares id '{parentId}'; link ids must be positive integers.",
                    Location = location,
                });
                return null;
            }

            if (id.TfsId is { } selfTfsId && selfTfsId == parentId)
            {
                return new LinkTarget { Id = parentId };
            }

            return new LinkTarget { Id = parentId };
        }

        issues.Add(new ValidationIssue
        {
            Severity = ValidationSeverity.Error,
            Code = ValidationCodes.InvalidSchema,
            Message = "links.parent must declare a work item id, a local id, or null.",
            Location = location,
        });
        return null;
    }

    private static WorkItemLink? ResolveLinkTarget(
        LinkTarget target,
        WorkItemId id,
        IReadOnlyDictionary<string, string> declaredLocalIds,
        string relationType,
        string location,
        List<ValidationIssue> issues)
    {
        if (target.Id is { } targetId)
        {
            if (targetId <= 0)
            {
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Error,
                    Code = ValidationCodes.InvalidLinkTargetId,
                    Message = $"Link target id '{targetId}' must be a positive integer.",
                    Location = location,
                });
                return null;
            }

            if (id.TfsId is { } selfId && selfId == targetId)
            {
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Error,
                    Code = ValidationCodes.SelfLink,
                    Message = $"Work item links to itself through id '{targetId}'.",
                    Location = location,
                });
                return null;
            }

            return new WorkItemLink
            {
                RelationType = relationType,
                TargetId = targetId,
                Comment = target.Comment,
            };
        }

        if (target.LocalId is not { } localId)
        {
            issues.Add(new ValidationIssue
            {
                Severity = ValidationSeverity.Error,
                Code = ValidationCodes.InvalidSchema,
                Message = "A link target must declare a work item id or local id.",
                Location = location,
            });
            return null;
        }

        if (id.LocalId is { } selfLocalId && string.Equals(selfLocalId, localId, StringComparison.OrdinalIgnoreCase))
        {
            issues.Add(new ValidationIssue
            {
                Severity = ValidationSeverity.Error,
                Code = ValidationCodes.SelfLink,
                Message = $"Work item links to itself through local id '{localId}'.",
                Location = location,
            });
            return null;
        }

        if (!declaredLocalIds.TryGetValue(localId, out string? canonical))
        {
            issues.Add(new ValidationIssue
            {
                Severity = ValidationSeverity.Error,
                Code = ValidationCodes.UnknownLinkTarget,
                Message = $"Work item references unknown link target local id '{localId}'.",
                Location = location,
            });
            return null;
        }

        return new WorkItemLink
        {
            RelationType = relationType,
            TargetLocalId = canonical,
            Comment = target.Comment,
        };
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

    private static void ValidateParents(IReadOnlyList<ResolvedWorkItem> items, List<ValidationIssue> issues)
    {
        Dictionary<string, ResolvedWorkItem> byLocalId = new Dictionary<string, ResolvedWorkItem>(StringComparer.OrdinalIgnoreCase);
        foreach (ResolvedWorkItem item in items)
        {
            if (item.Id.LocalId is { } localId)
            {
                byLocalId.TryAdd(localId, item);
            }
        }

        Dictionary<string, int> state = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        List<string> chain = [];

        foreach (ResolvedWorkItem item in items)
        {
            if (item.Parent?.Id is { } parentId
                && item.Id.TfsId is { } selfId
                && parentId == selfId)
            {
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Error,
                    Code = ValidationCodes.ParentCycle,
                    Message = $"Work item #{parentId.ToString(CultureInfo.InvariantCulture)} cannot link to itself as its parent.",
                    Location = $"items.id:{parentId.ToString(CultureInfo.InvariantCulture)}",
                });
            }
        }

        foreach (ResolvedWorkItem item in items)
        {
            if (item.Id.LocalId is { } localId)
            {
                Visit(localId, byLocalId, state, chain, issues);
            }
        }
    }

    private static void Visit(
        string localId,
        Dictionary<string, ResolvedWorkItem> byLocalId,
        Dictionary<string, int> state,
        List<string> chain,
        List<ValidationIssue> issues)
    {
        if (state.TryGetValue(localId, out int status))
        {
            if (status == Visiting)
            {
                ReportCycle(localId, chain, issues);
            }

            return;
        }

        state[localId] = Visiting;
        chain.Add(localId);

        ResolvedWorkItem item = byLocalId[localId];
        if (item.Parent is { } parent && parent.LocalId is { } parentLocalId)
        {
            if (string.Equals(parentLocalId, localId, StringComparison.OrdinalIgnoreCase))
            {
                ReportCycle(localId, chain, issues);
            }
            else if (byLocalId.ContainsKey(parentLocalId))
            {
                Visit(parentLocalId, byLocalId, state, chain, issues);
            }
        }

        chain.RemoveAt(chain.Count - 1);
        state[localId] = Visited;
    }

    private static void ReportCycle(string repeatedId, List<string> chain, List<ValidationIssue> issues)
    {
        int start = chain.FindIndex(item => string.Equals(item, repeatedId, StringComparison.OrdinalIgnoreCase));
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

    private static bool IsNumeric(string value)
    {
        int start = value.Length > 0 && value[0] is '+' or '-' ? 1 : 0;
        if (start >= value.Length)
        {
            return false;
        }

        for (int index = start; index < value.Length; index++)
        {
            if (!char.IsAsciiDigit(value[index]))
            {
                return false;
            }
        }

        return true;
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
}
