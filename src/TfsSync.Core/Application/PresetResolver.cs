namespace TfsSync.Core.Application;

/// <summary>
/// Resolves one or more presets, including the presets they reference, into a single merged preset.
/// </summary>
public sealed class PresetResolver
{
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
    public Result<PresetDocument> Resolve(string presetName)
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
    public Result<PresetDocument> Resolve(IReadOnlyList<string> presetNames)
    {
        ArgumentNullException.ThrowIfNull(presetNames);

        if (presetNames.Count == 0)
        {
            return Result.Fail<PresetDocument>(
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
                return Result.Fail<PresetDocument>(issues);
            }
        }

        if (issues.Count > 0)
        {
            return Result.Fail<PresetDocument>(issues);
        }

        PresetDocument? merged = null;
        foreach (string name in order)
        {
            if (!_catalog.TryGet(name, out PresetDocument? declaration))
            {
                issues.Add(CreateMissingPresetIssue(name));
                return Result.Fail<PresetDocument>(issues);
            }

            merged = MergeDeclaration(merged, declaration, issues);
        }

        if (merged is null)
        {
            issues.Add(CreateMissingPresetIssue(presetNames[0]));
            return Result.Fail<PresetDocument>(issues);
        }

        if (issues.Count > 0)
        {
            return Result.Fail<PresetDocument>(issues);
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

        if (!_catalog.TryGet(presetName, out PresetDocument? preset))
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

    private static PresetDocument MergeDeclaration(
        PresetDocument? parent,
        PresetDocument declaration,
        List<ValidationIssue> issues)
    {
        FrozenDictionary<string, string> aliases = parent is null
            ? FieldAliasSupport.Merge([declaration.FieldAliases])
            : FieldAliasSupport.Merge([parent.FieldAliases, declaration.FieldAliases]);

        FrozenDictionary<string, string> linkAliases = parent is null
            ? LinkAliasSupport.Merge([declaration.LinkAliases])
            : LinkAliasSupport.Merge([parent.LinkAliases, declaration.LinkAliases]);

        FieldAliasSupport.ReportReservedAliases(declaration.Name, declaration.FieldAliases, issues);
        FieldAliasSupport.ReportReservedFields($"{declaration.Name}.fields", declaration.Fields, issues);
        FieldAliasSupport.ReportCollisions(declaration.Name, declaration.Fields, aliases, issues);
        LinkAliasSupport.ReportReservedAliases(declaration.Name, declaration.LinkAliases, issues);

        IReadOnlyDictionary<string, string> parentFields = parent?.Fields ?? FrozenDictionary<string, string>.Empty;

        return new PresetDocument
        {
            Name = declaration.Name,
            Presets = [],
            Type = declaration.Type ?? parent?.Type,
            HtmlProfile = declaration.HtmlProfile ?? parent?.HtmlProfile,
            FieldAliases = aliases,
            LinkAliases = linkAliases,
            Fields = ValueMerger.MergeFields(
            [
                FieldAliasSupport.NormalizeFields(parentFields, aliases),
                FieldAliasSupport.NormalizeFields(declaration.Fields, aliases),
            ]),
            Tags = ValueMerger.MergeTags([parent?.Tags ?? [], declaration.Tags]),
        };
    }

    private static ValidationIssue CreateMissingPresetIssue(string presetName) => new()
    {
        Severity = ValidationSeverity.Error,
        Code = ValidationCodes.MissingPreset,
        Message = $"Preset '{presetName}' is not defined.",
        Location = presetName,
    };
}
