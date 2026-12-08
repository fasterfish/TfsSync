# Project Progress

- **Current Phase**: Phase 8 / ADR-0005 step 2 complete (`v0.8.0` planner graph, local-id resolution, tag/link reconcile); step 3 remains.
- **Approved ADRs**: ADR-0001 Cascading YAML Presets; ADR-0002 Markdown-to-TFS-HTML; ADR-0003 Dual-Compatible REST Client; ADR-0004 Cross-OS Packaging & Releases; ADR-0005 Manifest v0.8.0 Unification & Collection Policies — all Accepted.
- **Last Verified Command**: `dotnet format TfsSync.slnx --verify-no-changes`, `dotnet build TfsSync.slnx -c Release` (0 warnings), and `dotnet test --solution TfsSync.slnx -c Release --filter "Category!=Integration"` (562 passed).

## Completed
- Phases 0–2: solution tooling, CPM, strict analyzers/editorconfig, immutable domain, loaders, preset resolver, validator with stable `TFSSYNC1xxx`/`2xxx` codes.
- Phases 3–5: HTML profiles/transformer, dual Server/Cloud REST client, patch builder, `SyncPlanner`/`SyncExecutor`, and Spectre CLI.
- Phase 6: ADR-0004; single-file `win-x64`/`linux-x64`/`osx-arm64` releases, CI/release workflows, `LICENSE`.
- Work item links: `linkAliases` on `defaults`/presets, `links` maps validated as `TFSSYNC1018`–`1023`; dry-run tree and `--json` include key and integer-id targets.
- CLI consolidation: `plan` removed; `apply --dry-run` is offline without a URL and validates settings without HTTP when one is configured.
- Apply options: `--write-back`/`--no-write-back` with line-preserving `ManifestIdPatcher`, and `--json` source-generated output for dry-run and live runs.
- Normalized schema: `tfs:` (`url`/`auth`/`apiVersion`/`project`, never `pat`), root `writeBack:`, root `inlinePresets:`, and preset-shaped `defaults:`.
- `examples/` reorganized into `01-presets-composition`, `02-defaults-all-in-one`, `03-presets-and-defaults`, `04-inline-presets-all-in-one`.
- Multi-document preset files (`---`); manifests stay single-document. Help/usage, `README.md`, and `docs/validation-codes.md` kept current.
- Post-normalization audit: CI smoke-runs `--help`/`--version` and validates every `examples/*/manifest.yaml`; forward links keep `Created` and created ids are written back even when deferred linking fails; empty/null/duplicate `links:` keys are handled (duplicates report `TFSSYNC1000`); help examples point at `examples/01-presets-composition/manifest.yaml`.
- Docs sync: README reworked (~29% shorter) with a dedicated fields section (arbitrary/custom `fields:`, reserved `TFSSYNC1017`, `inspect` discovery, `fieldAliases`), compact links/presets guidance, real `apply --dry-run` output, and `--version`/diff/`defaults.type` fixes; SPEC/PLAN stale `extends`/`plan`/`examples/manifest.yaml` references and PLAN's Docker references replaced.
- IDE schemas: `schemas/manifest.schema.json` + `schemas/preset.schema.json` (Draft 2020-12, self-contained `$defs`, `tfs.pat` excluded on purpose) with `# yaml-language-server` hints in every example manifest, a reflection-based schema-parity test, and an autocomplete note in `README.md`.
- Open source readiness: `CHANGELOG.md`, `CONTRIBUTING.md`, `SECURITY.md`, GitHub issue forms and PR template; `TfsSync.Cli` packs as a `dotnet tool` (`PackageId` `TfsSync`, command `tfssync`) with README/license metadata; CI packs and installs the tool for a smoke run; release packs the `.nupkg`, uploads it to the GitHub Release, and pushes to NuGet.org only when `NUGET_API_KEY` is configured.
- Diffing tolerates server normalization without changing outgoing payloads (description HTML quoting/trailing spaces, identity fields compared by display name) and deduplicates field patches case-insensitively (fixes `VS403691`), so payloads never repeat a `/fields/...` path.
- Preset discovery/loading is lazy: no implicit `./presets` scan, only referenced files plus transitive parents are loaded/validated, malformed unreferenced files are ignored, and a missing directory fails with a clear `TFSSYNC1006` message.
- ADR-0005 steps 1–2: unified `id`/`WorkItemTemplate`/`FieldValue`/dictionary `links`/`inherit`/`reconcile` models plus dependency-first planning from every local-id link edge; client-side tag and per-type link diffing (`append`/`replace`, omitted = unmanaged, `[]` semantics); scalar parent set/reparent/detach; descending `/relations/{index}` removals before adds; deferred second pass preserves `Created`; plan renders tags, `UNLINK parent`, link policies, and symbolic local ids. Examples/IDE schemas migrated minimally; README/validation docs and v0.8 write-back remain for step 3.

## Decisions & Notes
- Identifier: unquoted positive integer = existing TFS item (`UPDATE`); non-numeric string = local `CREATE` and targetable; omitted/`null` = anonymous `CREATE`; quoted numeric string = `TFSSYNC1024`.
- Merge precedence: no item `presets` → `defaults.presets` → `defaults` → `item`; item `presets` → `defaults` → `item.presets` → `item`. Tags are `fields.System.Tags`/`Tags`.
- Collection policies bind to the declaring node: `inherit` (`extend`/`override`) and `reconcile` (`append`/`replace`) apply only to `System.Tags` and multi-target link types; `links.default` is the fallback.
- Hierarchy is `links.parent` (scalar `int | string | null`; explicit `null` clears an inherited parent); link targets are unquoted integers (external ids) or strings (local ids), optionally `{ target, comment }`.
- `ManifestIdPatcher` still edits legacy `key:` lines; v0.8 local-id write-back is part of step 3. Diffing is per canonical link type (`reconcile.links.<type>` → `links.default` → `append`); omitted types are unmanaged, `replace` with `[]` clears only that type, and `links.parent: null` detaches only the hierarchy relation.
- Connection precedence: flags > environment > `tfs` > built-ins; dry-run validates only when a URL is configured.
- Integration tests stay offline unless `TFS_INTEGRATION_*` is set; xUnit v3 uses MTP (`--project` or `--solution`).

## Next Action
Implement ADR-0005 step 3 (schemas, examples/docs, 1011/1012/1018 retirement, v0.8 write-back).
