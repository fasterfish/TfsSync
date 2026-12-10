# Project Progress

- **Baseline**: `v0.8.1` shipped and Phases 0–6 closed (history in `CHANGELOG.md` and `docs/PLAN.md`).
- **ADRs**: 0001 presets, 0002 Markdown→TFS HTML, 0003 dual REST client, 0004 packaging, 0005 manifest v0.8, 0006 `inspect --yaml` — all Accepted.
- **Last verified**: full Stage 4 gate after Stage 5 parity edits — format clean, build 0 warnings, **653 passed**, 0 failed, 0 skipped.

## Active v0.8 Invariants
- Ids: unquoted positive integer = existing TFS item (`UPDATE`); non-numeric string = local `CREATE`; omitted/`null` = anonymous `CREATE`; quoted numeric = `TFSSYNC1024`.
- Merge: `defaults.presets` → `defaults` → `item`; item `presets` merge before `item`. `inherit`/`reconcile` bind to the declaring node for `System.Tags` and multi-target links; `reconcile` cascades `item > presets > defaults`.
- Hierarchy is scalar `links.parent` (`int | string | null`; `null` detaches). Write-back is line-preserving and atomic; `--verbose` on `stderr`, `--json` keeps `stdout` JSON-only, exit codes `0`/`1`/`2`.

## v0.9.0
- Steps 1–2 complete: ADR-0006 accepted; Phase 7 live E2E tests dropped (environment constraints); `WorkItemFieldSelector` (offline editable default, `--all-fields`, `--fields` masks, optional server read-only skip via `GetReadOnlyFieldReferencesAsync`); `WorkItemManifestExporter` (single-item v0.8 YAML, raw HTML description, parent/alias links and comments); `inspect --yaml/--fields/--all-fields/--skip-server-readonly`; Core and CLI tests.
- Step 3 (review fixes) complete: `--yaml` writes raw output; read-only lookup uses `_apis/wit/fields`; exporter emits `|2` for indented HTML, skips non-work-item relations, guards colon/control values; round-trip test added.
- Stage 5 parity complete: README CLI row/paragraph plus `inspect 4242 --yaml` example, `--skip-server-readonly` help text and ADR-0006 aligned to project field metadata (`_apis/wit/fields`), `docs/SPEC.md`, `CHANGELOG.md`, and `docs/PLAN.md` synced.

## Next Action
Merge to `main` and tag `v0.9.0` from the verified commit.
