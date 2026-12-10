# Project Progress

- **Baseline**: `v0.8.1` shipped and Phases 0–6 closed (history in `CHANGELOG.md` and `docs/PLAN.md`); pre-`v0.9.0` hardening is complete.
- **ADRs**: 0001 presets, 0002 Markdown→TFS HTML, 0003 dual REST client, 0004 packaging, 0005 manifest v0.8, 0006 `inspect --yaml` — all Accepted.
- **Last verified**: full Stage 4 gate after Phase 9 review fixes — format clean, build 0 warnings, **653 passed**, 0 failed, 0 skipped.

## Active v0.8 Invariants
- Ids: unquoted positive integer = existing TFS item (`UPDATE`); non-numeric string = local `CREATE`; omitted/`null` = anonymous `CREATE`; quoted numeric = `TFSSYNC1024`.
- Merge: `defaults.presets` → `defaults` → `item`; item `presets` merge before `item`. `inherit`/`reconcile` bind to the declaring node for `System.Tags` and multi-target links; `reconcile` cascades `item > presets > defaults`.
- Hierarchy is scalar `links.parent` (`int | string | null`; `null` detaches). Write-back is line-preserving and atomic; `--verbose` on `stderr`, `--json` keeps `stdout` JSON-only, exit codes `0`/`1`/`2`.

## Pre-v0.9.0 Hardening (complete)
- Steps 1–2: `Ctrl+C` no longer leaks `TaskCanceledException`; `validate` checks the token; `.editorconfig` deduplicated; Core `CA2007` re-enabled; `validation-codes.md` aligned.
- Steps 3–5: `links:` scanning/rewriting in `ManifestLinkReferencePatcher`; validator delegates to `WorkItemIdValidator`/`WorkItemLinkValidator`; `YamlDocumentSupport` split.
- Step 6: `SyncExecutor` split into `FieldOperationFilter`, `SyncOutcomeFormatter`, `DeferredLinkApplier`; scoped 71 + 64 passed; full gate **629 passed**.

## v0.9.0
- Step 1 (docs) complete: ADR-0006 accepted; Phase 7 live E2E tests dropped due to environment constraints; `docs/PLAN.md` updated with Phase 9.
- Step 2 (Phase 9) complete: `WorkItemFieldSelector` (offline editable default, `--all-fields`, `--fields` masks, optional server read-only skip via `GetReadOnlyFieldReferencesAsync`); `WorkItemManifestExporter` (single-item v0.8 YAML with raw HTML description, parent/alias links and comments); `inspect --yaml/--fields/--all-fields/--skip-server-readonly`; Core and CLI tests.
- Step 3 (review fixes) complete: `--yaml` writes raw (no wrapping); read-only lookup uses `wit/fields`; type/title/description stay in table mode; exporter emits `|2` for indented HTML, skips non-work-item relations, guards colon/control values; round-trip test added.

## Next Action
Stage 5 parity audit (README, help text, examples) and then tag `v0.9.0` from verified `main`.
