# Project Progress

- **Baseline**: `v0.10.0` shipped; Phases 0–6 and 8–10 closed (history in `CHANGELOG.md` and `docs/PLAN.md`); Phase 7 dropped.
- **ADRs**: 0001 presets, 0002 Markdown→TFS HTML, 0003 dual REST client, 0004 packaging, 0005 manifest v0.8, 0006 `inspect --yaml`, 0007 `--markdown` export, 0008 `pull`, 0009 attachments/Markdown images, 0010 `query`/`init` — all Accepted.
- **Last verified**: Phase 11 Step 4 — format clean, build 0 warnings, **870 passed**, 0 failed, 0 skipped.

## Active Manifest Invariants
- Ids: unquoted positive integer = existing TFS item (`UPDATE`); non-numeric string = local `CREATE`; omitted/`null` = anonymous `CREATE`; quoted numeric = `TFSSYNC1024`.
- Merge: `defaults.presets` → `defaults` → `item`; item `presets` merge before `item`. `inherit`/`reconcile` bind to the declaring node for `System.Tags` and multi-target links; `reconcile` cascades `item > presets > defaults`.
- Hierarchy is scalar `links.parent` (`int | string | null`; `null` detaches). Write-back is line-preserving and atomic; `--verbose` on `stderr`, `--json` keeps `stdout` JSON-only, exit codes `0`/`1`/`2`.

## v0.11.0 — Phase 11 (in progress)
- Step 1: ADR-0009 & ADR-0010 accepted; `HtmlToMarkdownConverter` split into tokenizer/parser/renderer/post-processor files with no behavior change (same tests green).
- Step 2: `query` (WIQL builder, table/`--json`, client-side `--top`) and offline `init` (schema hint, `--with-presets`, `--force`) with unit/CLI tests.
- Step 3: Core attachments (`WorkItemAttachment`, `TFSSYNC1027`/`1028`, YAML/preset merge, JSON schemas, `AttachmentPathResolver`, `MarkdownImageRewriter`, offline validator, `UploadAttachmentAsync`) with unit tests.
- Step 4: Planner/executor/online wiring — `ManifestDirectory`/`Attachments` on `SyncPlanItem`, `AttachmentSyncCoordinator` (per-run SHA-256 upload cache, `AttachedFile` dedup, `<img src>` rewrite), file-read failure isolation, `ATTACH`/`IMAGE` rendering and `attachments`/`attachmentsToAdd` JSON; 13 unit/CLI tests added.

## Next Action
Phase 11 Step 5: Stage 5 parity audit for `v0.11.0` (`examples/06-attachments-and-images/`, `docs/validation-codes.md`, `README.md`, `docs/SPEC.md`, `CHANGELOG.md`).
