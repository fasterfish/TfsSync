using TfsSync.Core.Application.Api;
using TfsSync.Core.Application.Html;

namespace TfsSync.Core.Application.Sync;

/// <summary>
/// Turns a flat resolved manifest into a deterministic, dependency-first sync plan.
/// </summary>
public static class SyncPlanner
{
    private const int Visiting = 1;
    private const int Visited = 2;

    /// <summary>
    /// Creates a sync plan for <paramref name="items"/>.
    /// </summary>
    /// <param name="items">The resolved work items in declaration order.</param>
    /// <param name="project">
    /// An optional project override applied to every item; when omitted, each item uses the project
    /// inherited from the manifest defaults.
    /// </param>
    /// <param name="canonicalizer">The renderer that converts Markdown descriptions to canonical HTML.</param>
    /// <param name="manifestDirectory">
    /// An optional absolute or relative directory of the manifest; relative attachment paths resolve
    /// against it. Planning stays strictly offline: nothing is uploaded or fetched.
    /// </param>
    /// <returns>A successful result with the execution plan, or a failed result describing invalid input.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="items"/> or <paramref name="canonicalizer"/> is <see langword="null"/>.
    /// </exception>
    public static Result<SyncPlan> Create(
        IReadOnlyList<ResolvedWorkItem> items,
        string? project,
        IDescriptionCanonicalizer canonicalizer,
        string? manifestDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(canonicalizer);

        string? projectOverride = string.IsNullOrWhiteSpace(project) ? null : project.Trim();
        string? normalizedManifestDirectory = string.IsNullOrWhiteSpace(manifestDirectory)
            ? null
            : Path.GetFullPath(manifestDirectory);
        List<ValidationIssue> issues = [];
        Dictionary<string, ResolvedWorkItem> byLocalId = new Dictionary<string, ResolvedWorkItem>(StringComparer.OrdinalIgnoreCase);
        List<(ResolvedWorkItem Item, string Reference)> declarationOrder = new List<(ResolvedWorkItem, string)>(items.Count);

        for (int index = 0; index < items.Count; index++)
        {
            ResolvedWorkItem item = items[index];
            string key = CreateReference(item, index);

            if (item.Id.LocalId is { } localId && !byLocalId.TryAdd(localId, item))
            {
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Error,
                    Code = ValidationCodes.DuplicateWorkItemKey,
                    Message = $"Work item id '{localId}' is declared more than once.",
                    Location = localId,
                });
                continue;
            }

