# ADR-0003: Dual-Compatible TFS / Azure DevOps REST Client

- **Status**: Accepted (Autonomous - Pending Review)
- **Date**: 2026-12-03
- **Phase**: Phase 4

## Context
TfsSync must create, read, update, and delete work items on both self-hosted Azure DevOps Server/TFS and Azure DevOps Services Cloud. Both share the `_apis/wit/workitems` REST surface with `api-version=6.0`, but auth differs (NTLM on Windows on-prem vs PAT everywhere) and base URLs differ (`/tfs/DefaultCollection/` vs `dev.azure.com/org/`). The client must stream JSON, retry transient failures, surface typed errors that never leak PATs, and remain trivially mockable for offline tests.

## Options Considered
1. **Option A — Direct `HttpClient` + typed handler + `System.Text.Json` source generation + explicit retry loop**: one small client class with an injectable `HttpMessageHandler`, options record, and hand-rolled backoff.
2. **Option B — `IHttpClientFactory` + `Microsoft.Extensions.Http.Resilience`/Polly**: named clients, policy pipelines, and resolver-driven retries.
3. **Option C — legacy `Microsoft.TeamFoundationServer.Client` SDK**: TFS client libraries (`VssConnection`, `WorkItemTrackingHttpClient`).

## Evaluation Matrix (1–5, criteria from docs/SPEC.md)
| Criterion | Option A | Option B | Option C |
| :--- | :---: | :---: | :---: |
| Simplicity & Solo Maintainability | 5 | 3 | 2 |
| Performance & Memory | 5 | 4 | 2 |
| Code Cleanliness | 5 | 4 | 3 |
| Ecosystem Maturity | 5 | 5 | 4 |
| Cross-OS & Server/Cloud Compatibility | 5 | 5 | 3 |
| Extensibility | 4 | 5 | 3 |
| **Total** | **29** | **26** | **17** |

## Pros & Cons
- **Option A**: + zero new packages, one readable class, source-generated JSON, exact control of auth/retry/URLs, trivial offline tests; - retry policy is hand-maintained.
- **Option B**: + polished policies and telemetry; - new NuGet dependency (ADR), DI plumbing and hidden behavior for one caller.
- **Option C**: + SDK-managed auth and models; - large legacy dependency, heavy startup, NTLM/Cloud quirks, conflicts with the no-legacy-SDK constraint.

## Decision
Use **Option A**. `TfsClientOptions` + `ITfsClient` + `WorkItemPatchBuilder` + `TfsApiException` live in `Application.Api`; `TfsHttpClient`, `TfsJsonContext`, and DTOs live in `Infrastructure.Http`. Domain gains `TfsWorkItem`, `TfsWorkItemRelation`, `WorkItemRelationReference`, and `WorkItemFields` constants. (`TfsApiException` moved from Infrastructure to the Application API in Phase 5 so the sync engine can catch API failures without an Application-to-Infrastructure dependency.)

### Client contract
- `BaseUrl` is normalized to a trailing `/`; relative URLs resolve against it, so Server (`https://tfs/tfs/DefaultCollection/`) and Cloud (`https://dev.azure.com/org/`) share one template.
- `api-version` defaults to `6.0`; `{project}` and `{workItemType}` are escaped (`User Story` -> `$User%20Story`).
- `GET` adds `$expand=relations`; `POST`/`PATCH` send `application/json-patch+json`; `DELETE` performs a soft delete (recycle bin).
- `TfsAuthMode.Ntlm` sets `UseDefaultCredentials`; `TfsAuthMode.Pat` sets `Authorization: Basic base64(":" + pat)`. PATs never appear in headers, URLs, or exception messages.
- Transient statuses (`408`, `429`, `5xx`) retry up to `MaxRetries` with `Retry-After` or capped exponential backoff; cancellation propagates unchanged.
- Failures throw `TfsApiException` carrying the HTTP status code, sanitized server message, and a truncated body.

### JSON & patch semantics
- Responses use a source-generated `JsonSerializerContext` and are mapped to immutable domain records (`Dictionary<string, JsonElement>` -> string values, case-insensitive fields).
- Patch operations serialize through a dedicated UTF-8 converter (`op`/`path`/`value`, no value for `remove`); relation values emit `{ "rel", "url" }`.
- `WorkItemPatchBuilder` emits deterministic order: title, description HTML, tags (`"; "`-joined, case-insensitive dedupe), sorted custom fields, optional parent link (`System.LinkTypes.Hierarchy-Reverse`, path `/relations/-`).

## Consequences
- Positive: no new package, one code path for Server and Cloud, deterministic offline tests via a custom `HttpMessageHandler`, source-gen JSON with no reflection.
- Trade-offs / Risks: retry behavior must be maintained in-house; NTLM remains Windows-domain dependent (PAT recommended for Linux/Docker/Cloud).
