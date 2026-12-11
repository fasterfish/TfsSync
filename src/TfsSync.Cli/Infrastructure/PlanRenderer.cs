using System.Globalization;
using System.Net;
using System.Text;
using TfsSync.Core.Application.Html;
using TfsSync.Core.Application.Sync;

namespace TfsSync.Cli.Infrastructure;

/// <summary>
/// Renders a <see cref="SyncPlan"/> as a deterministic tree with explicit create, update, and link markers.
/// </summary>
internal static class PlanRenderer
{
    /// <summary>
    /// Writes <paramref name="plan"/> to <paramref name="console"/>.
    /// </summary>
    /// <param name="console">The target console.</param>
    /// <param name="plan">The plan to render.</param>
    public static void Write(IAnsiConsole console, SyncPlan plan)
    {
        ArgumentNullException.ThrowIfNull(console);
        ArgumentNullException.ThrowIfNull(plan);

        Tree tree = new Tree("[bold]Sync plan[/]");
        Dictionary<string, TreeNode> nodes = new Dictionary<string, TreeNode>(StringComparer.OrdinalIgnoreCase);

        foreach (SyncPlanItem item in plan.Items)
        {
            string operation = item.Operation == SyncOperationKind.Create
                ? "[green]CREATE[/]"
                : "[yellow]UPDATE[/]";

            StringBuilder label = new StringBuilder()
                .Append(operation)
                .Append(" [bold]")
                .Append(Markup.Escape(item.Reference))
                .Append("[/]");

            if (!string.IsNullOrWhiteSpace(item.Title))
            {
                label.Append(' ').Append(Markup.Escape(item.Title));
            }

            TreeNode node = FindParent(item, nodes) is { } parent
                ? parent.AddNode(label.ToString())
                : tree.AddNode(label.ToString());

            nodes[item.Reference] = node;

            if (item.ParentReference is { } parentReference)
            {
                node.AddNode($"[grey]PARENT -> {Markup.Escape(parentReference)}[/]");
            }
            else if (item.ParentId is { } parentId)
            {
                node.AddNode($"[grey]PARENT -> #{parentId}[/]");
            }
            else if (item.ClearsParent)
            {
                node.AddNode("[grey]PARENT -> (detach)[/]");
            }

            foreach (WorkItemLink link in item.Links)
            {
                ReconcileMode mode = item.Reconcile.GetLink(link.RelationType);
                string policy = mode == ReconcileMode.Replace ? "(replace)" : "(append)";
                node.AddNode(
                    $"[grey]LINK {Markup.Escape(ShortRelationType(link.RelationType))} {policy} -> {FormatTarget(link)}[/]");
            }

            foreach (string relationType in item.LinkTypes.OrderBy(static type => type, StringComparer.OrdinalIgnoreCase))
            {
                if (item.Links.Any(link => string.Equals(link.RelationType, relationType, StringComparison.OrdinalIgnoreCase))
                    || item.Reconcile.GetLink(relationType) != ReconcileMode.Replace)
                {
                    continue;
                }

                node.AddNode(
                    $"[grey]LINK {Markup.Escape(ShortRelationType(relationType))} (replace) -> (none)[/]");
            }

            if (item.TagsDeclared)
            {
                ReconcileMode mode = item.Reconcile.GetField(WorkItemFields.Tags);
                string tags = item.Tags.Count == 0 ? "(none)" : string.Join("; ", item.Tags);
                node.AddNode(
                    $"[grey]TAGS {(mode == ReconcileMode.Replace ? "replace" : "append")}: {Markup.Escape(tags)}[/]");
            }

            foreach (WorkItemAttachment attachment in item.Attachments)
            {
                node.AddNode($"[grey]ATTACH {Markup.Escape(attachment.EffectiveFileName)}[/]");
            }

            foreach (string source in MarkdownImageRewriter.ExtractLocalImageSourcesFromHtml(item.DescriptionHtml))
            {
                node.AddNode($"[grey]IMAGE {Markup.Escape(source)}[/]");
            }
        }

        console.Write(tree);
        console.MarkupLine(
            $"[grey]{plan.CreateCount} create(s), {plan.UpdateCount} update(s), "
            + $"{plan.LinkCount} link(s).[/]");
    }

