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
            string label = $"{operation} [bold]{Markup.Escape(item.Key)}[/] {Markup.Escape(title)}";

            if (item.ParentKey is { } parentKey)
            {
                label += $" [grey]LINK -> {Markup.Escape(parentKey)}[/]";
            }
            else if (item.ParentId is { } parentId)
            {
                label += $" [grey]LINK -> #{parentId}[/]";
            }

            TreeNode node = item.ParentKey is not null && nodes.TryGetValue(item.ParentKey, out TreeNode? parent)
                ? parent.AddNode(label)
                : tree.AddNode(label);

            nodes[item.Key] = node;
        }

        console.Write(tree);
        console.MarkupLine(
            $"[grey]{plan.CreateCount} create(s), {plan.UpdateCount} update(s), "
            + $"{plan.LinkCount} parent link(s).[/]");
    }
}
