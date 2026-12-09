# Project Progress

- **Baseline**: `v0.8.1` shipped and Phases 0–6 closed (history in `CHANGELOG.md` and `docs/PLAN.md`); pre-`v0.9.0` hardening is complete.
- **ADRs**: 0001 presets, 0002 Markdown→TFS HTML, 0003 dual REST client, 0004 packaging, 0005 manifest v0.8 — all Accepted.
- **Last verified**: full Stage 4 gate — format clean, build 0 warnings, **629 passed**, 0 failed, 0 skipped.

## Active v0.8 Invariants
- Ids: unquoted positive integer = existing TFS item (`UPDATE`); non-numeric string = local `CREATE`; omitted/`null` = anonymous `CREATE`; quoted numeric = `TFSSYNC1024`.
- Merge: `defaults.presets` → `defaults` → `item`; item `presets` merge before `item`. `inherit`/`reconcile` bind to the declaring node for `System.Tags` and multi-target links; `reconcile` cascades `item > presets > defaults`.
- Hierarchy is scalar `links.parent` (`int | string | null`; `null` detaches). Write-back is line-preserving and atomic; `--verbose` on `stderr`, `--json` keeps `stdout` JSON-only, exit codes `0`/`1`/`2`.

## Pre-v0.9.0 Hardening
- Step 1: `Ctrl+C` no longer leaks `TaskCanceledException`; `validate` checks the token; `.editorconfig` deduplicated; Core `CA2007` re-enabled.
- Step 2: `docs/validation-codes.md` aligned; docs refreshed; `ValidationCodesParityTests` (3 tests).
- Step 3: `links:` scanning/rewriting in `ManifestLinkReferencePatcher`; linear flow-separator scan; flow edge-case test.
- Step 4: `ManifestValidator` delegates to `WorkItemIdValidator`/`WorkItemLinkValidator`; behavior unchanged; tests split.
- Step 5: `YamlDocumentSupport` split into `YamlLinksBuilder`, `YamlPolicyAndLegacySupport`, `YamlFieldAndPresetBuilder`; behavior unchanged.
- Step 6 (complete): `SyncExecutor` split into `FieldOperationFilter`, `SyncOutcomeFormatter`, `DeferredLinkApplier`; `CliCommandTests` split by command. Scoped 71 + 64 passed; full gate **629 passed**.

## Next Action
Start `v0.9.0` feature work with Stage 1 scope.
