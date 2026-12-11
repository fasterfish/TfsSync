using System.Globalization;

namespace TfsSync.Core.Application.Sync;

/// <summary>
/// Restricts a <see cref="SyncPlan"/> to the items named by <c>apply --only</c> and validates that the
/// selected subset has no unmet creation dependencies.
/// </summary>
public static class SyncPlanSelector
{
    private const string SelectorLocation = "--only";

    /// <summary>
    /// Selects the plan items named by <paramref name="rawSelectors"/>.
    /// </summary>
    /// <param name="plan">The full plan produced by <see cref="SyncPlanner"/>.</param>
    /// <param name="rawSelectors">
    /// The <c>--only</c> values. Each entry may contain comma-separated local ids, references, or
    /// numeric TFS ids (optionally prefixed with <c>#</c>).
    /// </param>
    /// <param name="includeChildren">
    /// A value indicating whether in-manifest descendants of the selected items are included.
    /// </param>
    /// <returns>
    /// A successful result with the plan restricted to the selected items in the original
    /// topological order, or a failed result describing invalid selectors or missing dependencies.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="plan"/> or <paramref name="rawSelectors"/> is <see langword="null"/>.
    /// </exception>
    public static Result<SyncPlan> Select(
        SyncPlan plan,
        IReadOnlyList<string> rawSelectors,
        bool includeChildren = false)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(rawSelectors);

        List<ValidationIssue> issues = [];
        List<string> tokens = [];
        foreach (string raw in rawSelectors)
        {
            if (raw is null)
            {
                issues.Add(CreateIssue("Option '--only' requires non-empty work item ids."));
                continue;
            }

            foreach (string part in raw.Split(','))
            {
                string token = part.Trim();
                if (token.Length == 0)
                {
                    issues.Add(CreateIssue("Option '--only' requires non-empty work item ids."));
                }
                else
                {
                    tokens.Add(token);
                }
            }
        }

        if (tokens.Count == 0)
        {
            if (issues.Count == 0)
            {
                issues.Add(CreateIssue("Option '--only' requires at least one work item id."));
            }

            return Result.Fail<SyncPlan>(issues);
        }

        HashSet<SyncPlanItem> selected = [];
        foreach (string token in tokens)
        {
            bool matched = false;
            foreach (SyncPlanItem item in plan.Items)
            {
                if (Matches(item, token))
                {
                    selected.Add(item);
                    matched = true;
                }
            }

            if (!matched)
            {
                issues.Add(CreateIssue($"Option '--only' selector '{token}' does not match any manifest item."));
            }
        }

        if (issues.Count > 0)
        {
            return Result.Fail<SyncPlan>(issues);
        }

        if (includeChildren)
        {
            ExpandChildren(plan, selected);
        }

        HashSet<string> createLocalIds = new(StringComparer.OrdinalIgnoreCase);
        foreach (SyncPlanItem item in plan.Items)
        {
            if (item.Operation == SyncOperationKind.Create && item.LocalId is { } localId)
            {
                createLocalIds.Add(localId);
            }
        }

        HashSet<string> selectedLocalIds = new(StringComparer.OrdinalIgnoreCase);
        foreach (SyncPlanItem item in selected)
        {
            if (item.LocalId is { } localId)
            {
                selectedLocalIds.Add(localId);
            }
        }

        foreach (SyncPlanItem item in plan.Items)
        {
            if (!selected.Contains(item))
            {
                continue;
            }

            if (item.ParentReference is { } parentLocal
                && createLocalIds.Contains(parentLocal)
                && !selectedLocalIds.Contains(parentLocal))
            {
                issues.Add(CreateIssue(
                    $"Selected item '{item.Reference}' requires the uncreated parent '{parentLocal}'; "
                    + "include it in --only or use --with-children."));
            }

            foreach (WorkItemLink link in item.Links)
            {
                if (link.TargetLocalId is { } targetLocal
                    && createLocalIds.Contains(targetLocal)
                    && !selectedLocalIds.Contains(targetLocal))
                {
                    issues.Add(CreateIssue(
                        $"Selected item '{item.Reference}' requires the uncreated link target '{targetLocal}'; "
                        + "include it in --only or use --with-children."));
                }
            }
        }

        if (issues.Count > 0)
        {
            return Result.Fail<SyncPlan>(issues);
        }

        List<SyncPlanItem> selectedItems = [.. plan.Items.Where(selected.Contains)];
        return Result.Ok(new SyncPlan(selectedItems));
    }

    private static void ExpandChildren(SyncPlan plan, HashSet<SyncPlanItem> selected)
    {
        bool added = true;
        while (added)
        {
            added = false;
            HashSet<string> localIds = new(StringComparer.OrdinalIgnoreCase);
            HashSet<int> tfsIds = [];
            foreach (SyncPlanItem item in selected)
            {
                if (item.LocalId is { } localId)
                {
                    localIds.Add(localId);
                }

                if (item.TfsId is { } tfsId)
                {
                    tfsIds.Add(tfsId);
                }
            }

            foreach (SyncPlanItem item in plan.Items)
            {
                if (selected.Contains(item))
                {
                    continue;
                }

                bool child =
                    (item.ParentReference is { } parentLocal && localIds.Contains(parentLocal))
                    || (item.ParentId is { } parentId && tfsIds.Contains(parentId));
                if (child)
                {
                    selected.Add(item);
                    added = true;
                }
            }
        }
    }

    private static bool Matches(SyncPlanItem item, string token)
    {
        if (item.LocalId is { } localId && string.Equals(localId, token, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (string.Equals(item.Reference, token, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return TryParseTfsId(token, out int tfsId) && item.TfsId == tfsId;
    }

    private static bool TryParseTfsId(string token, out int tfsId)
    {
        string candidate = token.StartsWith('#') ? token[1..] : token;
        return int.TryParse(
            candidate,
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out tfsId)
            && tfsId > 0;
    }

    private static ValidationIssue CreateIssue(string message) => new()
    {
        Severity = ValidationSeverity.Error,
        Code = ValidationCodes.InvalidSchema,
        Message = message,
        Location = SelectorLocation,
    };
}
