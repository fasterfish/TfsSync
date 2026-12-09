using System.Globalization;

namespace TfsSync.Core.Application;

/// <summary>
/// Normalizes, resolves, and validates the links declared by manifest work items.
/// </summary>
internal static class WorkItemLinkValidator
{
    private const int Visiting = 1;
    private const int Visited = 2;

    /// <summary>
    /// Resolves link aliases to canonical relation names and reports invalid link declarations.
    /// </summary>
    internal static FrozenDictionary<string, LinkValue> NormalizeLinks(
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

    /// <summary>
    /// Resolves the parent and non-hierarchy links declared by a single work item.
    /// </summary>
    internal static (LinkTarget? Parent, bool ClearsParent, List<WorkItemLink> Links) ResolveLinks(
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

    /// <summary>
    /// Validates that resolved parent references form acyclic chains.
    /// </summary>
    internal static void ValidateParents(IReadOnlyList<ResolvedWorkItem> items, List<ValidationIssue> issues)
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
}
