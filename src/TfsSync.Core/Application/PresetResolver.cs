namespace TfsSync.Core.Application;

/// <summary>
/// Resolves one or more presets, including the presets they reference, into a single merged preset.
/// </summary>
public sealed class PresetResolver
{
    private static readonly FrozenDictionary<string, FieldValue> EmptyFields = FrozenDictionary<string, FieldValue>.Empty;
    private static readonly FrozenDictionary<string, LinkValue> EmptyLinks = FrozenDictionary<string, LinkValue>.Empty;

    private readonly PresetCatalog _catalog;

    /// <summary>
    /// Initializes a resolver over <paramref name="catalog"/>.
    /// </summary>
    /// <param name="catalog">The presets available for resolution.</param>
    /// <exception cref="ArgumentNullException"><paramref name="catalog"/> is <see langword="null"/>.</exception>
    public PresetResolver(PresetCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        _catalog = catalog;
    }

    /// <summary>
    /// Resolves the preset named <paramref name="presetName"/>, including all ancestors.
    /// </summary>
    /// <param name="presetName">The preset name; matching is case-insensitive.</param>
    /// <returns>
    /// A successful result containing the merged preset, or a failed result describing missing
    /// presets and inheritance cycles.
    /// </returns>
    public Result<Preset> Resolve(string presetName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(presetName);

        return Resolve([presetName]);
    }

    /// <summary>
    /// Resolves the presets named in <paramref name="presetNames"/>, including all ancestors.
    /// </summary>
    /// <param name="presetNames">The preset names in declaration order; matching is case-insensitive.</param>
    /// <returns>
    /// A successful result containing the merged presets, or a failed result describing missing
    /// presets and inheritance cycles.
    /// </returns>
    /// <remarks>
    /// Shared ancestors are emitted once, before their dependents, so diamond-shaped inheritance
    /// never reapplies an ancestor over a sibling override. Later presets override earlier presets.
    /// </remarks>
    public Result<Preset> Resolve(IReadOnlyList<string> presetNames)
    {
        ArgumentNullException.ThrowIfNull(presetNames);

        if (presetNames.Count == 0)
        {
            return Result.Fail<Preset>(
            [
                new ValidationIssue
                {
                    Severity = ValidationSeverity.Error,
                    Code = ValidationCodes.InvalidSchema,
                    Message = "At least one preset name is required.",
                    Location = "presets",
                },
            ]);
        }

        List<string> order = [];
        HashSet<string> emitted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        List<string> stack = [];
        List<ValidationIssue> issues = [];

        foreach (string presetName in presetNames)
        {
            if (!CollectOrder(presetName, order, emitted, stack, issues))
            {
                return Result.Fail<Preset>(issues);
            }
        }

        if (issues.Count > 0)
        {
            return Result.Fail<Preset>(issues);
        }

        Preset? merged = null;
        foreach (string name in order)
        {
            if (!_catalog.TryGet(name, out Preset? declaration))
            {
                issues.Add(CreateMissingPresetIssue(name));
                return Result.Fail<Preset>(issues);
            }

            merged = MergeDeclaration(merged, declaration, issues);
        }

        if (merged is null)
        {
            issues.Add(CreateMissingPresetIssue(presetNames[0]));
            return Result.Fail<Preset>(issues);
        }

        if (issues.Count > 0)
        {
            return Result.Fail<Preset>(issues);
        }

        return Result.Ok(merged);
    }

    private bool CollectOrder(
        string presetName,
        List<string> order,
        HashSet<string> emitted,
        List<string> stack,
        List<ValidationIssue> issues)
    {
        int cycleStart = stack.FindIndex(name => string.Equals(name, presetName, StringComparison.OrdinalIgnoreCase));
        if (cycleStart >= 0)
        {
            string chain = string.Join(" -> ", stack.Skip(cycleStart).Append(presetName));
            issues.Add(new ValidationIssue
            {
                Severity = ValidationSeverity.Error,
                Code = ValidationCodes.PresetCycle,
                Message = $"Preset inheritance cycle detected: {chain}.",
                Location = presetName,
            });
            return false;
        }

        if (emitted.Contains(presetName))
        {
            return true;
        }

        if (!_catalog.TryGet(presetName, out Preset? preset))
        {
            issues.Add(CreateMissingPresetIssue(presetName));
            return false;
        }

        stack.Add(preset.Name);
        try
        {
            if (preset.Presets.Any(parentName => !CollectOrder(parentName, order, emitted, stack, issues)))
            {
                return false;
            }
        }
        finally
        {
            stack.RemoveAt(stack.Count - 1);
        }

        if (emitted.Add(preset.Name))
        {
            order.Add(preset.Name);
        }

        return true;
    }

