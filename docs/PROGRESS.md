# Project Progress

- **Current Phase**: Phase 6 complete; docs synced to v0.6.0; `dotnet tool` packaging + OSS community files in place; Phase 7 (live E2E) next.
- **Approved ADRs**: ADR-0001 Cascading YAML Presets; ADR-0002 Markdown-to-TFS-HTML; ADR-0003 Dual-Compatible REST Client; ADR-0004 Cross-OS Packaging & Releases — all Accepted (Autonomous - Pending Review).
- **Last Verified Command**: `dotnet format` (clean), `build -c Release` (0 warnings), and the offline `test` suite pass; pack/install smoke (`tfssync --version`, `validate`) verified earlier.

## Completed
- Phases 0–2: solution tooling, CPM, strict analyzers/editorconfig, immutable domain, loaders, preset resolver, validator with stable `TFSSYNC1xxx`/`2xxx` codes.
- Phases 3–5: HTML profiles/transformer, dual Server/Cloud REST client, patch builder, `SyncPlanner`/`SyncExecutor`, and Spectre CLI.
- Phase 6: ADR-0004; single-file `win-x64`/`linux-x64`/`osx-arm64` releases, CI/release workflows, `LICENSE`.
- Flat manifest hierarchy (`parent`/`parentId`), field aliases, reserved-field validation (`TFSSYNC1015`–`1017`), item-level `htmlProfile`.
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
- Diffing tolerates server normalization without changing outgoing payloads: description HTML (unquoted `class`/`id`, trailing spaces) and identity fields (`DisplayName <uniqueName>` for `System.AssignedTo` and custom user fields compare by display name; different accounts, display names, or null/empty transitions still update).
- Field patches are deduplicated (fixes `VS403691`): short names such as `Discipline` and reference names such as `Microsoft.VSTS.Common.Discipline` merge case-insensitively with last-source precedence, and `CREATE`/`UPDATE` payloads never repeat a `/fields/...` path.
- Preset discovery/loading is lazy: no implicit `./presets` scan, only referenced files plus transitive parents are loaded/validated, malformed unreferenced files are ignored, and a missing directory fails with a clear `TFSSYNC1006` message.

## Decisions & Notes
- Merge precedence: no item `presets` → `defaults.presets` → `defaults` → `item`; item `presets` → `defaults` → `item.presets` → `item`.
- Type resolution: no item `presets` → `item.type` → `defaults.type` → `defaults.presets` type; item `presets` → `item.type` → `item.presets` type → `defaults.type`; tags merge deduplicated case-insensitively.
- `ManifestIdPatcher` edits raw lines, preserving comments, quoting, key order, and CRLF/LF line endings.
- Connection precedence: flags > environment > `tfs` > built-ins; dry-run validates only when a URL is configured.
- Link targets: unquoted integer = external id (verified/cached on live apply); string/quoted = manifest key; `parent` stays reserved.
- Integration tests stay offline unless `TFS_INTEGRATION_*` is set; xUnit v3 uses MTP (`--project` or `--solution`).

## Next Action
Start Phase 7: opt-in live E2E tests against an Azure DevOps Services sandbox (auto-skip without `TFS_INTEGRATION_*`) and document sandbox setup in `README.md`.
