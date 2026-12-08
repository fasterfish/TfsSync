# Project Progress

- **Current Phase**: Phase 8 / `v0.8.1` stabilization — Steps 1A–1B and Step 2 complete (reconcile cascade, deferred links, cycle-breaking, relation comments, numeric diffing, write-back link references, validator/converter and sanitizer edge cases, HTTP response hardening, CLI lifecycle/DI/JSON/connection hardening, schema tightening, release workflow permissions).
- **Approved ADRs**: ADR-0001 Cascading YAML Presets; ADR-0002 Markdown-to-TFS-HTML; ADR-0003 Dual-Compatible REST Client; ADR-0004 Cross-OS Packaging & Releases; ADR-0005 Manifest v0.8.0 Unification & Collection Policies — all Accepted.
- **Last Verified Command**: `dotnet format TfsSync.slnx --verify-no-changes`, `dotnet build TfsSync.slnx -c Release` (0 warnings), and `dotnet test --solution TfsSync.slnx -c Release --filter "Category!=Integration"` (624 passed).

## Completed
- Phases 0–2: solution tooling, CPM, strict analyzers/editorconfig, immutable domain, loaders, preset resolver, validator with stable `TFSSYNC1xxx`/`2xxx` codes.
- Phases 3–5: HTML profiles/transformer, dual Server/Cloud REST client, patch builder, `SyncPlanner`/`SyncExecutor`, and Spectre CLI.
- Phase 6: ADR-0004; single-file `win-x64`/`linux-x64`/`osx-arm64` releases, CI/release workflows, `LICENSE`.
- CLI: `validate`, `render-html`, `apply` (`--dry-run`, `--json`, `--write-back`/`--no-write-back`, `--verbose`), `inspect`; deterministic exit codes; `plan` folded into `apply --dry-run`.
- Normalized manifest: `tfs:` (`url`/`auth`/`apiVersion`/`project`, never `pat`), root `writeBack`, `inlinePresets`, preset-shaped `defaults`, lazy preset loading, multi-document preset files.
- IDE schemas: `schemas/manifest.schema.json` + `schemas/preset.schema.json` (Draft 2020-12, self-contained `$defs`) with `# yaml-language-server` hints in every example manifest and preset file.
- Diffing tolerates server normalization (description HTML quoting/trailing spaces, identity display names) and deduplicates field patches case-insensitively.
- ADR-0005 step 1: unified `id` / `WorkItemTemplate` / `FieldValue` / dictionary `links` / `inherit` / `reconcile` models, legacy v0.7 property rejection, recursive preset inheritance/cycles.
- ADR-0005 step 2: dependency-first planning from local-id edges; per-type link and tag diffing (`append`/`replace`, omitted = unmanaged, `[]` semantics); scalar parent set/reparent/detach; descending relation removals; deferred linking preserves `Created`.
- ADR-0005 step 3: schema v0.8 (scalar `links.parent`, policy exclusions, legacy rejection), examples/presets migrated with `inherit`/`reconcile`, README/CHANGELOG/validation-codes updated (`1024`–`1026` added; `1011`/`1012`/`1018` retired), CLI unified-id output/JSON, and v0.8 write-back replacing created local ids.
- Open source readiness: `CHANGELOG.md`, `CONTRIBUTING.md`, `SECURITY.md`, issue forms/PR template, `dotnet tool` packaging with NuGet/GitHub Release publishing.
- `v0.8.1` Step 1A: preset `reconcile` cascades (`item > preset > defaults`); non-parent cycles break only on an item whose local parent is already emitted; deferred linking groups by relation type on CREATE and UPDATE (mixed external/local targets); link `comment` flows into JSON Patch `attributes`; numeric equivalence excludes titles and thousands separators.
- `v0.8.1` Step 1B: write-back rewrites local ids inside `links:` (scalars, flow/block sequences, `{ target, comment }` mappings) across `items`/`defaults`/`inlinePresets`; `htmlProfile` and item aliases are validated with item > preset > defaults precedence; duplicate integer ids, id overflow, and quoted signed numerics are rejected; the HTML sanitizer scopes `on*`/`javascript:` handling to real tags and drops `iframe`/`object`/`embed`; HTTP 203 and non-JSON bodies surface as recoverable `TfsApiException`s.
- `v0.8.1` Step 2: CLI runs through `Ctrl+C`-aware `RunAsync` (shared `ConfigureApp`/`RunSync` sync path, token forwarded end to end), injects `IAnsiConsole`/stderr through DI, disposes the container, validates `inspect` ids before connection resolution, and rejects URL query/fragment/userinfo; `--json` keeps stdout JSON-only, write-back uses atomic temp-file replacement and reports `writeBackApplied` only on change, dry-run JSON includes parent/tag/reconcile state; schemas reject quoted numeric local ids and document tags/default policies; `release.yml` uses read-only default permissions, a single version job, and single-file output verification.

## Decisions & Notes
- Identifier: unquoted positive integer = existing TFS item (`UPDATE`); non-numeric string = local `CREATE` and targetable; omitted/`null` = anonymous `CREATE`; quoted numeric string = `TFSSYNC1024`.
- Merge precedence: no item `presets` → `defaults.presets` → `defaults` → `item`; item `presets` → `defaults` → `item.presets` → `item`. Tags are `fields.System.Tags`/`Tags`.
- Collection policies bind to the declaring node: `inherit` (`extend`/`override`) and `reconcile` (`append`/`replace`) apply only to `System.Tags` and multi-target link types; `links.default` is the fallback; `reconcile` cascades `item > item presets > defaults` (defaults presets merged first).
- Hierarchy is `links.parent` (scalar `int | string | null`; explicit `null` clears an inherited parent and detaches the server link); targets are unquoted integers (external ids) or strings (local ids), optionally `{ target, comment }`.
- Write-back is line-preserving and replaces local `id` values in place; anonymous `item[index]` creates receive an inserted id.
- Connection precedence: flags > environment > `tfs` > built-ins; dry-run validates only when a URL is configured. Integration tests stay offline unless `TFS_INTEGRATION_*` is set.

## Next Action
Proceed to the next `v0.8.1` stabilization step (Step 3) after reviewing Step 2.
