# Project Progress

- **Baseline**: `v0.13.0` shipped; Phases 0–6 and 8–13 closed (history in `CHANGELOG.md`/`docs/PLAN.md`); Phase 7 dropped.
- **ADRs**: `0001`–`0012` Accepted (see `docs/adr/`).
- **Last verified**: Phase 14 Step 1 — format clean, Release build 0 warnings, **968 passed**, 0 failed, 0 skipped.

## Active Manifest Invariants
- Ids: unquoted positive integer = existing TFS item (`UPDATE`); non-numeric string/local = `CREATE`; omitted/`null` = anonymous; quoted numeric = `TFSSYNC1024`.
- Merge: `defaults.presets` → `defaults` → `item`; item `presets` merge before `item`; `inherit`/`reconcile` bind to declarer and cascade.
- Hierarchy: scalar `links.parent` (`int | string | null`; `null` detaches); write-back line-preserving/atomic; `--verbose` on `stderr`, `--json` on `stdout`, exit `0`/`1`/`2`.
- `attachments:` / local Markdown images sandboxed (`TFSSYNC1027`/`TFSSYNC1028`, including symlink/junction real paths); files match `AttachedFile` by `name` + `comment`.
- `vars:` string defaults overridden by `--var`; `{{name}}` single-pass (`\{{` escapes) with `TFSSYNC1029`/`TFSSYNC1030`.
- `--dry-run --online` emits `OnlineFieldChange` + `fieldChanges`; `apply --only`/`--with-children` validate selector before HTTP (exit `2`); unknown options exit `2`.

## Phase 14 Step 1 Complete
- Symlink-safe sandbox: resolver walks every path segment via a `ResolveLinkTarget` seam (16 hops), resolves relative targets, and rejects escapes with `TFSSYNC1028`; deterministic seam tests plus real Unix symlink coverage (0 skipped on Windows).
- HTML: fixed-point element stripping, quote-aware tags, `[\s/]+` attributes, and entity-decoded `javascript:`/`vbscript:`/`data:text/html` removal; prose/`<code>` untouched.
- Reliability: unreadable `descriptionFile` → `TFSSYNC1005`; safe `%` image path decoding; single SHA-256 hash per inline image; attachment upload retries for 429/503 (no 500); 250-char HTTP error snippets.

## Next Action
Phase 14 Step 2 — OSS & packaging hygiene (Mode B), then Step 3 parity audit before tagging `v0.14.0`.
