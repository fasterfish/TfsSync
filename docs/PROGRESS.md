# Project Progress

- **Baseline**: `v0.13.0` release candidate; Phases 0–6 and 8–13 closed (history in `CHANGELOG.md`/`docs/PLAN.md`); Phase 7 dropped.
- **ADRs**: `0001`–`0012` Accepted (see `docs/adr/`).
- **Last verified**: Phase 13 Step 3 — format clean, Release build 0 warnings, **944 passed**, 0 failed, 0 skipped.

## Active Manifest Invariants
- Ids: unquoted positive integer = existing TFS item (`UPDATE`); non-numeric string/local = `CREATE`; omitted/`null` = anonymous; quoted numeric = `TFSSYNC1024`.
- Merge: `defaults.presets` → `defaults` → `item`; item `presets` merge before `item`; `inherit`/`reconcile` bind to declarer and cascade.
- Hierarchy: scalar `links.parent` (`int | string | null`; `null` detaches); write-back line-preserving/atomic; `--verbose` on `stderr`, `--json` on `stdout`, exit `0`/`1`/`2`.
- `attachments:`/local Markdown images sandboxed (`TFSSYNC1027`/`TFSSYNC1028`); files match `AttachedFile` by `name` + `comment`.
- `vars:` string defaults overridden by `--var`; `{{name}}` single-pass (`\{{` escapes) with `TFSSYNC1029`/`TFSSYNC1030`.
- `--dry-run --online` emits `OnlineFieldChange` + `fieldChanges`; `apply --only`/`--with-children` validate selector before HTTP (exit `2`); unknown options exit `2`.

## Phase 13 Complete
- Step 1: `WorkItemManifestExporter.cs` (709 lines) split into compact cohesive files (<= 300 lines each), zero behavior change.
- Step 2: `TfsHttpClient.cs` (775 lines) split into `TfsHttpClient.cs` (169), `.WorkItems.cs` (262), `.FieldsAndAttachments.cs` (138), `.Transport.cs` (231); `partial` only.
- Step 3: `OnlinePlanEvaluator` prefetches 2+ managed `UPDATE` items via `GetWorkItemsBatchAsync` (deduped, plan order) with per-item `GetWorkItemAsync` fallback for missing ids/batch failures; 5 unit + 1 CLI test.

## Next Action
Merge the `v0.13.0` PR (`feat: v0.13.0 phase 13`), tag `v0.13.0` after the release gate.
