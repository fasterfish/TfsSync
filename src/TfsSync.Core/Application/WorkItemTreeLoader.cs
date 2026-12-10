using TfsSync.Core.Application.Api;

namespace TfsSync.Core.Application;

/// <summary>
/// Loads work item hierarchies level by level through batched work item requests.
/// </summary>
public sealed class WorkItemTreeLoader
{
    private const string HierarchyForwardRelation = "System.LinkTypes.Hierarchy-Forward";

    private readonly ITfsClient _client;
    private readonly IDiagnosticLogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="WorkItemTreeLoader"/> class.
    /// </summary>
    /// <param name="client">The client used to fetch work items.</param>
    /// <param name="logger">The optional diagnostic logger; when omitted, diagnostics are discarded.</param>
    /// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
    public WorkItemTreeLoader(ITfsClient client, IDiagnosticLogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(client);

        _client = client;
        _logger = logger ?? NullDiagnosticLogger.Instance;
    }

    /// <summary>
    /// Loads the work item trees rooted at <paramref name="rootIds"/>.
    /// </summary>
    /// <param name="rootIds">The numeric identifiers of the root work items; duplicates are ignored.</param>
    /// <param name="maxDepth">
    /// The maximum number of child levels below the roots to load, or <see langword="null"/> to load
    /// the whole hierarchy.
    /// </param>
    /// <param name="cancellationToken">A token that cancels the requests.</param>
    /// <returns>
    /// The fetched work items in deterministic level and discovery order, with every item returned once.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="rootIds"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="rootIds"/> contains a non-positive identifier or <paramref name="maxDepth"/> is negative.
    /// </exception>
    public async Task<IReadOnlyList<TfsWorkItem>> LoadAsync(
        IReadOnlyList<int> rootIds,
        int? maxDepth = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rootIds);
        if (maxDepth is < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxDepth),
                maxDepth,
                "The maximum depth must not be negative.");
        }

        List<int> roots = [];
        HashSet<int> visited = [];
        foreach (int id in rootIds)
        {
            if (id <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(rootIds),
                    id,
                    "Work item identifiers must be positive.");
            }

            if (visited.Add(id))
            {
                roots.Add(id);
            }
        }

        if (roots.Count == 0)
        {
            return [];
        }

        List<TfsWorkItem> loaded = [];
        List<int> frontier = roots;
        int depth = 0;
        while (frontier.Count > 0)
        {
            IReadOnlyList<TfsWorkItem> items = await _client
                .GetWorkItemsBatchAsync(frontier, cancellationToken)
                .ConfigureAwait(false);
            loaded.AddRange(items);

            if (_logger.IsEnabled)
            {
                _logger.Log(
                    "pull",
                    $"Loaded {items.Count} work item(s) at depth {depth} ({loaded.Count} total).");
            }

            if (maxDepth is { } limit && depth >= limit)
            {
                break;
            }

            List<int> next = [];
            foreach (TfsWorkItem item in items)
            {
                foreach (TfsWorkItemRelation relation in item.Relations)
                {
                    if (!string.Equals(relation.Rel, HierarchyForwardRelation, StringComparison.OrdinalIgnoreCase)
                        || relation.TargetId is not { } targetId
                        || targetId <= 0)
                    {
                        continue;
                    }

                    if (visited.Add(targetId))
                    {
                        next.Add(targetId);
                    }
                }
            }

            frontier = next;
            depth++;
        }

        return loaded;
    }
}
