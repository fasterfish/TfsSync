# Project Progress

- **Baseline**: `v0.12.1` shipped; Phases 0–6 and 8–12 closed (history in `CHANGELOG.md`/`docs/PLAN.md`); Phase 7 dropped.
- **ADRs**: `0001`–`0012` Accepted (see `docs/adr/`).
- **Last verified**: Phase 13 Step 2 — format clean, Release build 0 warnings, **938 passed**, 0 failed, 0 skipped.

## Active Manifest Invariants
- Ids: unquoted positive integer = existing TFS item (`UPDATE`); non-numeric string/local = `CREATE`; omitted/`null` = anonymous; quoted numeric = `TFSSYNC1024`.
- Merge: `defaults.presets` → `defaults` → `item`; item `presets` merge before `item`; `inherit`/`reconcile` bind to declarer and cascade.
- Hierarchy: scalar `links.parent` (`int | string | null`; `null` detaches); write-back line-preserving/atomic; `--verbose` on `stderr`, `--json` on `stdout`, exit `0`/`1`/`2`.
- `attachments:`/local Markdown images sandboxed (`TFSSYNC1027`/`TFSSYNC1028`); files match `AttachedFile` by `name` + `comment`.
- `vars:` string defaults overridden by `--var`; `{{name}}` single-pass (`\{{` escapes) with `TFSSYNC1029`/`TFSSYNC1030`.
- `--dry-run --online` emits `OnlineFieldChange` + `fieldChanges`; `apply --only`/`--with-children` validate selector before HTTP (exit `2`); unknown options exit `2`.

## Phase 13 — Step 2 Complete
- `TfsHttpClient.cs` (775 lines) split into `TfsHttpClient.cs` (169), `.WorkItems.cs` (262), `.FieldsAndAttachments.cs` (138), `.Transport.cs` (231); `partial` only, zero behavior/API changes.

## Next Action
Phase 13 Step 3 — batch `OnlinePlanEvaluator` reads via `GetWorkItemsBatchAsync` (per-item error fallback) + tests + `v0.13.0` release notes.