    private static Preset MergeDeclaration(
        Preset? parent,
        Preset declaration,
        List<ValidationIssue> issues)
    {
        FrozenDictionary<string, string> aliases = FieldAliasSupport.MergeWithBuiltIns(
            parent is null
                ? [declaration.FieldAliases]
                : [parent.FieldAliases, declaration.FieldAliases]);

        FrozenDictionary<string, string> linkAliases = LinkAliasSupport.MergeWithBuiltIns(
            parent is null
                ? [declaration.LinkAliases]
                : [parent.LinkAliases, declaration.LinkAliases]);

        FieldAliasSupport.ReportReservedAliases(declaration.Name, declaration.FieldAliases, issues);
        FieldAliasSupport.ReportReservedFields($"{declaration.Name}.fields", declaration.Fields, issues);
        FieldAliasSupport.ReportCollisions(declaration.Name, declaration.Fields, aliases, issues);
        LinkAliasSupport.ReportReservedAliases(declaration.Name, declaration.LinkAliases, issues);
        ValidateHtmlProfile(declaration.Name, declaration.HtmlProfile, issues);

        InheritPolicy inherit = PolicySupport.Normalize(
            declaration.Inherit,
            aliases,
            linkAliases,
            $"{declaration.Name}.inherit",
            issues);

        ReconcilePolicy reconcile = ValueMerger.MergePolicies(
            PolicySupport.Normalize(
                declaration.Reconcile,
                aliases,
                linkAliases,
                $"{declaration.Name}.reconcile",
                issues),
            parent?.Reconcile ?? new ReconcilePolicy());

        IReadOnlyDictionary<string, FieldValue> parentFields = parent?.Fields ?? EmptyFields;
        IReadOnlyDictionary<string, LinkValue> parentLinks = parent?.Links ?? EmptyLinks;

        FrozenDictionary<string, FieldValue> normalizedParentFields =
            FieldAliasSupport.NormalizeFields(parentFields, aliases);
        FrozenDictionary<string, FieldValue> normalizedDeclarationFields =
            FieldAliasSupport.NormalizeFields(declaration.Fields, aliases);
        FrozenDictionary<string, LinkValue> normalizedDeclarationLinks =
            NormalizeLinks(declaration.Links, linkAliases, declaration.Name, issues);

        return new Preset
        {
            Name = declaration.Name,
            Presets = [],
            Type = declaration.Type ?? parent?.Type,
            Title = declaration.Title ?? parent?.Title,
            Description = declaration.Description ?? parent?.Description,
            DescriptionFile = declaration.DescriptionFile ?? parent?.DescriptionFile,
            HtmlProfile = declaration.HtmlProfile ?? parent?.HtmlProfile,
            Attachments = AttachmentMerge.Merge(
            [
                parent?.Attachments ?? [],
                declaration.Attachments,
            ]),
            FieldAliases = aliases,
            LinkAliases = linkAliases,
            Fields = ValueMerger.MergeFields(
            [
                new FieldLayer(normalizedParentFields, new InheritPolicy()),
                new FieldLayer(normalizedDeclarationFields, inherit),
            ]),
            Links = ValueMerger.MergeLinks(
            [
                new LinkLayer(parentLinks, new InheritPolicy()),
                new LinkLayer(normalizedDeclarationLinks, inherit),
            ]),
            Inherit = inherit,
            Reconcile = reconcile,
        };
    }

    private static FrozenDictionary<string, LinkValue> NormalizeLinks(
        IReadOnlyDictionary<string, LinkValue> links,
        IReadOnlyDictionary<string, string> aliases,
        string location,
        List<ValidationIssue> issues)
    {
        LinkAliasSupport.ReportCollisions(location, links.Keys, aliases, issues);

        Dictionary<string, LinkValue> normalized = new Dictionary<string, LinkValue>(StringComparer.OrdinalIgnoreCase);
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
                    Location = $"{location}.links.{pair.Key}",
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
                    Location = $"{location}.links.{pair.Key}",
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
                    Location = $"{location}.links.{pair.Key}",
                });
                continue;
            }

            normalized[canonical] = pair.Value;
        }

        return normalized.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    private static ValidationIssue CreateMissingPresetIssue(string presetName) => new()
    {
        Severity = ValidationSeverity.Error,
        Code = ValidationCodes.MissingPreset,
        Message = $"Preset '{presetName}' is not defined.",
        Location = presetName,
    };

    private static void ValidateHtmlProfile(
        string presetName,
        string? profile,
        List<ValidationIssue> issues)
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
            Location = $"{presetName}.htmlProfile",
        });
    }
}