            declarationOrder.Add((item, key));
        }

        foreach ((ResolvedWorkItem item, string reference) in declarationOrder)
        {
            ValidateParentConfiguration(item, reference, byLocalId, issues);
            ValidateLinkConfiguration(item, reference, byLocalId, issues);
        }

        if (issues.Count > 0)
        {
            return Result.Fail<SyncPlan>(issues);
        }

        DetectParentCycles(declarationOrder, byLocalId, issues);
        if (issues.Count > 0)
        {
            return Result.Fail<SyncPlan>(issues);
        }

        List<SyncPlanItem> planItems = new List<SyncPlanItem>(declarationOrder.Count);
        Dictionary<string, int> depths = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (int index in OrderByDependencies(declarationOrder))
        {
            (ResolvedWorkItem item, string reference) = declarationOrder[index];
            int depth = GetDepth(item);
            string? parentReference = item.Parent?.LocalId is { } parentLocalId
                && byLocalId.TryGetValue(parentLocalId, out ResolvedWorkItem? parent)
                && !string.Equals(parentLocalId, item.Id.LocalId, StringComparison.OrdinalIgnoreCase)
                    ? parent.Id.LocalId
                    : null;

            AddPlanItem(item, reference, depth, parentReference);
        }

        return issues.Count == 0
            ? Result.Ok(new SyncPlan(planItems))
            : Result.Fail<SyncPlan>(issues);

        int GetDepth(ResolvedWorkItem item)
        {
            if (item.Id.LocalId is not { } localId)
            {
                return 0;
            }

            if (depths.TryGetValue(localId, out int knownDepth))
            {
                return knownDepth;
            }

            int depth = 0;
            if (item.Parent?.LocalId is { } parentLocalId
                && !string.Equals(parentLocalId, localId, StringComparison.OrdinalIgnoreCase)
                && byLocalId.TryGetValue(parentLocalId, out ResolvedWorkItem? parent))
            {
                depth = GetDepth(parent) + 1;
            }

            depths[localId] = depth;
            return depth;
        }

        void AddPlanItem(ResolvedWorkItem item, string reference, int depth, string? parentReference)
        {
            string? effectiveProject = projectOverride ?? Normalize(item.Project);
            string? workItemType = Normalize(item.Spec.WorkItemType);
            string? title = Normalize(item.Spec.Title);
            int? tfsId = item.Id.TfsId;

            if (tfsId is null)
            {
                if (effectiveProject is null)
                {
                    issues.Add(CreateIssue(
                        $"Work item '{reference}' must resolve a project before it can be created.",
                        $"{reference}.project"));
                }

                if (workItemType is null)
                {
                    issues.Add(CreateIssue(
                        $"Work item '{reference}' must resolve a type before it can be created.",
                        $"{reference}.type"));
                }

                if (title is null)
                {
                    issues.Add(CreateIssue(
                        $"Work item '{reference}' must declare a title before it can be created.",
                        $"{reference}.title"));
                }
            }

            string? descriptionHtml = RenderDescription(item, canonicalizer, issues);
            IReadOnlyList<WorkItemPatchOperation> operations = tfsId is null
                ? WorkItemPatchBuilder.BuildCreate(item.Spec, descriptionHtml)
                : BuildUpdateOperations(item.Spec, descriptionHtml);

            planItems.Add(new SyncPlanItem
            {
                Reference = reference,
                LocalId = item.Id.LocalId,
                Depth = depth,
                ParentReference = parentReference,
                ParentId = item.Parent?.Id,
                Project = effectiveProject,
                TfsId = tfsId,
                WorkItemType = workItemType,
                Title = title,
                DescriptionHtml = descriptionHtml,
                Links = item.Links,
                LinkTypes = BuildLinkTypes(item),
                TagsDeclared = item.DeclaresTags || item.Spec.Tags.Count > 0,
                Tags = item.Spec.Tags,
                ClearsParent = item.ClearsParent,
                Reconcile = item.Reconcile,
                Operations = operations,
                ManifestDirectory = normalizedManifestDirectory,
                DescriptionBaseDirectory = !string.IsNullOrWhiteSpace(item.Spec.DescriptionFile)
                    ? Path.GetDirectoryName(Path.GetFullPath(item.Spec.DescriptionFile))
                    : normalizedManifestDirectory,
                Attachments = item.Spec.Attachments,
            });
        }
    }

    private static List<int> OrderByDependencies(
        List<(ResolvedWorkItem Item, string Reference)> declarationOrder)
    {
        int count = declarationOrder.Count;
        Dictionary<string, int> indexByLocalId = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int index = 0; index < count; index++)
        {
            if (declarationOrder[index].Item.Id.LocalId is { } localId)
            {
                indexByLocalId[localId] = index;
            }
        }

        int[] indegree = new int[count];
        List<int>[] dependents = new List<int>[count];
        for (int index = 0; index < count; index++)
        {
            dependents[index] = [];
        }

        for (int dependent = 0; dependent < count; dependent++)
        {
            ResolvedWorkItem item = declarationOrder[dependent].Item;
            HashSet<int> dependencies = [];

            if (item.Parent?.LocalId is { } parentLocalId
                && indexByLocalId.TryGetValue(parentLocalId, out int parentIndex)
                && parentIndex != dependent)
            {
                dependencies.Add(parentIndex);
            }

            foreach (WorkItemLink link in item.Links)
            {
                if (link.TargetLocalId is { } targetLocalId
                    && indexByLocalId.TryGetValue(targetLocalId, out int targetIndex)
                    && targetIndex != dependent)
                {
                    dependencies.Add(targetIndex);
                }
            }

            indegree[dependent] = dependencies.Count;
            foreach (int dependency in dependencies)
            {
                dependents[dependency].Add(dependent);
            }
        }

        List<int> order = new List<int>(count);
        bool[] emitted = new bool[count];
        for (int step = 0; step < count; step++)
        {
            int next = FindNext();
            if (next < 0)
            {
                // Parent cycles already failed validation. A remaining cycle can only come from
                // non-parent links, which the executor resolves through its deferred second pass.
                // Never break the cycle on a child whose local parent has not been emitted yet.
                next = FindBreakCandidate();
            }

            if (next < 0)
            {
                next = Array.FindIndex(emitted, static value => !value);
            }

            emitted[next] = true;
            order.Add(next);
            foreach (int dependent in dependents[next])
            {
                if (indegree[dependent] > 0)
                {
                    indegree[dependent]--;
                }
            }
        }

        return order;

        int FindNext()
        {
            for (int index = 0; index < count; index++)
            {
                if (!emitted[index] && indegree[index] == 0)
                {
                    return index;
                }
            }

            return -1;
        }

        int FindBreakCandidate()
        {
            for (int index = 0; index < count; index++)
            {
                if (emitted[index])
                {
                    continue;
                }

                string? parentLocalId = declarationOrder[index].Item.Parent?.LocalId;
                if (parentLocalId is null
                    || !indexByLocalId.TryGetValue(parentLocalId, out int parentIndex)
                    || parentIndex == index
                    || emitted[parentIndex])
                {
                    return index;
                }
            }

            return -1;
        }
    }

    private static FrozenSet<string> BuildLinkTypes(ResolvedWorkItem item)
    {
        HashSet<string> types = new(item.DeclaredLinkTypes, StringComparer.OrdinalIgnoreCase);
        foreach (WorkItemLink link in item.Links)
        {
            types.Add(link.RelationType);
        }

        return types.ToFrozenSet(StringComparer.OrdinalIgnoreCase);
    }

    private static IReadOnlyList<WorkItemPatchOperation> BuildUpdateOperations(
        WorkItemSpec spec,
        string? descriptionHtml) =>
        [
            .. WorkItemPatchBuilder
                .BuildUpdate(spec, descriptionHtml)
                .Where(static operation =>
                    !string.Equals(operation.Path, WorkItemPatchOperation.FieldPath(WorkItemFields.Tags), StringComparison.OrdinalIgnoreCase)),
        ];

    private static void DetectParentCycles(
        IReadOnlyList<(ResolvedWorkItem Item, string Reference)> declarationOrder,
        Dictionary<string, ResolvedWorkItem> byLocalId,
        List<ValidationIssue> issues)
    {
        Dictionary<string, int> state = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        List<string> chain = [];

        foreach ((ResolvedWorkItem item, _) in declarationOrder)
        {
            if (item.Id.LocalId is { } localId)
            {
                Visit(localId);
            }
        }

        void Visit(string localId)
        {
            if (state.TryGetValue(localId, out int status))
            {
                if (status == Visiting)
                {
                    ReportCycle(localId);
                }

                return;
            }

            state[localId] = Visiting;
            chain.Add(localId);

            ResolvedWorkItem item = byLocalId[localId];
            if (item.Parent?.LocalId is { } parentLocalId)
            {
                if (string.Equals(parentLocalId, localId, StringComparison.OrdinalIgnoreCase))
                {
                    ReportCycle(localId);
                }
                else if (byLocalId.ContainsKey(parentLocalId))
                {
                    Visit(parentLocalId);
                }
            }

            chain.RemoveAt(chain.Count - 1);
            state[localId] = Visited;
        }

        void ReportCycle(string repeatedKey)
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
    }

    private static void ValidateParentConfiguration(
        ResolvedWorkItem item,
        string key,
        Dictionary<string, ResolvedWorkItem> byLocalId,
        List<ValidationIssue> issues)
    {
        if (item.Parent?.LocalId is { } parentLocalId && !byLocalId.ContainsKey(parentLocalId))
        {
            issues.Add(new ValidationIssue
            {
                Severity = ValidationSeverity.Error,
                Code = ValidationCodes.UnknownParent,
                Message = $"Work item '{key}' references unknown parent local id '{parentLocalId}'.",
                Location = $"{key}.links.parent",
            });
        }

        if (item.Parent?.Id is <= 0)
        {
            issues.Add(new ValidationIssue
            {
                Severity = ValidationSeverity.Error,
                Code = ValidationCodes.InvalidLinkTargetId,
                Message = $"Work item '{key}' declares an invalid parent id '{item.Parent.Id}'.",
                Location = $"{key}.links.parent",
            });
        }
    }

    private static void ValidateLinkConfiguration(
        ResolvedWorkItem item,
        string key,
        Dictionary<string, ResolvedWorkItem> byLocalId,
        List<ValidationIssue> issues)
    {
        foreach (WorkItemLink link in item.Links)
        {
            if (link.TargetLocalId is { } targetLocalId)
            {
                if (string.Equals(targetLocalId, item.Id.LocalId, StringComparison.OrdinalIgnoreCase))
                {
                    issues.Add(new ValidationIssue
                    {
                        Severity = ValidationSeverity.Error,
                        Code = ValidationCodes.SelfLink,
                        Message = $"Work item '{key}' links to itself through local id '{targetLocalId}'.",
                        Location = $"{key}.links",
                    });
                }
                else if (!byLocalId.ContainsKey(targetLocalId))
                {
                    issues.Add(new ValidationIssue
                    {
                        Severity = ValidationSeverity.Error,
                        Code = ValidationCodes.UnknownLinkTarget,
                        Message = $"Work item '{key}' references unknown link target local id '{targetLocalId}'.",
                        Location = $"{key}.links",
                    });
                }
            }

            if (link.TargetId is <= 0)
            {
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Error,
                    Code = ValidationCodes.InvalidLinkTargetId,
                    Message = $"Work item '{key}' declares an invalid link target id '{link.TargetId}'.",
                    Location = $"{key}.links",
                });
            }
        }
    }

    private static string CreateReference(ResolvedWorkItem item, int index) =>
        item.Id.LocalId
            ?? (item.Id.TfsId is { } tfsId ? $"#{tfsId}" : $"item[{index}]");

    private static string? RenderDescription(
        ResolvedWorkItem item,
        IDescriptionCanonicalizer canonicalizer,
        List<ValidationIssue> issues)
    {
        string? markdown = item.Spec.EffectiveDescription;
        if (markdown is null && !string.IsNullOrWhiteSpace(item.Spec.DescriptionFile))
        {
            try
            {
                markdown = File.ReadAllText(item.Spec.DescriptionFile);
            }
            catch (IOException exception)
            {
                issues.Add(CreateDescriptionIssue(CreateReference(item, 0), item.Spec.DescriptionFile, exception.Message));
                return null;
            }
            catch (UnauthorizedAccessException exception)
            {
                issues.Add(CreateDescriptionIssue(CreateReference(item, 0), item.Spec.DescriptionFile, exception.Message));
                return null;
            }
        }

        if (markdown is null)
        {
            return null;
        }

        HtmlStyleProfile profile = HtmlStyleProfileParser.ParseOrDefault(item.Spec.HtmlProfile);
        return canonicalizer.Canonicalize(markdown, profile);
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static ValidationIssue CreateDescriptionIssue(string key, string path, string message) => new()
    {
        Severity = ValidationSeverity.Error,
        Code = ValidationCodes.DescriptionFileUnreadable,
        Message = $"Description file '{path}' could not be read: {message}",
        Location = $"{key}.descriptionFile",
    };

    private static ValidationIssue CreateIssue(string message, string location) => new()
    {
        Severity = ValidationSeverity.Error,
        Code = ValidationCodes.MissingRequiredValue,
        Message = message,
        Location = location,
    };
}
