# Project Progress

- **Baseline**: `v0.9.1` shipped; Phases 0–6 and 8–10 closed (history in `CHANGELOG.md` and `docs/PLAN.md`); Phase 7 dropped.
- **ADRs**: 0001 presets, 0002 Markdown→TFS HTML, 0003 dual REST client, 0004 packaging, 0005 manifest v0.8, 0006 `inspect --yaml`, 0007 `--markdown` export, 0008 `pull` — all Accepted.
- **Last verified**: full Stage 4 gate after Phase 10 Step 5 — format clean, build 0 warnings, **765 passed**, 0 failed, 0 skipped.

## Active Manifest Invariants
- Ids: unquoted positive integer = existing TFS item (`UPDATE`); non-numeric string = local `CREATE`; omitted/`null` = anonymous `CREATE`; quoted numeric = `TFSSYNC1024`.
- Merge: `defaults.presets` → `defaults` → `item`; item `presets` merge before `item`. `inherit`/`reconcile` bind to the declaring node for `System.Tags` and multi-target links; `reconcile` cascades `item > presets > defaults`.
- Hierarchy is scalar `links.parent` (`int | string | null`; `null` detaches). Write-back is line-preserving and atomic; `--verbose` on `stderr`, `--json` keeps `stdout` JSON-only, exit codes `0`/`1`/`2`.

## v0.10.0 — Phase 10 (complete)
- Step 1: `apply --dry-run --online` reports `CREATE`/`UPDATE`/`UNCHANGED`/`ERROR` read-only; plain `--dry-run` stays offline with zero HTTP; `--online` alone exits `2`.
- Step 2: zero-dependency `HtmlToMarkdownConverter`; `inspect --yaml --markdown` emits `description: |` without `htmlProfile: plain`; `--markdown` alone exits `2`.
- Step 3: `workitemsbatch` (200-id chunks, relations expand) and `wiql` in `ITfsClient`; `WorkItemTreeLoader` BFS with cycle protection; `ExportMany` parent-first ordering and `defaults.fields` extraction.
- Step 4: `tfssync pull [<id>]` / `--ids` / `--wiql` with source validation, depth defaults, `--no-defaults`, per-project `--skip-server-readonly`, and atomic BOM-free `--output`.
- Step 5: parity — `examples/05-pulled-subtree-markdown`, README CLI reference/examples/lifecycle, `docs/SPEC.md`, `CHANGELOG.md` aligned; gate green.

## Next Action
Merge the `v0.10.0` PR to `main` and tag `v0.10.0`.
