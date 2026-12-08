namespace TfsSync.Core.Application;

/// <summary>
/// One field layer and the composition policy declared by the node that contributed it.
/// </summary>
/// <param name="Fields">The normalized field values.</param>
/// <param name="Policy">The policy declared by the contributing node.</param>
internal sealed record FieldLayer(
    IReadOnlyDictionary<string, FieldValue> Fields,
    InheritPolicy Policy);

/// <summary>
/// One link layer and the composition policy declared by the node that contributed it.
/// </summary>
/// <param name="Links">The canonicalized link values.</param>
/// <param name="Policy">The policy declared by the contributing node.</param>
internal sealed record LinkLayer(
    IReadOnlyDictionary<string, LinkValue> Links,
    InheritPolicy Policy);

/// <summary>
/// Implements the deterministic merge rules shared by presets and manifest items.
/// </summary>
internal static class ValueMerger
{
    /// <summary>
    /// Merges field layers in order. Scalar fields use last-wins semantics; collection fields use
    /// the declaring layer's <c>inherit</c> policy. Keys compare case-insensitively, the first-seen
    /// spelling wins, and a bare short name such as <c>Discipline</c> is treated as the same field as
    /// the matching dotted reference name (<c>Microsoft.VSTS.Common.Discipline</c>).
    /// </summary>
    /// <param name="layers">The field layers from lowest to highest precedence.</param>
    /// <returns>The merged field values keyed by canonical reference name.</returns>
    public static FrozenDictionary<string, FieldValue> MergeFields(IEnumerable<FieldLayer> layers)
    {
        Dictionary<string, FieldValue> merged = new Dictionary<string, FieldValue>(StringComparer.OrdinalIgnoreCase);
        foreach (FieldLayer layer in layers)
        {
            foreach (KeyValuePair<string, FieldValue> pair in layer.Fields)
            {
                if (!merged.ContainsKey(pair.Key)
                    && FindShortNameTarget(merged.Keys, pair.Key) is { } equivalent)
                {
                    string qualified = pair.Key.Contains('.') ? pair.Key : equivalent;
                    FieldValue existing = merged[equivalent];
                    merged.Remove(equivalent);
                    merged[qualified] = CombineField(qualified, existing, pair.Value, layer.Policy);
                    continue;
                }

                if (merged.TryGetValue(pair.Key, out FieldValue? current))
                {
                    merged[pair.Key] = CombineField(pair.Key, current, pair.Value, layer.Policy);
                    continue;
                }

                merged[pair.Key] = pair.Value;
            }
        }

        return merged.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Merges link layers in order. Scalar links use last-wins semantics and an explicit
    /// <c>null</c> clears an inherited value; multi-target links use the declaring layer's
    /// <c>inherit</c> policy.
    /// </summary>
    /// <param name="layers">The link layers from lowest to highest precedence.</param>
    /// <returns>The merged links keyed by canonical link type.</returns>
    public static FrozenDictionary<string, LinkValue> MergeLinks(IEnumerable<LinkLayer> layers)
    {
        Dictionary<string, LinkValue> merged = new Dictionary<string, LinkValue>(StringComparer.OrdinalIgnoreCase);
        foreach (LinkLayer layer in layers)
        {
            foreach (KeyValuePair<string, LinkValue> pair in layer.Links)
            {
                if (string.Equals(pair.Key, LinkAliasSupport.ParentKey, StringComparison.OrdinalIgnoreCase))
                {
                    merged[LinkAliasSupport.ParentKey] = pair.Value;
                    continue;
                }

                if (!merged.TryGetValue(pair.Key, out LinkValue? current))
                {
                    merged[pair.Key] = pair.Value;
                    continue;
                }

                if (layer.Policy.GetLink(pair.Key) == InheritMode.Override)
                {
                    merged[pair.Key] = pair.Value;
                    continue;
                }

                merged[pair.Key] = LinkValue.FromSequence(MergeTargets(current.ToTargets(), pair.Value.ToTargets()));
            }
        }

        return merged.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Merges two policies, letting <paramref name="primary"/> win over <paramref name="fallback"/>.
    /// </summary>
    /// <param name="primary">The policy declared by the more specific node.</param>
    /// <param name="fallback">The policy declared by the less specific node.</param>
    /// <returns>The effective policy.</returns>
    public static InheritPolicy MergePolicies(InheritPolicy primary, InheritPolicy fallback)
    {
        if (fallback.Fields.Count == 0 && fallback.Links.Count == 0)
        {
            return primary;
        }

        if (primary.Fields.Count == 0 && primary.Links.Count == 0)
        {
            return fallback;
        }

        Dictionary<string, InheritMode> fields = new Dictionary<string, InheritMode>(fallback.Fields, StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, InheritMode> pair in primary.Fields)
        {
            fields[pair.Key] = pair.Value;
        }

        Dictionary<string, InheritMode> links = new Dictionary<string, InheritMode>(fallback.Links, StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, InheritMode> pair in primary.Links)
        {
            links[pair.Key] = pair.Value;
        }

        return new InheritPolicy
        {
            Fields = fields.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase),
            Links = links.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase),
        };
    }

