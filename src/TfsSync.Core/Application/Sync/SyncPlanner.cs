using TfsSync.Core.Application.Api;
using TfsSync.Core.Application.Html;
using TfsSync.Core.Domain;

namespace TfsSync.Core.Application.Sync;

/// <summary>
/// Flattens a resolved manifest into a deterministic, parent-first sync plan.
/// </summary>
public static class SyncPlanner
{
    /// <summary>
    /// Creates a sync plan for <paramref name="items"/>.
    /// </summary>
    /// <param name="items">The resolved root work items.</param>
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
        var planItems = new List<SyncPlanItem>(items.Count);
        var issues = new List<ValidationIssue>();
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (ResolvedWorkItem item in items)
        {
            AddItem(item, parentKey: null, depth: 0, projectOverride, canonicalizer, planItems, keys, issues);
        }

        return issues.Count == 0
            ? Result.Ok(new SyncPlan(planItems))
            : Result.Fail<SyncPlan>(issues);
    }

    private static void AddItem(
        ResolvedWorkItem item,
        string? parentKey,
        int depth,
        string? projectOverride,
        IDescriptionCanonicalizer canonicalizer,
        List<SyncPlanItem> planItems,
        HashSet<string> keys,
        List<ValidationIssue> issues)
    {
        if (string.IsNullOrWhiteSpace(item.Key))
        {
            issues.Add(CreateIssue("A work item key must not be blank.", parentKey ?? "items"));
            return;
        }

        if (!keys.Add(item.Key))
        {
            issues.Add(new ValidationIssue
            {
                Severity = ValidationSeverity.Error,
                Code = ValidationCodes.DuplicateWorkItemKey,
                Message = $"Work item key '{item.Key}' is declared more than once.",
                Location = item.Key,
            });
            return;
        }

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
            Project = effectiveProject,
            Id = item.Id,
            WorkItemType = workItemType,
            Title = title,
            DescriptionHtml = descriptionHtml,
            Operations = operations,
        });

        foreach (ResolvedWorkItem child in item.Children)
        {
            AddItem(child, item.Key, depth + 1, projectOverride, canonicalizer, planItems, keys, issues);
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
