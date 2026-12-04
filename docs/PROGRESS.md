# Project Progress

- **Current Phase**: Phase 6 complete; flat manifest hierarchy refactor complete; Phase 7 (live E2E integration tests) next.
- **Approved ADRs**: ADR-0001 Cascading YAML Presets; ADR-0002 Markdown-to-TFS-HTML; ADR-0003 Dual-Compatible REST Client; ADR-0004 Cross-OS Packaging & Releases — all Accepted (Autonomous - Pending Review).
- **Last Verified Command**: `dotnet format TfsSync.slnx --verify-no-changes` (clean); `dotnet build TfsSync.slnx -c Release` (0 warnings, 0 errors); `dotnet test --solution TfsSync.slnx -c Release --filter "Category!=Integration"` (233 passed).

## Completed
- Phase 0: solution tooling, CPM, strict analyzers/editorconfig, Core/Cli + four xUnit v3 projects.
- Phase 1: immutable domain models (`WorkItemNode`, presets/manifest, specs, patches, `Result<T>`, validation issues) and architecture/domain tests.
- Phase 2: `PresetLoader`, `ManifestLoader`, `PresetCatalog`, `PresetResolver`, `ManifestValidator` + stable `TFSSYNC1xxx`/`2xxx` codes and 36 unit tests.
- Phase 3: `HtmlStyleProfile` + parser, `IDescriptionCanonicalizer`, `IHtmlTransformer`, `HtmlTransformer`, `MarkdownCanonicalizer` (shared Markdig pipeline) with 50 tests.
- Phase 4: ADR-0003, `TfsClientOptions`, `ITfsClient`, `TfsHttpClient`, `WorkItemFields`, patch builder, source-generated `TfsJsonContext`, `TfsApiException`; 47 tests via `MockHttpMessageHandler`.
- Phase 5: `SyncPlanner`/`SyncExecutor` (parent-first, link de-duplication, branch isolation) and Spectre.Console CLI (`validate`, `render-html`, `plan`, `apply [--dry-run]`, `inspect`) with 202 offline tests.
- Phase 6: ADR-0004 (framework-dependent container images, self-contained single-file release archives).
- Phase 6: `Dockerfile.linux` (SDK → Noble chiseled, non-root), `Dockerfile.windows` (Server Core → Nano Server), `.dockerignore`.
- Phase 6: `ci.yml` (ubuntu/windows matrix: format, Release build, offline tests, native Docker build) and `release.yml` (SemVer tag gate, verified build, `win-x64` `.zip` + `linux-x64` `.tar.gz`, GHCR images, SHA256SUMS + GitHub Release).
- Phase 6: `LICENSE` (MIT) and full `README.md` (architecture, quickstart, CLI/env reference, manifest/preset schema, validation codes, Docker, release process).
- Manifest hierarchy refactor: flat `items` with `parent`/`parentId`, new `TFSSYNC1011`–`TFSSYNC1014` validation codes, stable topological planning, external-parent linking, and updated examples/docs/tests.
- Audit fixes: global usings; XML docs enforced for all `src/` projects (CS1591 suppressed only for tests); standalone single-file publish smoke job; `windows-2022` for `ltsc2022` Docker builds.
- Audit fixes: `WorkItemPatchBuilder.BuildUpdate` uses upsert `add`; non-idempotent POST retries only on 429/503; optional implicit preset directory; inline style merge and nested `<code>` handling.

## Decisions & Notes
- `TfsApiException` moved to `TfsSync.Core.Application.Api` so the sync layer can handle API failures without depending on Infrastructure.
- Update nodes fetch the existing item only when a parent link is expected, then add the hierarchy relation only if absent; creates embed the parent link in the create patch. `parent` links resolve through created/updated `ids[key]`; `parentId` links target the external ID directly.
- Flat manifests are topologically sorted by depth-first parent visitation in YAML order, so child-before-parent declarations are safe and sibling order stays deterministic.
- CLI commands read `AnsiConsole.Console` at execution time (Spectre CLI caches its first injected console statically), while `CliApplication.Run` sets/restores the console for testability.
- `WorkItemPatchBuilder` orders title, description, tags (`"; "`-joined, case-insensitive dedupe), sorted custom fields; reserved field names are skipped; updates use TFS upsert `add` semantics.
- Docker images are framework-dependent on official runtime images; release archives are self-contained single-file with `PublishTrimmed=false` (both publish paths verified locally; image builds run in CI because no Docker daemon is available).
- GHCR tags: Linux `:<version>`/`:latest`, Windows `:<version>-windows`/`:latest-windows`; the workflow lowercases the repository name.
- Integration tests stay offline unless `TFS_INTEGRATION_*` is set; xUnit v3 uses MTP (`--project` or `--solution`).

## Next Action
Start Phase 7: opt-in live E2E tests against an Azure DevOps Services sandbox (auto-skip without `TFS_INTEGRATION_*`) and document the sandbox setup in `README.md`.