    /// <summary>
    /// Merges two reconciliation policies, letting <paramref name="primary"/> win over
    /// <paramref name="fallback"/>.
    /// </summary>
    /// <param name="primary">The policy declared by the more specific node.</param>
    /// <param name="fallback">The policy declared by the less specific node.</param>
    /// <returns>The effective reconciliation policy.</returns>
    public static ReconcilePolicy MergePolicies(ReconcilePolicy primary, ReconcilePolicy fallback)
    {
        ArgumentNullException.ThrowIfNull(primary);
        ArgumentNullException.ThrowIfNull(fallback);

        if (fallback.Fields.Count == 0 && fallback.Links.Count == 0)
        {
            return primary;
        }

        if (primary.Fields.Count == 0 && primary.Links.Count == 0)
        {
            return fallback;
        }

        Dictionary<string, ReconcileMode> fields = new Dictionary<string, ReconcileMode>(fallback.Fields, StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, ReconcileMode> pair in primary.Fields)
        {
            fields[pair.Key] = pair.Value;
        }

        Dictionary<string, ReconcileMode> links = new Dictionary<string, ReconcileMode>(fallback.Links, StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, ReconcileMode> pair in primary.Links)
        {
            links[pair.Key] = pair.Value;
        }

        return new ReconcilePolicy
        {
            Fields = fields.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase),
            Links = links.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase),
        };
    }

    private static FieldValue CombineField(
        string field,
        FieldValue inherited,
        FieldValue declaration,
        InheritPolicy policy)
    {
        if (!FieldAliasSupport.IsCollectionField(field))
        {
            return declaration;
        }

        if (policy.GetField(field) == InheritMode.Override)
        {
            return FieldValue.FromList(NormalizeCollection(declaration.ToCollection()));
        }

        if (declaration.ToCollection().Count == 0)
        {
            return inherited;
        }

        return FieldValue.FromList(MergeCollections(inherited.ToCollection(), declaration.ToCollection()));
    }

    private static List<string> MergeCollections(
        IReadOnlyList<string> inherited,
        IReadOnlyList<string> declaration)
    {
        List<string> result = new List<string>(inherited.Count + declaration.Count);
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string value in inherited)
        {
            string normalized = value.Trim();
            if (normalized.Length > 0 && seen.Add(normalized))
            {
                result.Add(normalized);
            }
        }

        foreach (string value in declaration)
        {
            string normalized = value.Trim();
            if (normalized.Length > 0 && seen.Add(normalized))
            {
                result.Add(normalized);
            }
        }

        return result;
    }

    private static List<string> NormalizeCollection(IReadOnlyList<string> values)
    {
        List<string> result = new List<string>(values.Count);
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string value in values)
        {
            string normalized = value.Trim();
            if (normalized.Length > 0 && seen.Add(normalized))
            {
                result.Add(normalized);
            }
        }

        return result;
    }

    private static List<LinkTarget> MergeTargets(
        IReadOnlyList<LinkTarget> inherited,
        IReadOnlyList<LinkTarget> declaration)
    {
        List<LinkTarget> result = new List<LinkTarget>(inherited.Count + declaration.Count);
        Dictionary<string, int> indexes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (LinkTarget target in inherited)
        {
            AddTarget(target);
        }

        foreach (LinkTarget target in declaration)
        {
            string key = TargetKey(target);
            if (indexes.TryGetValue(key, out int index))
            {
                if (result[index].Comment is null && target.Comment is not null)
                {
                    result[index] = result[index] with { Comment = target.Comment };
                }

                continue;
            }

            indexes[key] = result.Count;
            result.Add(target);
        }

        return result;

        void AddTarget(LinkTarget target)
        {
            string key = TargetKey(target);
            if (indexes.TryAdd(key, result.Count))
            {
                result.Add(target);
            }
        }
    }

    private static string TargetKey(LinkTarget target) =>
        target.Id is { } id ? $"id:{id}" : $"local:{target.LocalId}";

    /// <summary>
    /// Finds the already merged key that names the same field as a bare short name, returning
    /// <see langword="null"/> when no key matches or more than one key matches ambiguously.
    /// </summary>
    private static string? FindShortNameTarget(IEnumerable<string> existingKeys, string candidate)
    {
        string? target = null;
        foreach (string existing in existingKeys)
        {
            if (!IsShortNameEquivalent(existing, candidate))
            {
                continue;
            }

            if (target is not null)
            {
                return null;
            }

            target = existing;
        }

        return target;
    }

    private static bool IsShortNameEquivalent(string existing, string candidate)
    {
        if (candidate.IndexOf('.') < 0)
        {
            return IsLeafOf(candidate, existing);
        }

        return existing.IndexOf('.') < 0 && IsLeafOf(existing, candidate);
    }

    private static bool IsLeafOf(string shortName, string referenceName) =>
        referenceName.Length > shortName.Length + 1
            && referenceName[^(shortName.Length + 1)] == '.'
            && referenceName.EndsWith(shortName, StringComparison.OrdinalIgnoreCase);
}