    /// <summary>
    /// Writes an online dry-run evaluation as a deterministic tree with explicit action markers.
    /// </summary>
    /// <param name="console">The target console.</param>
    /// <param name="evaluation">The read-only online evaluation to render.</param>
    public static void WriteOnline(IAnsiConsole console, OnlinePlanEvaluation evaluation)
    {
        ArgumentNullException.ThrowIfNull(console);
        ArgumentNullException.ThrowIfNull(evaluation);

        Tree tree = new Tree("[bold]Online dry run[/]");
        Dictionary<string, TreeNode> nodes = new Dictionary<string, TreeNode>(StringComparer.OrdinalIgnoreCase);

        foreach (OnlinePlanItem evaluated in evaluation.Items)
        {
            SyncPlanItem item = evaluated.PlanItem;
            StringBuilder label = new StringBuilder()
                .Append(FormatAction(evaluated.Action))
                .Append(" [bold]")
                .Append(Markup.Escape(item.Reference))
                .Append("[/]");

            if (!string.IsNullOrWhiteSpace(item.Title))
            {
                label.Append(' ').Append(Markup.Escape(item.Title));
            }

            TreeNode node = FindParent(item, nodes) is { } parent
                ? parent.AddNode(label.ToString())
                : tree.AddNode(label.ToString());

            nodes[item.Reference] = node;

            if (evaluated.Action == OnlinePlanAction.Error)
            {
                node.AddNode($"[red]ERROR {Markup.Escape(evaluated.ErrorMessage ?? "Unknown error")}[/]");
                continue;
            }

            if (evaluated.FieldChanges.Count > 0)
            {
                foreach (OnlineFieldChange change in evaluated.FieldChanges)
                {
                    node.AddNode(FormatFieldChange(evaluated.Action, change));
                }
            }
            else if (evaluated.ChangedFields.Count > 0)
            {
                node.AddNode($"[grey]FIELDS {Markup.Escape(string.Join(", ", evaluated.ChangedFields))}[/]");
            }

            if (evaluated.ParentDiff is { } parentDiff)
            {
                node.AddNode($"[grey]{FormatParentDiff(parentDiff)}[/]");
            }

            foreach (OnlineLinkChange change in evaluated.LinkChanges)
            {
                string sign = change.Kind == OnlineLinkChangeKind.Add ? "+" : "-";
                node.AddNode(
                    $"[grey]{sign} {Markup.Escape(ShortRelationType(change.RelationType))} -> {Markup.Escape(change.Target)}[/]");
            }

            foreach (string fileName in evaluated.AttachmentsToAdd)
            {
                node.AddNode($"[grey]+ ATTACH {Markup.Escape(fileName)}[/]");
            }
        }

        console.Write(tree);
        console.MarkupLine(
            $"[grey]{evaluation.CreateCount} create(s), {evaluation.UpdateCount} update(s), "
            + $"{evaluation.UnchangedCount} unchanged, {evaluation.ErrorCount} error(s).[/]");
    }

    private static TreeNode? FindParent(SyncPlanItem item, Dictionary<string, TreeNode> nodes)
    {
        if (item.ParentReference is { } parentReference
            && nodes.TryGetValue(parentReference, out TreeNode? localParent))
        {
            return localParent;
        }

        return item.ParentId is { } parentId
            && nodes.TryGetValue("#" + parentId.ToString(CultureInfo.InvariantCulture), out TreeNode? numericParent)
                ? numericParent
                : null;
    }

