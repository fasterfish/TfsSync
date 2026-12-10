# Project Progress

- **Baseline**: `v0.9.0` shipped and Phases 0–6 closed (history in `CHANGELOG.md` and `docs/PLAN.md`).
- **ADRs**: 0001 presets, 0002 Markdown→TFS HTML, 0003 dual REST client, 0004 packaging, 0005 manifest v0.8, 0006 `inspect --yaml` — all Accepted.
- **Last verified**: full Stage 4 gate after `v0.9.1` polish — format clean, build 0 warnings, **660 passed**, 0 failed, 0 skipped.

## Active Manifest Invariants
- Ids: unquoted positive integer = existing TFS item (`UPDATE`); non-numeric string = local `CREATE`; omitted/`null` = anonymous `CREATE`; quoted numeric = `TFSSYNC1024`.
- Merge: `defaults.presets` → `defaults` → `item`; item `presets` merge before `item`. `inherit`/`reconcile` bind to the declaring node for `System.Tags` and multi-target links; `reconcile` cascades `item > presets > defaults`.
- Hierarchy is scalar `links.parent` (`int | string | null`; `null` detaches). Write-back is line-preserving and atomic; `--verbose` on `stderr`, `--json` keeps `stdout` JSON-only, exit codes `0`/`1`/`2`.

## v0.9.1
- Live-TFS polish: `System.Parent` excluded by default (kept by `--all-fields` / `--fields System.Parent`); exported manifests emit `tfs.project` from `System.TeamProject` and `htmlProfile: plain` for raw HTML descriptions, avoiding `TFSSYNC2001` warnings and double `tfs-description-content` wrapping.
- Tests: selector default/opt-in coverage, exporter project/profile emission, and loader→validator→renderer round trip; `InspectCommandTests` asserts project and plain profile.

## Next Action
Merge to `main` and tag `v0.9.1` from the verified commit.
