using System.Globalization;
using System.Text;
using TfsSync.Core.Application.Api;

namespace TfsSync.Core.Application.Sync;

/// <summary>
/// Executes a <see cref="SyncPlan"/> parent-first, isolating failures to the affected branch.
/// </summary>
public sealed class SyncExecutor
{
    private const string FieldPathPrefix = "/fields/";
    private const int MaxListedFields = 3;

    private readonly ITfsClient _client;
    private readonly Uri _baseUrl;
    private readonly IDiagnosticLogger _logger;

    /// <summary>
    /// Initializes a new executor.
    /// </summary>
    /// <param name="client">The TFS client used to create, update, and link work items.</param>
    /// <param name="baseUrl">The collection base URL used to build parent relation URLs.</param>
    /// <param name="logger">
    /// The optional diagnostic logger; when omitted, diagnostics are discarded.
    /// </param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="client"/> or <paramref name="baseUrl"/> is <see langword="null"/>.
    /// </exception>
    public SyncExecutor(ITfsClient client, Uri baseUrl, IDiagnosticLogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(baseUrl);

        _client = client;
        _baseUrl = baseUrl;
        _logger = logger ?? NullDiagnosticLogger.Instance;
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

        for (int index = 0; index < plan.Items.Count; index++)
        {
            int position = index + 1;
            SyncPlanItem item = plan.Items[index];

            if (item.ParentKey is { } parentKey && blocked.Contains(parentKey))
            {
                blocked.Add(item.Key);
                SyncRunResult skipped = new(
                    item.Key,
                    SyncItemOutcome.Skipped,
                    item.Id,
                    $"Parent '{parentKey}' did not complete successfully.");
                results.Add(skipped);
                LogOutcome(position, plan.Items.Count, skipped);
                continue;
            }

            string progress = $"[{position}/{plan.Items.Count}] {item.Key}";
            try
            {
                SyncRunResult result = item.Operation == SyncOperationKind.Create
                    ? await CreateAsync(item, progress, ids, cancellationToken).ConfigureAwait(false)
                    : await UpdateAsync(item, progress, ids, cancellationToken).ConfigureAwait(false);

                results.Add(result);
                if (result.Id is { } id)
                {
                    ids[item.Key] = id;
                }

                LogOutcome(position, plan.Items.Count, result);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception) when (IsRecoverable(exception))
            {
                blocked.Add(item.Key);
                SyncRunResult failed = new(item.Key, SyncItemOutcome.Failed, item.Id, exception.Message);
                results.Add(failed);
                LogOutcome(position, plan.Items.Count, failed);
            }
        }

        return new SyncExecutionResult(results);
    }

    private static bool IsRecoverable(Exception exception) =>
        exception is TfsApiException or HttpRequestException or OperationCanceledException;

    private static string? GetFieldName(WorkItemPatchOperation operation) =>
        operation.Path.StartsWith(FieldPathPrefix, StringComparison.Ordinal)
            ? operation.Path[FieldPathPrefix.Length..]
            : null;

    private static string CreateMessage(string workItemType, TfsWorkItem created, SyncPlanItem item)
    {
        StringBuilder message = new StringBuilder(workItemType);
        if (created.Rev > 0)
        {
            message.Append(" (rev ").Append(created.Rev).Append(')');
        }

        if (item.ParentKey is { } parentKey)
        {
            message.Append(", linked to parent '").Append(parentKey).Append('\'');
        }
        else if (item.ParentId is { } externalParentId)
        {
            message.Append(", linked to #").Append(externalParentId);
        }

        return message.ToString();
    }

    private static string UpdateMessage(
        TfsWorkItem existing,
        TfsWorkItem updated,
        List<string> changedFields,
        bool linked)
    {
        StringBuilder body = new StringBuilder();
        int listed = Math.Min(changedFields.Count, MaxListedFields);
        for (int index = 0; index < listed; index++)
        {
            if (index > 0)
            {
                body.Append(", ");
            }

            body.Append(ShortFieldName(changedFields[index]));
        }

        if (changedFields.Count > MaxListedFields)
        {
            body.Append(", +").Append(changedFields.Count - MaxListedFields).Append(" more");
        }

        if (linked)
        {
            if (body.Length > 0)
            {
                body.Append(", ");
            }

            body.Append("parent link added");
        }

        if (body.Length == 0)
        {
            body.Append("updated");
        }

        return existing.Rev > 0 && updated.Rev > 0
            ? $"rev {existing.Rev} -> {updated.Rev}: {body}"
            : body.ToString();
    }

