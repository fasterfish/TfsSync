# Project Progress

- **Baseline**: `v0.9.1` shipped and Phases 0–6 closed (history in `CHANGELOG.md` and `docs/PLAN.md`).
- **ADRs**: 0001 presets, 0002 Markdown→TFS HTML, 0003 dual REST client, 0004 packaging, 0005 manifest v0.8, 0006 `inspect --yaml`, 0007 `--markdown` export, 0008 `pull` — all Accepted.
- **Last verified**: full Stage 4 gate after Phase 10 Step 1 — format clean, build 0 warnings, **685 passed**, 0 failed, 0 skipped.

## Active Manifest Invariants
- Ids: unquoted positive integer = existing TFS item (`UPDATE`); non-numeric string = local `CREATE`; omitted/`null` = anonymous `CREATE`; quoted numeric = `TFSSYNC1024`.
- Merge: `defaults.presets` → `defaults` → `item`; item `presets` merge before `item`. `inherit`/`reconcile` bind to the declaring node for `System.Tags` and multi-target links; `reconcile` cascades `item > presets > defaults`.
- Hierarchy is scalar `links.parent` (`int | string | null`; `null` detaches). Write-back is line-preserving and atomic; `--verbose` on `stderr`, `--json` keeps `stdout` JSON-only, exit codes `0`/`1`/`2`.

## v0.10.0 — Phase 10
- Step 1 done: `apply --dry-run --online` uses the read-only `OnlinePlanEvaluator` to report `CREATE`/`UPDATE`/`UNCHANGED`/`ERROR` with changed fields, parent diff, and link adds/removes. `--online` without `--dry-run` exits `2`; read failures exit `1`; `--json` mirrors the tree.
- `OnlinePlanEvaluator` never calls `CreateWorkItemAsync`/`UpdateWorkItemAsync`; plain `--dry-run` stays offline with zero HTTP requests.
- Tests: `OnlinePlanEvaluatorTests` (create/update/unchanged/error isolation, no writes) and `ApplyOnlineDryRunTests` (exit codes, tree, JSON, zero requests).

## Next Action
Phase 10 Step 2 — implement `IHtmlToMarkdownConverter` / `HtmlToMarkdownConverter` and `inspect --yaml --markdown` (ADR-0007).
