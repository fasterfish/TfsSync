# Project Progress

- **Baseline**: `v0.14.0` release candidate; Phases 0–6 and 8–14 closed (history in `CHANGELOG.md`/`docs/PLAN.md`); Phase 7 dropped.
- **ADRs**: `0001`–`0012` Accepted (see `docs/adr/`).
- **Last verified**: Phase 14 Step 3 — format clean, Release build 0 warnings, **968 passed**, 0 failed, 0 skipped.

## Active Manifest Invariants
- Ids: unquoted positive integer = existing TFS item (`UPDATE`); non-numeric string/local = `CREATE`; omitted/`null` = anonymous; quoted numeric = `TFSSYNC1024`.
- Merge: `defaults.presets` → `defaults` → `item`; item `presets` merge before `item`; `inherit`/`reconcile` bind to declarer and cascade.
- Hierarchy: scalar `links.parent` (`int | string | null`; `null` detaches); write-back line-preserving/atomic; `--verbose` on `stderr`, `--json` on `stdout`, exit `0`/`1`/`2`.
- `attachments:` / local Markdown images sandboxed (`TFSSYNC1027`/`TFSSYNC1028`, including symlink/junction real paths); `descriptionFile`/`presetsPaths` stay trusted relative inputs.
- `vars:` string defaults overridden by `--var`; `{{name}}` single-pass (`\{{` escapes) with `TFSSYNC1029`/`TFSSYNC1030`.
- `--dry-run --online` emits `OnlineFieldChange` + `fieldChanges` and batches reads; `apply --only`/`--with-children` validate selectors before HTTP (exit `2`).

## Phase 14 Complete (v0.14.0)
- Step 1: security/reliability — real-path symlink/junction sandbox, hardened HTML sanitization, unreadable `descriptionFile` (`TFSSYNC1005`), safe `%` image paths, upload retries and 250-char HTTP snippets.
- Step 2: OSS/packaging — `CODE_OF_CONDUCT.md`, Dependabot, issue-template config, `SECURITY.md` trust model, `linux-arm64` release binaries.
- Step 3: Stage 5 parity audit — `version: "1"` CLI/`README`/`docs/SPEC.md` wording, OSS badges, auth/stability docs, `CHANGELOG.md`/plan/progress finalized.

## Next Action
Merge the `v0.14.0` PR (`feat: v0.14.0 phase 14`), tag `v0.14.0`, and run a live TFS smoke-check before cutting `v1.0.0`.
