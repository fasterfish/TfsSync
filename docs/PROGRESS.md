# Project Progress

- **Baseline**: `v0.12.1` patch release; Phases 0–6 and 8–12 closed (history in `CHANGELOG.md` and `docs/PLAN.md`); Phase 7 dropped.
- **ADRs**: `0001`–`0012` Accepted (see `docs/adr/`).
- **Last verified**: `v0.12.1` — format clean, Release build 0 warnings, **938 passed**, 0 failed, 0 skipped.

## Active Manifest Invariants
- Ids: unquoted positive integer = existing TFS item (`UPDATE`); non-numeric string = local `CREATE`; omitted/`null` = anonymous `CREATE`; quoted numeric = `TFSSYNC1024`.
- Merge: `defaults.presets` → `defaults` → `item`; item `presets` merge before `item`; `inherit`/`reconcile` bind to the declaring node and cascade `item > presets > defaults`.
- Hierarchy is scalar `links.parent` (`int | string | null`; `null` detaches). Write-back is line-preserving and atomic; `--verbose` on `stderr`, `--json` keeps `stdout` JSON-only, exit codes `0`/`1`/`2`.
- `attachments:` and local Markdown images stay sandboxed (`TFSSYNC1027`/`TFSSYNC1028`); declared files match `AttachedFile` by `name` + `comment`, inline images reuse content-addressed uploads.
- `vars:` are string defaults overridden by `--var key=value`; `{{name}}` (`\{{` escapes) interpolates before validation, single-pass, with `TFSSYNC1029`/`TFSSYNC1030`.
- `--dry-run --online` emits `OnlineFieldChange` (`FIELD old -> new`, HTML-stripped/truncated) plus `fieldChanges` in `--json`; `apply --only`/`--with-children` validate selectors before HTTP (exit `2`).
- Unknown CLI options fail strict parsing with exit `2`.

## v0.12.1 — Patch Complete
- `DescriptionHtmlComparer` normalizes void-element self-closing syntax (`<img ... />`, `<br />`, `<hr />`, and unquoted values adjacent to `/>`), so on-prem TFS stripping `/>` no longer causes false-positive `System.Description` updates; code/pre content stays verbatim.
- Strict CLI parsing (`UseStrictParsing`) rejects unknown flags with exit `2`; regression tests cover both fixes plus unchanged inline-image flows.

## Next Action
Merge the `v0.12.1` PR, tag `v0.12.1`, and run the live `DEP_PMO` smoke-check when `msk-tfs-tst-02` is back online.
