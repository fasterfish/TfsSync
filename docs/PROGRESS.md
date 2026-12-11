# Project Progress

- **Baseline**: `v0.11.1` shipped; Phases 0–6 and 8–11 closed (history in `CHANGELOG.md` and `docs/PLAN.md`); Phase 7 dropped.
- **ADRs**: 0001 presets, 0002 Markdown→TFS HTML, 0003 dual REST client, 0004 packaging, 0005 manifest v0.8, 0006 `inspect --yaml`, 0007 `--markdown` export, 0008 `pull`, 0009 attachments/Markdown images, 0010 `query`/`init`, 0011 manifest variables/templates, 0012 rich online diffs/selective apply — all Accepted.
- **Last verified**: Phase 12 Step 4 — format/build clean, **932 passed**, 0 failed, 0 skipped.

## Active Manifest Invariants
- Ids: unquoted positive integer = existing TFS item (`UPDATE`); non-numeric string = local `CREATE`; omitted/`null` = anonymous `CREATE`; quoted numeric = `TFSSYNC1024`.
- Merge: `defaults.presets` → `defaults` → `item`; item `presets` merge before `item`. `inherit`/`reconcile` bind to the declaring node for `System.Tags` and multi-target links; `reconcile` cascades `item > presets > defaults`.
- Hierarchy is scalar `links.parent` (`int | string | null`; `null` detaches). Write-back is line-preserving and atomic; `--verbose` on `stderr`, `--json` keeps `stdout` JSON-only, exit codes `0`/`1`/`2`.
- `attachments:` paths and local Markdown images stay sandboxed under the manifest directory (`TFSSYNC1027`/`TFSSYNC1028`); declared files match existing `AttachedFile` relations on `name` + `comment`, and inline images use content-addressed names so unchanged uploads are reused.
- `vars:` are string defaults overridden by `--var key=value`; `{{name}}` (`[A-Za-z_][A-Za-z0-9_-]*`, `\{{` escapes) interpolates before validation, single-pass, and is documented as `TFSSYNC1029` (undefined) / `TFSSYNC1030` (malformed).

## Phase 12 — Step 4
- `OnlinePlanItem.FieldChanges` (`OnlineFieldChange`: field/current/desired) covers creates and scalar/tags/description updates; `ChangedFields` stays for `--json` compatibility.
- Terminal `FIELD <name>: old -> new` lines collapse whitespace, strip HTML for `System.Description` (`(HTML changed)` for markup-only edits), and truncate at 60 chars.
- `--json` adds untruncated `fieldChanges` beside `changedFields`.
- `apply --only` takes comma-separated/repeated local ids and numeric TFS ids (`4242`/`#4242`); `--with-children` adds in-manifest descendants. Unknown/blank selectors and missing uncreated local `CREATE` parents/link targets exit `2` before HTTP; numeric `UPDATE` deps need no selection.

## Next Action
Phase 12 Step 5 — Stage 5 parity audit for `v0.12.0` (examples, docs, changelog).
