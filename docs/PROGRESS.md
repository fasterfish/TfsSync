# Project Progress

- **Baseline**: `v0.11.1` shipped; Phases 0–6 and 8–11 closed (history in `CHANGELOG.md` and `docs/PLAN.md`); Phase 7 dropped.
- **ADRs**: 0001 presets, 0002 Markdown→TFS HTML, 0003 dual REST client, 0004 packaging, 0005 manifest v0.8, 0006 `inspect --yaml`, 0007 `--markdown` export, 0008 `pull`, 0009 attachments/Markdown images, 0010 `query`/`init`, 0011 manifest variables/templates, 0012 rich online diffs/selective apply — all Accepted.
- **Last verified**: v0.11.1 — format clean, build 0 warnings, **876 passed**, 0 failed, 0 skipped.

## Active Manifest Invariants
- Ids: unquoted positive integer = existing TFS item (`UPDATE`); non-numeric string = local `CREATE`; omitted/`null` = anonymous `CREATE`; quoted numeric = `TFSSYNC1024`.
- Merge: `defaults.presets` → `defaults` → `item`; item `presets` merge before `item`. `inherit`/`reconcile` bind to the declaring node for `System.Tags` and multi-target links; `reconcile` cascades `item > presets > defaults`.
- Hierarchy is scalar `links.parent` (`int | string | null`; `null` detaches). Write-back is line-preserving and atomic; `--verbose` on `stderr`, `--json` keeps `stdout` JSON-only, exit codes `0`/`1`/`2`.
- `attachments:` paths and local Markdown images stay sandboxed under the manifest directory (`TFSSYNC1027`/`TFSSYNC1028`); declared files match existing `AttachedFile` relations on `name` + `comment`, and inline images use content-addressed names so unchanged uploads are reused.

## Phase 12 — Step 1 (complete)
- ADR-0011 (`vars:` + `--var` interpolation, `TFSSYNC1029`/`TFSSYNC1030`, `pull --as-template`) and ADR-0012 (rich online `old -> new` field diffs, `apply --only`/`--with-children`) accepted; Phase 12 planned.

## v0.11.1 — Focused patch (complete)
- Inline images use `<name>.<sha256-8>.<ext>` and reuse matching `System.Description` attachment URLs in `apply` and `apply --dry-run --online`; edited files still re-upload.
- `examples/06-attachments-and-images/` ships a valid `architecture.png` (TFS serves `.svg` as `application/octet-stream` + `nosniff`, blocked in `<img>`).
- Dry-run trees nest numeric `links.parent` children, and `query --assigned-to` documents quoting `'@Me'` in PowerShell.

## Next Action
Phase 12 Step 2 — Core `vars:` interpolation, `TFSSYNC1029`/`TFSSYNC1030`, JSON schema, and the `pull --as-template` exporter.
