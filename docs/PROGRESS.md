# Project Progress

- **Baseline**: `v0.12.0` release candidate; Phases 0–6 and 8–12 closed (history in `CHANGELOG.md` and `docs/PLAN.md`); Phase 7 dropped.
- **ADRs**: `0001`–`0012` Accepted (see `docs/adr/`).
- **Last verified**: Phase 12 Step 5 — format clean, Release build 0 warnings, **934 passed**, 0 failed, 0 skipped.

## Active Manifest Invariants
- Ids: unquoted positive integer = existing TFS item (`UPDATE`); non-numeric string = local `CREATE`; omitted/`null` = anonymous `CREATE`; quoted numeric = `TFSSYNC1024`.
- Merge: `defaults.presets` → `defaults` → `item`; item `presets` merge before `item`; `inherit`/`reconcile` bind to the declaring node and cascade `item > presets > defaults`.
- Hierarchy is scalar `links.parent` (`int | string | null`; `null` detaches). Write-back is line-preserving and atomic; `--verbose` on `stderr`, `--json` keeps `stdout` JSON-only, exit codes `0`/`1`/`2`.
- `attachments:` and local Markdown images stay sandboxed (`TFSSYNC1027`/`TFSSYNC1028`); declared files match `AttachedFile` by `name` + `comment`, inline images reuse content-addressed uploads.
- `vars:` are string defaults overridden by `--var key=value`; `{{name}}` (`\{{` escapes) interpolates before validation, single-pass, with `TFSSYNC1029`/`TFSSYNC1030`.
- `--dry-run --online` emits `OnlineFieldChange` (`FIELD old -> new`, HTML-stripped/truncated) plus `fieldChanges` in `--json`; `apply --only`/`--with-children` validate selectors before HTTP (exit `2`).

## Phase 12 — Steps 1–5 Complete
- Step 1: ADR-0011/0012 accepted. Step 2: Core `vars:`/`TemplateInterpolator`/schema/template export.
- Step 3: CLI `--var` on validate/apply/render-html and `pull --as-template`.
- Step 4: rich online field diffs and `apply --only`/`--with-children`.
- Step 5: Stage 5 parity audit — example 07, validation codes, README/SPEC, changelog, plan.

## Next Action
Merge the `v0.12.0` PR to `main`, tag `v0.12.0`, and run the Phase 12 retrospective.
