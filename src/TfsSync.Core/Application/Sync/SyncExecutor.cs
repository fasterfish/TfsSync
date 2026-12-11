using TfsSync.Core.Application.Api;

namespace TfsSync.Core.Application.Sync;

/// <summary>
/// Executes a <see cref="SyncPlan"/> dependency-first, isolating failures to the affected branch.
/// </summary>
public sealed partial class SyncExecutor
{
    private readonly ITfsClient _client;
    private readonly Uri _baseUrl;
    private readonly IDiagnosticLogger _logger;
    private readonly DeferredLinkApplier _linkApplier;

    /// <summary>
    /// Initializes a new executor.
    /// </summary>
    /// <param name="client">The TFS client used to create, update, and link work items.</param>
    /// <param name="baseUrl">The collection base URL used to build relation URLs.</param>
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
        _linkApplier = new DeferredLinkApplier(_client, _baseUrl, _logger);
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
        Dictionary<int, bool> verifiedExternalTargets = [];
        List<SyncRunResult> results = new List<SyncRunResult>(plan.Items.Count);
        List<DeferredLinkApplier.DeferredLinkBatch> deferred = [];
        AttachmentSyncCoordinator coordinator = new(_client, _logger);

        for (int index = 0; index < plan.Items.Count; index++)
        {
            int position = index + 1;
            SyncPlanItem item = plan.Items[index];

            if (item.ParentReference is { } parentKey && blocked.Contains(parentKey))
            {
                blocked.Add(item.Reference);
                SyncRunResult skipped = new(
                    item.Reference,
                    SyncItemOutcome.Skipped,
                    item.TfsId,
                    $"Parent '{parentKey}' did not complete successfully.",
                    item.LocalId);
                results.Add(skipped);
                LogOutcome(position, plan.Items.Count, skipped);
                continue;
            }

            string progress = $"[{position}/{plan.Items.Count}] {item.Reference}";
            try
            {
                ItemExecution execution = item.Operation == SyncOperationKind.Create
                    ? await CreateAsync(item, progress, ids, verifiedExternalTargets, coordinator, cancellationToken).ConfigureAwait(false)
                    : await UpdateAsync(item, progress, ids, verifiedExternalTargets, coordinator, cancellationToken).ConfigureAwait(false);

                results.Add(execution.Result);
                if (execution.Result.Id is { } id)
                {
                    ids[item.Reference] = id;
                }

                if (execution.DeferredLinks.Count > 0 && execution.Result.Outcome is not (SyncItemOutcome.Failed or SyncItemOutcome.Skipped))
                {
                    deferred.Add(new DeferredLinkApplier.DeferredLinkBatch(item, results.Count - 1, execution.DeferredLinks));
                }

                LogOutcome(position, plan.Items.Count, execution.Result);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception) when (IsRecoverable(exception))
            {
                blocked.Add(item.Reference);
                SyncRunResult failed = new(item.Reference, SyncItemOutcome.Failed, item.TfsId, exception.Message, item.LocalId);
                results.Add(failed);
                LogOutcome(position, plan.Items.Count, failed);
            }
        }

        await _linkApplier.ApplyAsync(deferred, results, ids, cancellationToken).ConfigureAwait(false);

        return new SyncExecutionResult(results);
    }

    private static bool IsRecoverable(Exception exception) =>
        exception is TfsApiException
            or HttpRequestException
            or OperationCanceledException
            or IOException
            or UnauthorizedAccessException;
}