    private static string FormatFieldChange(OnlinePlanAction action, OnlineFieldChange change)
    {
        string? current = change.CurrentValue;
        string? desired = change.DesiredValue;
        if (string.Equals(change.Field, WorkItemFields.Description, StringComparison.OrdinalIgnoreCase))
        {
            string currentText = StripHtml(current);
            string desiredText = StripHtml(desired);
            if (string.Equals(currentText, desiredText, StringComparison.Ordinal))
            {
                current = currentText;
                desired = "(HTML changed)";
            }
            else
            {
                current = currentText;
                desired = desiredText;
            }
        }

        string field = Markup.Escape(change.Field);
        return action == OnlinePlanAction.Create
            ? $"[grey]FIELD {field}: {FormatPreview(desired)}[/]"
            : $"[grey]FIELD {field}: {FormatPreview(current)} -> {FormatPreview(desired)}[/]";
    }

    private static string FormatPreview(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "(none)";
        }

        string collapsed = CollapseWhitespace(value);
        if (collapsed.Length == 0)
        {
            return "(none)";
        }

        if (collapsed.Length > 60)
        {
            collapsed = string.Concat(collapsed.AsSpan(0, 57), "...");
        }

        return Markup.Escape(collapsed);
    }

    private static string StripHtml(string? html)
    {
        if (string.IsNullOrEmpty(html))
        {
            return string.Empty;
        }

        StringBuilder text = new StringBuilder(html.Length);
        bool insideTag = false;
        foreach (char character in html)
        {
            if (character == '<')
            {
                insideTag = true;
                text.Append(' ');
                continue;
            }

            if (character == '>' && insideTag)
            {
                insideTag = false;
                continue;
            }

            if (!insideTag)
            {
                text.Append(character);
            }
        }

        return CollapseWhitespace(WebUtility.HtmlDecode(text.ToString()));
    }

    private static string CollapseWhitespace(string value)
    {
        StringBuilder collapsed = new StringBuilder(value.Length);
        bool pendingSpace = false;
        foreach (char character in value)
        {
            if (char.IsWhiteSpace(character))
            {
                pendingSpace = collapsed.Length > 0;
                continue;
            }

            if (pendingSpace)
            {
                collapsed.Append(' ');
                pendingSpace = false;
            }

            collapsed.Append(character);
        }

        return collapsed.ToString();
    }

    private static string FormatAction(OnlinePlanAction action) => action switch
    {
        OnlinePlanAction.Create => "[green]CREATE[/]",
        OnlinePlanAction.Update => "[yellow]UPDATE[/]",
        OnlinePlanAction.Unchanged => "[grey]UNCHANGED[/]",
        OnlinePlanAction.Error => "[red]ERROR[/]",
        _ => "[grey]UNKNOWN[/]",
    };

    private static string FormatParentDiff(OnlineParentDiff diff)
    {
        string current = diff.CurrentParentId is { } currentId ? $"#{currentId}" : "(none)";
        string desired;
        if (diff.DesiredParentLocalId is { } localId)
        {
            desired = localId;
        }
        else if (diff.Detached)
        {
            desired = "(detach)";
        }
        else if (diff.DesiredParentId is { } desiredId)
        {
            desired = $"#{desiredId}";
        }
        else
        {
            desired = "(unchanged)";
        }

        return $"PARENT {current} -> {desired}";
    }

    private static string FormatTarget(WorkItemLink link)
    {
        if (link.TargetLocalId is { } targetKey)
        {
            return Markup.Escape(targetKey);
        }

        return link.TargetId is { } targetId ? $"#{targetId}" : "?";
    }

    private static string ShortRelationType(string relationType)
    {
        const string SystemPrefix = "System.LinkTypes.";
        const string CommonPrefix = "Microsoft.VSTS.Common.";
        if (relationType.StartsWith(SystemPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return relationType[SystemPrefix.Length..];
        }

        return relationType.StartsWith(CommonPrefix, StringComparison.OrdinalIgnoreCase)
            ? relationType[CommonPrefix.Length..]
            : relationType;
    }
}
