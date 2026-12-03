# Project Progress

- **Current Phase**: Phase 5 complete; Phase 6 (Docker, CI/CD, releases, docs) next.
- **Approved ADRs**: ADR-0001 Cascading YAML Presets; ADR-0002 Markdown-to-TFS-HTML; ADR-0003 Dual-Compatible REST Client — all Accepted (Autonomous - Pending Review). Phase 5 did not require an ADR.
- **Last Verified Command**: `dotnet format TfsSync.slnx --verify-no-changes` (clean); `dotnet build TfsSync.slnx -c Release` (0 warnings, 0 errors); `dotnet test --solution TfsSync.slnx -c Release --filter "Category!=Integration"` (202 passed).

## Completed
- Phase 0: solution tooling, CPM, strict analyzers/editorconfig, Core/Cli + four xUnit v3 projects.
- Phase 1: immutable domain models (`WorkItemNode`, presets/manifest, specs, patches, `Result<T>`, validation issues) and architecture/domain tests.
- Phase 2: `PresetLoader`, `ManifestLoader`, `PresetCatalog`, `PresetResolver`, `ManifestValidator` + stable `TFSSYNC1xxx`/`2xxx` codes and 36 unit tests.
- Phase 3: `HtmlStyleProfile` + parser, `IDescriptionCanonicalizer`, `IHtmlTransformer`, `HtmlTransformer`, `MarkdownCanonicalizer` (shared Markdig pipeline) with 50 tests.
- Phase 4: `docs/adr/0003-dual-compatible-tfs-rest-client.md`.
- Phase 4: `TfsClientOptions` (`AuthMode` None/Pat/Ntlm, trailing-slash normalization, api-version, timeout/retry), `ITfsClient`, `TfsHttpClient`.
- Phase 4: `WorkItemFields`, `WorkItemRelationReference`, `TfsWorkItem`/`TfsWorkItemRelation`, `WorkItemPatchBuilder`, source-generated `TfsJsonContext`, patch converter, `TfsApiException`.
- Phase 4: 47 tests via `MockHttpMessageHandler` covering Server/Cloud URLs, `$User%20Story`, PAT Basic header, NTLM wiring, GET/POST/PATCH/DELETE, 400/401/403/404/500, 429 `Retry-After`, 5xx backoff, cancellation, option validation.
- Phase 5: `SyncPlanner` (parent-first flatten, Markdown/description-file HTML, create/update patch preparation) and `SyncExecutor` (parent-first execution, key→id map, hierarchy links, update link de-duplication, branch failure isolation).
- Phase 5: Spectre.Console CLI — `validate`, `render-html`, `plan`, `apply [--dry-run]`, `inspect`; DI `TypeRegistrar`/`TypeResolver`; flags override `TFS_URL`/`TFS_PROJECT`/`TFS_AUTH`/`TFS_API_VERSION`; exit codes 0/1/2.
- Phase 5: `SyncPlanner`/`SyncExecutor` tests (3-level tree, update+child, existing link, branch failure, cancellation) and CLI tests against `examples/manifest.yaml`; 202 offline tests total.

## Decisions & Notes
- `TfsApiException` moved to `TfsSync.Core.Application.Api` so the Application sync layer can handle API failures without depending on Infrastructure.
- Update nodes fetch the existing item only when a parent link is expected, then add the hierarchy relation only if absent; creates embed the parent link in the create patch.
- CLI commands read `AnsiConsole.Console` at execution time (Spectre CLI caches its first injected console statically), while `CliApplication.Run` sets/restores the console for testability.
- `WorkItemPatchBuilder` orders title, description, tags (`"; "`-joined, case-insensitive dedupe), sorted custom fields; reserved field names are skipped.
- Integration tests stay offline unless `TFS_INTEGRATION_*` is set; xUnit v3 uses MTP (`--project` or `--solution`).

## Next Action
Start Phase 6: ADR-0004 packaging/container strategy, Dockerfile.linux/windows, CI/release workflows, LICENSE and README.
