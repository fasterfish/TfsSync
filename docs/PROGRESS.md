# Project Progress

- **Baseline**: `v0.11.0` release candidate; Phases 0–6 and 8–11 closed (history in `CHANGELOG.md` and `docs/PLAN.md`); Phase 7 dropped.
- **ADRs**: 0001 presets, 0002 Markdown→TFS HTML, 0003 dual REST client, 0004 packaging, 0005 manifest v0.8, 0006 `inspect --yaml`, 0007 `--markdown` export, 0008 `pull`, 0009 attachments/Markdown images, 0010 `query`/`init` — all Accepted.
- **Last verified**: Phase 11 Step 5 — format clean, build 0 warnings, **871 passed**, 0 failed, 0 skipped.

## Active Manifest Invariants
- Ids: unquoted positive integer = existing TFS item (`UPDATE`); non-numeric string = local `CREATE`; omitted/`null` = anonymous `CREATE`; quoted numeric = `TFSSYNC1024`.
- Merge: `defaults.presets` → `defaults` → `item`; item `presets` merge before `item`. `inherit`/`reconcile` bind to the declaring node for `System.Tags` and multi-target links; `reconcile` cascades `item > presets > defaults`.
- Hierarchy is scalar `links.parent` (`int | string | null`; `null` detaches). Write-back is line-preserving and atomic; `--verbose` on `stderr`, `--json` keeps `stdout` JSON-only, exit codes `0`/`1`/`2`.
- `attachments:` paths and local Markdown images stay sandboxed under the manifest directory (`TFSSYNC1027`/`TFSSYNC1028`), upload once per run by SHA-256, and match existing `AttachedFile` relations on `name` + `comment`.

## v0.11.0 — Phase 11 (complete)
- Step 1: ADR-0009 & ADR-0010 accepted; `HtmlToMarkdownConverter` split into tokenizer/parser/renderer/post-processor files with no behavior change.
- Step 2: `query` (WIQL builder, table/`--json`, client-side `--top`) and offline `init` (schema hint, `--with-presets`, `--force`) with unit/CLI tests.
- Step 3: Core attachments (`WorkItemAttachment`, `TFSSYNC1027`/`1028`, YAML/preset merge, JSON schemas, `AttachmentPathResolver`, `MarkdownImageRewriter`, offline validator, `UploadAttachmentAsync`) with unit tests.
- Step 4: Planner/executor/online wiring — `AttachmentSyncCoordinator` (SHA-256 cache, `AttachedFile` dedup, `<img src>` rewrite), `ATTACH`/`IMAGE` rendering, and `attachments`/`attachmentsToAdd` JSON.
- Step 5: Stage 5 parity audit — `examples/06-attachments-and-images/`, validation codes, README, SPEC, CHANGELOG, and plan current.

## Next Action
Merge the `v0.11.0` PR to `main` and tag `v0.11.0`.
