using TfsSync.Core.Application.Api;
using TfsSync.Core.Application.Html;

namespace TfsSync.Core.Application.Sync;

/// <summary>
/// Turns a flat resolved manifest into a deterministic, parent-first sync plan.
/// </summary>
public static class SyncPlanner
{
    private const int Visiting = 1;

    /// <summary>
    /// Creates a sync plan for <paramref name="items"/>.
    /// </summary>
    /// <param name="items">The resolved work items in declaration order.</param>
    /// <param name="project">
    /// An optional project override applied to every item; when omitted, each item uses the project
    /// inherited from the manifest defaults.
    /// </param>
    /// <param name="canonicalizer">The renderer that converts Markdown descriptions to canonical HTML.</param>
    /// <returns>A successful result with the execution plan, or a failed result describing invalid input.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="items"/> or <paramref name="canonicalizer"/> is <see langword="null"/>.
    /// </exception>
    public static Result<SyncPlan> Create(
        IReadOnlyList<ResolvedWorkItem> items,
        string? project,
        IDescriptionCanonicalizer canonicalizer)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(canonicalizer);

        string? projectOverride = string.IsNullOrWhiteSpace(project) ? null : project.Trim();
        List<ValidationIssue> issues = [];
        Dictionary<string, ResolvedWorkItem> byLocalId = new Dictionary<string, ResolvedWorkItem>(StringComparer.OrdinalIgnoreCase);
        List<(ResolvedWorkItem Item, string Key)> declarationOrder = new List<(ResolvedWorkItem, string)>(items.Count);

        for (int index = 0; index < items.Count; index++)
        {
            ResolvedWorkItem item = items[index];
            string key = CreateDisplayKey(item, index);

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

        foreach ((ResolvedWorkItem item, string key) in declarationOrder)
        {
            ValidateParentConfiguration(item, key, byLocalId, issues);
        }

        if (issues.Count > 0)
        {
            return Result.Fail<SyncPlan>(issues);
        }

        List<SyncPlanItem> planItems = new List<SyncPlanItem>(declarationOrder.Count);
        Dictionary<string, int> depths = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, int> state = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        List<string> chain = [];

        foreach ((ResolvedWorkItem item, string key) in declarationOrder)
        {
            Visit(item, key);
        }

        return issues.Count == 0
            ? Result.Ok(new SyncPlan(planItems))
            : Result.Fail<SyncPlan>(issues);

        int Visit(ResolvedWorkItem item, string key)
        {
            if (depths.TryGetValue(key, out int knownDepth))
            {
                return knownDepth;
            }

            if (state.TryGetValue(key, out int status))
            {
                if (status == Visiting)
                {
                    ReportCycle(key);
                }

                return 0;
            }

            state[key] = Visiting;
            chain.Add(key);

            string? parentKey = null;
            int depth = 0;

            if (item.Parent?.LocalId is { } parentLocalId)
            {
                if (string.Equals(parentLocalId, key, StringComparison.OrdinalIgnoreCase))
                {
                    ReportCycle(key);
                }
                else if (byLocalId.TryGetValue(parentLocalId, out ResolvedWorkItem? parent))
                {
                    parentKey = parent.Id.LocalId;
                    depth = Visit(parent, parentKey!) + 1;
                }
            }

            chain.RemoveAt(chain.Count - 1);
            state[key] = 2;
            depths[key] = depth;
            AddPlanItem(item, key, depth, parentKey);
            return depth;
        }

        void AddPlanItem(ResolvedWorkItem item, string key, int depth, string? parentKey)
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
                        $"Work item '{key}' must resolve a project before it can be created.",
                        $"{key}.project"));
                }

                if (workItemType is null)
                {
                    issues.Add(CreateIssue(
                        $"Work item '{key}' must resolve a type before it can be created.",
                        $"{key}.type"));
                }

                if (title is null)
                {
                    issues.Add(CreateIssue(
                        $"Work item '{key}' must declare a title before it can be created.",
                        $"{key}.title"));
                }
            }

            string? descriptionHtml = RenderDescription(item, canonicalizer, issues);
            IReadOnlyList<WorkItemPatchOperation> operations = tfsId is null
                ? WorkItemPatchBuilder.BuildCreate(item.Spec, descriptionHtml)
                : WorkItemPatchBuilder.BuildUpdate(item.Spec, descriptionHtml);

            planItems.Add(new SyncPlanItem
            {
                Key = key,
                Depth = depth,
                ParentKey = parentKey,
                ParentId = item.Parent?.Id,
                Project = effectiveProject,
                Id = tfsId,
                WorkItemType = workItemType,
                Title = title,
                DescriptionHtml = descriptionHtml,
                Links = item.Links,
                Operations = operations,
            });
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

    private static string CreateDisplayKey(ResolvedWorkItem item, int index) =>
        item.Id.LocalId
            ?? (item.Id.TfsId is { } tfsId ? $"#{tfsId}" : $"item[{index}]");

    private static string? RenderDescription(
        ResolvedWorkItem item,
        IDescriptionCanonicalizer canonicalizer,
        List<ValidationIssue> issues)
    {
        string? markdown = item.Spec.Description;
        if (markdown is null && !string.IsNullOrWhiteSpace(item.Spec.DescriptionFile))
        {
            try
            {
                markdown = File.ReadAllText(item.Spec.DescriptionFile);
            }
            catch (IOException exception)
            {
                issues.Add(CreateDescriptionIssue(CreateDisplayKey(item, 0), item.Spec.DescriptionFile, exception.Message));
                return null;
            }
            catch (UnauthorizedAccessException exception)
            {
                issues.Add(CreateDescriptionIssue(CreateDisplayKey(item, 0), item.Spec.DescriptionFile, exception.Message));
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
