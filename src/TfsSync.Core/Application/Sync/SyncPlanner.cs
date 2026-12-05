using TfsSync.Core.Application.Api;
using TfsSync.Core.Application.Html;

namespace TfsSync.Core.Application.Sync;

/// <summary>
/// Turns a flat resolved manifest into a deterministic, parent-first sync plan.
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
        List<ValidationIssue> issues = new List<ValidationIssue>();
        Dictionary<string, ResolvedWorkItem> byKey = new Dictionary<string, ResolvedWorkItem>(StringComparer.OrdinalIgnoreCase);
        List<ResolvedWorkItem> declarationOrder = new List<ResolvedWorkItem>(items.Count);

        foreach (ResolvedWorkItem item in items)
        {
            if (string.IsNullOrWhiteSpace(item.Key))
            {
                issues.Add(CreateIssue("A work item key must not be blank.", "items"));
                continue;
            }

            if (!byKey.TryAdd(item.Key, item))
            {
                issues.Add(new ValidationIssue
                {
                    Severity = ValidationSeverity.Error,
                    Code = ValidationCodes.DuplicateWorkItemKey,
                    Message = $"Work item key '{item.Key}' is declared more than once.",
                    Location = item.Key,
                });
                continue;
            }

            declarationOrder.Add(item);
        }

        foreach (ResolvedWorkItem item in declarationOrder)
        {
            ValidateParentConfiguration(item, byKey, issues);
        }

        if (issues.Count > 0)
        {
            return Result.Fail<SyncPlan>(issues);
        }

        List<SyncPlanItem> planItems = new List<SyncPlanItem>(declarationOrder.Count);
        Dictionary<string, int> depths = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, int> state = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        List<string> chain = new List<string>();

        foreach (ResolvedWorkItem item in declarationOrder)
        {
            Visit(item.Key);
        }

        return issues.Count == 0
            ? Result.Ok(new SyncPlan(planItems))
            : Result.Fail<SyncPlan>(issues);

        int Visit(string key)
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

            ResolvedWorkItem item = byKey[key];
            string? parentKey = Normalize(item.ParentKey);
            string? canonicalParent = null;
            int depth = 0;

            if (parentKey is not null)
            {
                if (string.Equals(parentKey, key, StringComparison.OrdinalIgnoreCase))
                {
                    ReportCycle(key);
                }
                else if (byKey.TryGetValue(parentKey, out ResolvedWorkItem? parent))
                {
                    canonicalParent = parent.Key;
                    depth = Visit(parent.Key) + 1;
                }
            }

            chain.RemoveAt(chain.Count - 1);
            state[key] = Visited;
            depths[key] = depth;
            AddPlanItem(item, depth, canonicalParent);
            return depth;
        }

        void AddPlanItem(ResolvedWorkItem item, int depth, string? parentKey)
        {
            string? effectiveProject = projectOverride ?? Normalize(item.Project);
            string? workItemType = Normalize(item.Spec.WorkItemType);
            string? title = Normalize(item.Spec.Title);

            if (item.Id is null)
            {
                if (effectiveProject is null)
                {
                    issues.Add(CreateIssue(
                        $"Work item '{item.Key}' must resolve a project before it can be created.",
                        $"{item.Key}.project"));
                }

                if (workItemType is null)
                {
                    issues.Add(CreateIssue(
                        $"Work item '{item.Key}' must resolve a type before it can be created.",
                        $"{item.Key}.type"));
                }

                if (title is null)
                {
                    issues.Add(CreateIssue(
                        $"Work item '{item.Key}' must declare a title before it can be created.",
                        $"{item.Key}.title"));
                }
            }

            string? descriptionHtml = RenderDescription(item, canonicalizer, issues);
            IReadOnlyList<WorkItemPatchOperation> operations = item.Id is null
                ? WorkItemPatchBuilder.BuildCreate(item.Spec, descriptionHtml)
                : WorkItemPatchBuilder.BuildUpdate(item.Spec, descriptionHtml);

            planItems.Add(new SyncPlanItem
            {
                Key = item.Key,
                Depth = depth,
                ParentKey = parentKey,
                ParentId = item.ParentId,
                Project = effectiveProject,
                Id = item.Id,
                WorkItemType = workItemType,
                Title = title,
                DescriptionHtml = descriptionHtml,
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
        Dictionary<string, ResolvedWorkItem> byKey,
        List<ValidationIssue> issues)
    {
        string? parentKey = Normalize(item.ParentKey);

        if (parentKey is not null && item.ParentId is not null)
        {
            issues.Add(new ValidationIssue
            {
                Severity = ValidationSeverity.Error,
                Code = ValidationCodes.ParentConflict,
                Message = $"Work item '{item.Key}' declares both parent '{parentKey}' and parentId '{item.ParentId}'; choose one.",
                Location = $"{item.Key}.parent",
            });
        }

        if (item.ParentId is <= 0)
        {
            issues.Add(new ValidationIssue
            {
                Severity = ValidationSeverity.Error,
                Code = ValidationCodes.InvalidParentId,
                Message = $"Work item '{item.Key}' declares an invalid parentId '{item.ParentId}'.",
                Location = $"{item.Key}.parentId",
            });
        }

        if (parentKey is not null && !byKey.ContainsKey(parentKey))
        {
            issues.Add(new ValidationIssue
            {
                Severity = ValidationSeverity.Error,
                Code = ValidationCodes.UnknownParent,
                Message = $"Work item '{item.Key}' references unknown parent key '{parentKey}'.",
                Location = $"{item.Key}.parent",
            });
        }
    }

    private static string? RenderDescription(
        ResolvedWorkItem item,
        IDescriptionCanonicalizer canonicalizer,
        List<ValidationIssue> issues)
    {
        string? markdown = item.Spec.DescriptionMarkdown;
        if (markdown is null && !string.IsNullOrWhiteSpace(item.Spec.DescriptionFile))
        {
            try
            {
                markdown = File.ReadAllText(item.Spec.DescriptionFile);
            }
            catch (IOException exception)
            {
                issues.Add(CreateDescriptionIssue(item.Key, item.Spec.DescriptionFile, exception.Message));
                return null;
            }
            catch (UnauthorizedAccessException exception)
            {
                issues.Add(CreateDescriptionIssue(item.Key, item.Spec.DescriptionFile, exception.Message));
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
