# Project Progress

- **Baseline**: `v0.11.1` shipped; Phases 0–6 and 8–11 closed (history in `CHANGELOG.md` and `docs/PLAN.md`); Phase 7 dropped.
- **ADRs**: 0001 presets, 0002 Markdown→TFS HTML, 0003 dual REST client, 0004 packaging, 0005 manifest v0.8, 0006 `inspect --yaml`, 0007 `--markdown` export, 0008 `pull`, 0009 attachments/Markdown images, 0010 `query`/`init`, 0011 manifest variables/templates, 0012 rich online diffs/selective apply — all Accepted.
- **Last verified**: Phase 12 Step 3 — format clean, build 0 warnings, **905 passed**, 0 failed, 0 skipped.

## Active Manifest Invariants
- Ids: unquoted positive integer = existing TFS item (`UPDATE`); non-numeric string = local `CREATE`; omitted/`null` = anonymous `CREATE`; quoted numeric = `TFSSYNC1024`.
- Merge: `defaults.presets` → `defaults` → `item`; item `presets` merge before `item`. `inherit`/`reconcile` bind to the declaring node for `System.Tags` and multi-target links; `reconcile` cascades `item > presets > defaults`.
- Hierarchy is scalar `links.parent` (`int | string | null`; `null` detaches). Write-back is line-preserving and atomic; `--verbose` on `stderr`, `--json` keeps `stdout` JSON-only, exit codes `0`/`1`/`2`.
- `attachments:` paths and local Markdown images stay sandboxed under the manifest directory (`TFSSYNC1027`/`TFSSYNC1028`); declared files match existing `AttachedFile` relations on `name` + `comment`, and inline images use content-addressed names so unchanged uploads are reused.
- `vars:` are string defaults overridden by `--var key=value`; `{{name}}` (`[A-Za-z_][A-Za-z0-9_-]*`, `\{{` escapes) interpolates before validation, single-pass, and is documented as `TFSSYNC1029` (undefined) / `TFSSYNC1030` (malformed).

## Phase 12 — Step 3 (complete)
- CLI `--var KEY=VALUE` is repeatable on `validate`, `apply`, and `render-html`; `CliVariableParser` splits on the first `=`, rejects malformed names/assignments with `TFSSYNC1030`, and lets later keys win.
- `ValidationReport.Tfs` exposes interpolated `tfs` settings for `apply` connection resolution.
- `render-html` uses `EffectiveDescription` for interpolated `descriptionFile` content and interpolates standalone `.md` files only when `--var` is passed.
- `pull --as-template` emits `writeBack: false`, local string ids, and rewritten internal links; exported templates validate and dry-run as all `CREATE`.

## Next Action
Phase 12 Step 4 — Rich online `old -> new` diffs and `apply --only` / `--with-children`.
