# Project Progress

- **Current Phase**: Phase 6 complete; flat manifest hierarchy, field aliases, CLI consolidation, and verbose diagnostics complete; Phase 7 (live E2E) next.
- **Approved ADRs**: ADR-0001 Cascading YAML Presets; ADR-0002 Markdown-to-TFS-HTML; ADR-0003 Dual-Compatible REST Client; ADR-0004 Cross-OS Packaging & Releases — all Accepted (Autonomous - Pending Review).
- **Last Verified Command**: `dotnet format TfsSync.slnx --verify-no-changes` (clean); `dotnet build TfsSync.slnx -c Release` (0 warnings, 0 errors); `dotnet test --solution TfsSync.slnx -c Release --filter "Category!=Integration"` (321 passed).

## Completed
- Phase 0: solution tooling, CPM, strict analyzers/editorconfig, Core/Cli + four xUnit v3 projects.
- Phase 1: immutable domain models, specs, patches, `Result<T>`, validation issues, and architecture/domain tests.
- Phase 2: `PresetLoader`, `ManifestLoader`, `PresetCatalog`, `PresetResolver`, `ManifestValidator` with stable `TFSSYNC1xxx`/`2xxx` codes.
- Phase 3: HTML profile parser, `IHtmlTransformer`, `HtmlTransformer`, `MarkdownCanonicalizer` (shared Markdig pipeline).
- Phase 4: ADR-0003, `TfsClientOptions`, `TfsHttpClient`, patch builder, source-generated `TfsJsonContext`, typed API errors.
- Phase 5: `SyncPlanner`/`SyncExecutor` and Spectre CLI (`validate`, `render-html`, `apply --dry-run`, `inspect`).
- Phase 6: ADR-0004; single-file `win-x64`/`linux-x64`/`osx-arm64` release archives, CI/release workflows, `LICENSE`.
- Flat manifest hierarchy (`parent`/`parentId`), field aliases, reserved-field validation (`TFSSYNC1015`–`1017`), item-level `htmlProfile`.
- CLI consolidation: `plan` removed; `apply --dry-run` is offline when no URL is configured and validates settings without HTTP when one is.
- Apply options: `--write-back`/`--no-write-back` with line-preserving `ManifestIdPatcher`, and `--json` source-generated output for dry-run and live runs.
- Manifest `defaults`: `url`, `auth`, `apiVersion`, `writeBack`, `presets`, `type`; `defaults.pat` rejected. Every manifest under `examples/` validates and plans offline.
- Unified `presets: [...]` across preset documents, `defaults`, and items (single-string shorthand accepted); `item.presets` overrides `defaults.presets`.
- Multi-document preset files (`---`); manifests stay single-document. Type resolution: `item.type` -> preset `type` -> `defaults.type`.
- Help/usage: `ConfigureConsole`, pretty/help output for missing arguments, corrected `inspect` example; `README.md` and `docs/validation-codes.md` rewritten.
- Diagnostics: informative sync `Details` (type/rev, changed fields, parent links) and opt-in `-v`/`--verbose` `[cli]`/`[sync]`/`[http]` logs to stderr via `IDiagnosticLogger`.

## Decisions & Notes
- `TfsApiException` lives in `TfsSync.Core.Application.Api`; `CliApplication` rethrows `CommandAppException` so the outer handler prints `Pretty` plus command help and returns `2`.
- Updates fetch the existing item only when a parent link is expected; creates embed the parent relation. `parent` links resolve through created/updated ids; `parentId` targets external ids.
- `ManifestIdPatcher` edits raw lines without re-serialization, preserving comments, quoting, key order, and CRLF/LF line endings.
- Apply resolves connection precedence as flags > environment > manifest defaults > built-ins; dry-run validates only when a URL is configured anywhere.
- JSON mode suppresses warning tables so stdout is a single JSON object; `--write-back` patches only created ids and runs even when sibling branches failed.
- `plan` was removed in favor of `apply --dry-run`; `PlanRenderer` remains shared.
- Integration tests stay offline unless `TFS_INTEGRATION_*` is set; xUnit v3 uses MTP (`--project` or `--solution`).

## Next Action
Start Phase 7: opt-in live E2E tests against an Azure DevOps Services sandbox (auto-skip without `TFS_INTEGRATION_*`) and document sandbox setup in `README.md`.
