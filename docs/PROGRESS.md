# Project Progress

- **Baseline**: `v0.13.0` shipped; Phases 0–6 and 8–13 closed (history in `CHANGELOG.md`/`docs/PLAN.md`); Phase 7 dropped.
- **ADRs**: `0001`–`0012` Accepted (see `docs/adr/`).
- **Last verified**: Phase 14 Step 2 — format clean, Release build 0 warnings, **968 passed**, 0 failed, 0 skipped.

## Active Manifest Invariants
- Ids: unquoted positive integer = existing TFS item (`UPDATE`); non-numeric string/local = `CREATE`; omitted/`null` = anonymous; quoted numeric = `TFSSYNC1024`.
- Merge: `defaults.presets` → `defaults` → `item`; item `presets` merge before `item`; `inherit`/`reconcile` bind to declarer and cascade.
- Hierarchy: scalar `links.parent` (`int | string | null`; `null` detaches); write-back line-preserving/atomic; `--verbose` on `stderr`, `--json` on `stdout`, exit `0`/`1`/`2`.
- `attachments:` / local Markdown images sandboxed (`TFSSYNC1027`/`TFSSYNC1028`, including symlink/junction real paths); `descriptionFile`/`presetsPaths` stay trusted relative inputs.
- `vars:` string defaults overridden by `--var`; `{{name}}` single-pass (`\{{` escapes) with `TFSSYNC1029`/`TFSSYNC1030`.
- `--dry-run --online` emits `OnlineFieldChange` + `fieldChanges`; `apply --only`/`--with-children` validate selector before HTTP (exit `2`).

## Phase 14 Step 2 Complete
- OSS: added `CODE_OF_CONDUCT.md`, `.github/dependabot.yml` (weekly nuget + actions, 5-PR cap), `.github/ISSUE_TEMPLATE/config.yml`; bug report placeholder refreshed.
- CI/release: `ci.yml` also runs on `fix/**`/`chore/**`; release matrix adds `linux-arm64` cross-compile.
- Packaging/docs: `PublishRepositoryUrl` + package release notes, `SECURITY.md` supported versions/trust model, `.env.example` runtime-first layout, privacy rule in `AGENTS.md`.

## Next Action
Phase 14 Step 3 — Stage 5 parity audit: CLI/docs parity, `v0.8` wording cleanup, `README.md` OSS polish, and `v0.14.0` release notes.
