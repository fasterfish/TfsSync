using System.Text.Json;
using TfsSync.Core.Application.Api;

namespace TfsSync.Core.Infrastructure.Http;

public sealed partial class TfsHttpClient
{
    /// <inheritdoc />
    public async Task<TfsWorkItem> GetWorkItemAsync(int id, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);

        Uri uri = BuildWorkItemUri(id, expandRelations: true);
        using HttpResponseMessage response = await SendWithRetryAsync(HttpMethod.Get, uri, body: null, cancellationToken)
            .ConfigureAwait(false);
        return await ReadWorkItemAsync(response, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<TfsWorkItem> CreateWorkItemAsync(
        string project,
        string workItemType,
        IReadOnlyList<WorkItemPatchOperation> operations,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(project);
        ArgumentException.ThrowIfNullOrWhiteSpace(workItemType);
        ArgumentNullException.ThrowIfNull(operations);

        Uri uri = BuildCreateUri(project, workItemType);
        string body = TfsJsonSerializer.SerializePatch(operations);
        using HttpResponseMessage response = await SendWithRetryAsync(HttpMethod.Post, uri, body, cancellationToken)
            .ConfigureAwait(false);
        return await ReadWorkItemAsync(response, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<TfsWorkItem> UpdateWorkItemAsync(
        int id,
        IReadOnlyList<WorkItemPatchOperation> operations,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);
        ArgumentNullException.ThrowIfNull(operations);

        Uri uri = BuildWorkItemUri(id, expandRelations: false);
        string body = TfsJsonSerializer.SerializePatch(operations);
        using HttpResponseMessage response = await SendWithRetryAsync(HttpMethod.Patch, uri, body, cancellationToken)
            .ConfigureAwait(false);
        return await ReadWorkItemAsync(response, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<TfsWorkItem>> GetWorkItemsBatchAsync(
        IReadOnlyList<int> ids,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids);

        List<int> requested = new List<int>(ids.Count);
        HashSet<int> seen = [];
        foreach (int id in ids)
        {
            if (id <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(ids),
                    id,
                    "Work item identifiers must be positive.");
            }

            if (seen.Add(id))
            {
                requested.Add(id);
            }
        }

        if (requested.Count == 0)
        {
            return [];
        }

        Uri uri = BuildWorkItemsBatchUri();
        Dictionary<int, TfsWorkItem> fetched = new Dictionary<int, TfsWorkItem>(requested.Count);
        List<TfsWorkItem> extra = [];
        for (int offset = 0; offset < requested.Count; offset += MaxBatchSize)
        {
            int take = Math.Min(MaxBatchSize, requested.Count - offset);
            int[] chunk = new int[take];
            requested.CopyTo(offset, chunk, 0, take);

            string body = JsonSerializer.Serialize(
                new TfsWorkItemsBatchRequest(chunk),
                TfsJsonContext.Default.TfsWorkItemsBatchRequest);
            using HttpResponseMessage response = await SendWithRetryAsync(
                HttpMethod.Post,
                uri,
                body,
                cancellationToken,
                JsonMediaType,
                isIdempotent: true).ConfigureAwait(false);

            TfsWorkItemsBatchResponse? payload = await ReadBatchAsync(response, cancellationToken).ConfigureAwait(false);
            if (payload?.Value is not { } values)
            {
                continue;
            }

            foreach (TfsWorkItemResponse value in values)
            {
                TfsWorkItem item = TfsWorkItemMapper.Map(value);
                if (seen.Contains(item.Id))
                {
                    fetched[item.Id] = item;
                }
                else
                {
                    extra.Add(item);
                }
            }
        }

        List<TfsWorkItem> result = new List<TfsWorkItem>(requested.Count + extra.Count);
        foreach (int id in requested)
        {
            if (fetched.TryGetValue(id, out TfsWorkItem? item))
            {
                result.Add(item);
            }
        }

        result.AddRange(extra);
        return result;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<int>> QueryWorkItemIdsAsync(
        string project,
        string wiql,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(project);
        ArgumentException.ThrowIfNullOrWhiteSpace(wiql);

        Uri uri = BuildWiqlUri(project);
        string body = JsonSerializer.Serialize(new TfsWiqlRequest(wiql), TfsJsonContext.Default.TfsWiqlRequest);
        using HttpResponseMessage response = await SendWithRetryAsync(
            HttpMethod.Post,
            uri,
            body,
            cancellationToken,
            JsonMediaType,
            isIdempotent: true).ConfigureAwait(false);

        string payloadText = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        TfsWiqlResponse? payload;
        try
        {
            payload = JsonSerializer.Deserialize(payloadText, TfsJsonContext.Default.TfsWiqlResponse);
        }
        catch (JsonException exception)
        {
            string? snippet = TruncateForMessage(payloadText);
            throw new TfsApiException(
                $"The TFS server returned a non-JSON WIQL response with HTTP {(int)response.StatusCode} "
                + $"({response.ReasonPhrase ?? "Unknown"}). Response snippet: {snippet}",
                response.StatusCode,
                Truncate(payloadText),
                exception);
        }

        List<int> result = [];
        HashSet<int> seen = [];
        if (payload?.WorkItems is { Count: > 0 } workItems)
        {
            foreach (TfsWiqlWorkItemReference item in workItems)
            {
                AddWorkItemId(result, seen, item.Id);
            }
        }
        else if (payload?.WorkItemRelations is { Count: > 0 } relations)
        {
            foreach (TfsWiqlRelationReference relation in relations)
            {
                if (relation.Source is { } source)
                {
                    AddWorkItemId(result, seen, source.Id);
                }

                if (relation.Target is { } target)
                {
                    AddWorkItemId(result, seen, target.Id);
                }
            }
        }

        return result;
    }

    private static async Task<TfsWorkItem> ReadWorkItemAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(body))
        {
            throw new TfsApiException(
                "The TFS server returned an empty work item payload.",
                response.StatusCode,
                responseBody: null);
        }

        TfsWorkItemResponse? payload;
        try
        {
            payload = JsonSerializer.Deserialize(body, TfsJsonContext.Default.TfsWorkItemResponse);
        }
        catch (JsonException exception)
        {
            string? snippet = TruncateForMessage(body);
            throw new TfsApiException(
                $"The TFS server returned a non-JSON work item response with HTTP {(int)response.StatusCode} "
                + $"({response.ReasonPhrase ?? "Unknown"}). Response snippet: {snippet}",
                response.StatusCode,
                Truncate(body),
                exception);
        }

        return payload is null
            ? throw new TfsApiException("The TFS server returned an empty work item payload.", response.StatusCode, responseBody: null)
            : TfsWorkItemMapper.Map(payload);
    }

    private static async Task<TfsWorkItemsBatchResponse?> ReadBatchAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return JsonSerializer.Deserialize(body, TfsJsonContext.Default.TfsWorkItemsBatchResponse);
        }
        catch (JsonException exception)
        {
            string? snippet = TruncateForMessage(body);
            throw new TfsApiException(
                $"The TFS server returned a non-JSON work items batch response with HTTP "
                + $"{(int)response.StatusCode} ({response.ReasonPhrase ?? "Unknown"}). Response snippet: {snippet}",
                response.StatusCode,
                Truncate(body),
                exception);
        }
    }

    private static void AddWorkItemId(List<int> ids, HashSet<int> seen, int id)
    {
        if (id > 0 && seen.Add(id))
        {
            ids.Add(id);
        }
    }
}
