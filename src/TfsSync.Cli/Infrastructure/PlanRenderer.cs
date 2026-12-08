using System.Text;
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

            string title = item.Title ?? $"#{item.Id}";
            StringBuilder label = new StringBuilder()
                .Append(operation)
                .Append(" [bold]")
                .Append(Markup.Escape(item.Key))
                .Append("[/] ")
                .Append(Markup.Escape(title));

            if (item.ParentKey is { } parentKey)
            {
                label.Append(" [grey]LINK -> ").Append(Markup.Escape(parentKey)).Append("[/]");
            }
            else if (item.ParentId is { } parentId)
            {
                label.Append(" [grey]LINK -> #").Append(parentId).Append("[/]");
            }

            foreach (WorkItemLink link in item.Links)
            {
                label.Append(" [grey]LINK ")
                    .Append(Markup.Escape(ShortRelationType(link.RelationType)))
                    .Append(" -> ")
                    .Append(FormatTarget(link))
                    .Append("[/]");
            }

            TreeNode node = item.ParentKey is not null && nodes.TryGetValue(item.ParentKey, out TreeNode? parent)
                ? parent.AddNode(label.ToString())
                : tree.AddNode(label.ToString());

            nodes[item.Key] = node;
        }

        console.Write(tree);
        console.MarkupLine(
            $"[grey]{plan.CreateCount} create(s), {plan.UpdateCount} update(s), "
            + $"{plan.LinkCount} link(s).[/]");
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
