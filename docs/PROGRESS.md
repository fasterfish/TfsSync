# Project Progress

- **Current Phase**: Phase 4 complete; Phase 5 (sync engine + Spectre.Console CLI) next.
- **Approved ADRs**: ADR-0001 Cascading YAML Presets; ADR-0002 Markdown-to-TFS-HTML; ADR-0003 Dual-Compatible REST Client — all Accepted (Autonomous - Pending Review).
- **Last Verified Command**: `dotnet format TfsSync.slnx --verify-no-changes` (0 files changed); `dotnet build TfsSync.slnx -c Release` (0 warnings, 0 errors); `dotnet test --solution TfsSync.slnx -c Release --filter "Category!=Integration"` (164 passed).

## Completed
- Phase 0: solution tooling, CPM, strict analyzers/editorconfig, Core/Cli + four xUnit v3 projects.
- Phase 1: immutable domain models (`WorkItemNode`, presets/manifest, specs, patches, `Result<T>`, validation issues) and architecture/domain tests.
- Phase 2: `PresetLoader`, `ManifestLoader`, `PresetCatalog`, `PresetResolver`, `ManifestValidator` + stable `TFSSYNC1xxx`/`2xxx` codes and 36 unit tests.
- Phase 3: `HtmlStyleProfile` + parser, `IDescriptionCanonicalizer`, `IHtmlTransformer`, `HtmlTransformer`, `MarkdownCanonicalizer` (shared Markdig pipeline) with 50 tests.
- Phase 4: `docs/adr/0003-dual-compatible-tfs-rest-client.md`.
- Phase 4: `TfsClientOptions` (`AuthMode` None/Pat/Ntlm, trailing-slash normalization, api-version, timeout/retry), `ITfsClient`, `TfsHttpClient`.
- Phase 4: `WorkItemFields`, `WorkItemRelationReference`, `TfsWorkItem`/`TfsWorkItemRelation`, `WorkItemPatchBuilder`, source-generated `TfsJsonContext`, patch converter, `TfsApiException`.
- Phase 4: 47 tests via `MockHttpMessageHandler` covering Server/Cloud URLs, `$User%20Story`, PAT Basic header, NTLM wiring, GET/POST/PATCH/DELETE, 400/401/403/404/500, 429 `Retry-After`, 5xx backoff, cancellation, option validation.

## Decisions & Notes
- `WorkItemPatchBuilder` orders title, description, tags (`"; "`-joined, case-insensitive dedupe), sorted custom fields; reserved field names are skipped.
- Responses map `Dictionary<string, JsonElement>` to case-insensitive `FrozenDictionary`; patch values support strings and hierarchy relations.
- `TfsHttpClient.CreateDefaultHttpClient` has one justified `[SuppressMessage(CA2000)]` (handler ownership transfers to `HttpClient(disposeHandler: true)`).
- `InternalsVisibleTo("TfsSync.Core.Tests")` exposes the NTLM handler factory for offline verification.
- Integration tests stay offline unless `TFS_INTEGRATION_*` is set; xUnit v3 uses MTP (`--project` or `--solution`).

## Next Action
Start Phase 5: implement `SyncPlanner`/`SyncExecutor`, then the `inspect`/`validate`/`render-html`/`plan`/`apply` CLI commands with DI and deterministic exit codes.
