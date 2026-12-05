using System.Globalization;
using TfsSync.Core.Application.Api;

namespace TfsSync.Core.Application.Sync;

/// <summary>
/// Executes a <see cref="SyncPlan"/> parent-first, isolating failures to the affected branch.
/// </summary>
public sealed class SyncExecutor
{
    private const string FieldPathPrefix = "/fields/";

    private readonly ITfsClient _client;
    private readonly Uri _baseUrl;

    /// <summary>
    /// Initializes a new executor.
    /// </summary>
    /// <param name="client">The TFS client used to create, update, and link work items.</param>
    /// <param name="baseUrl">The collection base URL used to build parent relation URLs.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="client"/> or <paramref name="baseUrl"/> is <see langword="null"/>.
    /// </exception>
    public SyncExecutor(ITfsClient client, Uri baseUrl)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(baseUrl);

        _client = client;
        _baseUrl = baseUrl;
    }

    /// <summary>
    /// Executes <paramref name="plan"/>.
    /// </summary>
    /// <param name="plan">The plan to execute.</param>
    /// <param name="cancellationToken">A token that cancels the execution.</param>
    /// <returns>The per-item outcomes; failed branches do not stop unrelated branches.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="plan"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the operation.</exception>
    public async Task<SyncExecutionResult> ExecuteAsync(
        SyncPlan plan,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);

        Dictionary<string, int> ids = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        HashSet<string> blocked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        List<SyncRunResult> results = new List<SyncRunResult>(plan.Items.Count);

        foreach (SyncPlanItem item in plan.Items)
        {
            if (item.ParentKey is { } parentKey && blocked.Contains(parentKey))
            {
                blocked.Add(item.Key);
                results.Add(new(item.Key, SyncItemOutcome.Skipped, item.Id, $"Parent '{parentKey}' did not complete successfully."));
                continue;
            }

            try
            {
                SyncRunResult result = item.Operation == SyncOperationKind.Create
                    ? await CreateAsync(item, ids, cancellationToken).ConfigureAwait(false)
                    : await UpdateAsync(item, ids, cancellationToken).ConfigureAwait(false);

                results.Add(result);
                if (result.Id is { } id)
                {
                    ids[item.Key] = id;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception) when (IsRecoverable(exception))
            {
                blocked.Add(item.Key);
                results.Add(new SyncRunResult(item.Key, SyncItemOutcome.Failed, item.Id, exception.Message));
            }
        }

        return new SyncExecutionResult(results);
    }

    private static bool IsRecoverable(Exception exception) =>
        exception is TfsApiException or HttpRequestException or OperationCanceledException;

    private async Task<SyncRunResult> CreateAsync(
        SyncPlanItem item,
        Dictionary<string, int> ids,
        CancellationToken cancellationToken)
    {
        string project = item.Project
            ?? throw new InvalidOperationException($"Work item '{item.Key}' has no project.");
        string workItemType = item.WorkItemType
            ?? throw new InvalidOperationException($"Work item '{item.Key}' has no type.");

        List<WorkItemPatchOperation> operations = new List<WorkItemPatchOperation>(item.Operations.Count + 1);
        operations.AddRange(item.Operations);

        string? message = null;
        if (item.ParentKey is { } parentKey)
        {
            int parentId = ids[parentKey];
            operations.Add(WorkItemPatchBuilder.BuildParentLink(parentId, _baseUrl));
            message = $"Linked to parent '{parentKey}'.";
        }
        else if (item.ParentId is { } externalParentId)
        {
            operations.Add(WorkItemPatchBuilder.BuildParentLink(externalParentId, _baseUrl));
            message = $"Linked to external parent #{externalParentId}.";
        }

        TfsWorkItem created = await _client
            .CreateWorkItemAsync(project, workItemType, operations, cancellationToken)
            .ConfigureAwait(false);

        return new(item.Key, SyncItemOutcome.Created, created.Id, message);
    }

    private async Task<SyncRunResult> UpdateAsync(
        SyncPlanItem item,
        Dictionary<string, int> ids,
        CancellationToken cancellationToken)
    {
        int id = item.Id!.Value;

        int? parentId = null;
        if (item.ParentKey is { } parentKey)
        {
            parentId = ids[parentKey];
        }
        else if (item.ParentId is { } externalParentId)
        {
            parentId = externalParentId;
        }

        if (item.Operations.Count == 0 && parentId is null)
        {
            return new SyncRunResult(item.Key, SyncItemOutcome.Unchanged, item.Id, null);
        }

        TfsWorkItem existing = await _client
            .GetWorkItemAsync(id, cancellationToken)
            .ConfigureAwait(false);

        List<WorkItemPatchOperation> operations = new List<WorkItemPatchOperation>(item.Operations.Count + 1);
        foreach (WorkItemPatchOperation operation in item.Operations)
        {
            if (!IsRedundantFieldOperation(operation, existing.Fields))
            {
                operations.Add(operation);
            }
        }

        bool linked = false;
        if (parentId is { } targetParentId && !HasParent(existing, targetParentId))
        {
            operations.Add(WorkItemPatchBuilder.BuildParentLink(targetParentId, _baseUrl));
            linked = true;
        }

        if (operations.Count == 0)
        {
            return new SyncRunResult(item.Key, SyncItemOutcome.Unchanged, id, null);
        }

        TfsWorkItem updated = await _client
            .UpdateWorkItemAsync(id, operations, cancellationToken)
            .ConfigureAwait(false);

        // Fields such as identity objects or server-normalized HTML can still produce a no-op revision.
        if (existing.Rev > 0 && updated.Rev == existing.Rev)
        {
            return new SyncRunResult(item.Key, SyncItemOutcome.Unchanged, id, null);
        }

        return new(item.Key, SyncItemOutcome.Updated, id, linked ? "Parent link added." : null);
    }

    private static bool IsRedundantFieldOperation(
        WorkItemPatchOperation operation,
        IReadOnlyDictionary<string, string> fields)
    {
        if (operation.Kind is not (PatchOperationKind.Add or PatchOperationKind.Replace)
            || !operation.Path.StartsWith(FieldPathPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        string fieldName = operation.Path[FieldPathPrefix.Length..];
        if (!fields.TryGetValue(fieldName, out string? currentValue)
            || operation.Value is not string desiredValue)
        {
            return false;
        }

        if (string.Equals(fieldName, WorkItemFields.Tags, StringComparison.OrdinalIgnoreCase))
        {
            return ParseTags(currentValue).SetEquals(ParseTags(desiredValue));
        }

        if (decimal.TryParse(currentValue, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal currentNumber)
            && decimal.TryParse(desiredValue, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal desiredNumber))
        {
            return currentNumber == desiredNumber;
        }

        return string.Equals(currentValue, desiredValue, StringComparison.Ordinal);
    }

    private static HashSet<string> ParseTags(string value) =>
        new(
            value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            StringComparer.OrdinalIgnoreCase);

    private static bool HasParent(TfsWorkItem workItem, int parentId)
    {
        foreach (TfsWorkItemRelation relation in workItem.Relations)
        {
            if (!string.Equals(relation.Rel, WorkItemFields.ParentRelation, StringComparison.OrdinalIgnoreCase)
                || relation.Url is null)
            {
                continue;
            }

            string path = relation.Url.AbsolutePath.TrimEnd('/');
            int separator = path.LastIndexOf('/');
            if (separator >= 0
                && int.TryParse(
                    path.AsSpan(separator + 1),
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out int relatedId)
                && relatedId == parentId)
            {
                return true;
            }
        }

        return false;
    }
}