    private static string ShortFieldName(string fieldName)
    {
        int separator = fieldName.LastIndexOf('.');
        return separator >= 0 && separator < fieldName.Length - 1
            ? fieldName[(separator + 1)..]
            : fieldName;
    }

    private async Task<SyncRunResult> CreateAsync(
        SyncPlanItem item,
        string progress,
        Dictionary<string, int> ids,
        CancellationToken cancellationToken)
    {
        string project = item.Project
            ?? throw new InvalidOperationException($"Work item '{item.Key}' has no project.");
        string workItemType = item.WorkItemType
            ?? throw new InvalidOperationException($"Work item '{item.Key}' has no type.");

        if (_logger.IsEnabled)
        {
            _logger.Log("sync", $"{progress}: CREATE {workItemType} in {project}");
        }

        List<WorkItemPatchOperation> operations = new List<WorkItemPatchOperation>(item.Operations.Count + 1);
        operations.AddRange(item.Operations);

        if (item.ParentKey is { } parentKey)
        {
            operations.Add(WorkItemPatchBuilder.BuildParentLink(ids[parentKey], _baseUrl));
        }
        else if (item.ParentId is { } externalParentId)
        {
            operations.Add(WorkItemPatchBuilder.BuildParentLink(externalParentId, _baseUrl));
        }

        TfsWorkItem created = await _client
            .CreateWorkItemAsync(project, workItemType, operations, cancellationToken)
            .ConfigureAwait(false);

        return new(
            item.Key,
            SyncItemOutcome.Created,
            created.Id,
            CreateMessage(workItemType, created, item));
    }

    private async Task<SyncRunResult> UpdateAsync(
        SyncPlanItem item,
        string progress,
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
            return new SyncRunResult(item.Key, SyncItemOutcome.Unchanged, item.Id, "No changes");
        }

        if (_logger.IsEnabled)
        {
            _logger.Log("sync", $"{progress}: UPDATE #{id} — fetching current state");
        }

        TfsWorkItem existing = await _client
            .GetWorkItemAsync(id, cancellationToken)
            .ConfigureAwait(false);

        List<WorkItemPatchOperation> operations = new List<WorkItemPatchOperation>(item.Operations.Count + 1);
        List<string> changedFields = new List<string>(item.Operations.Count);
        foreach (WorkItemPatchOperation operation in item.Operations)
        {
            if (IsRedundantFieldOperation(operation, existing.Fields))
            {
                continue;
            }

            operations.Add(operation);
            if (GetFieldName(operation) is { } fieldName)
            {
                changedFields.Add(fieldName);
            }
        }

        bool needsParentLink = false;
        if (parentId is { } targetParentId && !HasParent(existing, targetParentId))
        {
            operations.Add(WorkItemPatchBuilder.BuildParentLink(targetParentId, _baseUrl));
            needsParentLink = true;
        }

        if (_logger.IsEnabled)
        {
            _logger.Log(
                "sync",
                $"{progress}: diff -> {changedFields.Count} field(s) changed "
                + $"[{string.Join(", ", changedFields)}], parent link needed: {needsParentLink.ToString().ToLowerInvariant()}");
        }

        if (operations.Count == 0)
        {
            return new SyncRunResult(
                item.Key,
                SyncItemOutcome.Unchanged,
                id,
                existing.Rev > 0 ? $"Up to date (rev {existing.Rev})" : "No changes");
        }

        TfsWorkItem updated = await _client
            .UpdateWorkItemAsync(id, operations, cancellationToken)
            .ConfigureAwait(false);

        // Fields such as identity objects or server-normalized HTML can still produce a no-op revision.
        if (existing.Rev > 0 && updated.Rev == existing.Rev)
        {
            return new SyncRunResult(
                item.Key,
                SyncItemOutcome.Unchanged,
                id,
                existing.Rev > 0 ? $"Up to date (rev {existing.Rev}, no-op)" : "No changes");
        }

        return new(
            item.Key,
            SyncItemOutcome.Updated,
            id,
            UpdateMessage(existing, updated, changedFields, needsParentLink));
    }

    private void LogOutcome(int position, int total, SyncRunResult result)
    {
        if (!_logger.IsEnabled)
        {
            return;
        }

        StringBuilder message = new StringBuilder();
        message.Append('[').Append(position).Append('/').Append(total).Append("] ");
        message.Append(result.Key).Append(": ");
        message.Append(result.Outcome.ToString().ToUpperInvariant());
        if (result.Id is { } id)
        {
            message.Append(" #").Append(id);
        }

        if (!string.IsNullOrEmpty(result.Message))
        {
            message.Append(" — ").Append(result.Message);
        }

        _logger.Log("sync", message.ToString());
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
