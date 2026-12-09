# Project Progress

- **Baseline**: `v0.8.1` shipped and Phases 0–6 closed (history lives in `CHANGELOG.md` and `docs/PLAN.md`). Active work: pre-`v0.9.0` hardening.
- **ADRs**: 0001 presets, 0002 Markdown→TFS HTML, 0003 dual REST client, 0004 packaging, 0005 manifest v0.8 unification — all Accepted.
- **Last verified**: full Stage 4 gate — format clean, build 0 warnings, `dotnet test --solution TfsSync.slnx -c Release --filter "Category!=Integration"` → **629 passed**, 0 failed, 0 skipped.

## Active v0.8 Invariants
- Ids: unquoted positive integer = existing TFS item (`UPDATE`); non-numeric string = local `CREATE`; omitted/`null` = anonymous `CREATE`; quoted numeric string = `TFSSYNC1024`.
- Merge: `defaults.presets` → `defaults` → `item`; item `presets` merge `item.presets` before `item`. `inherit`/`reconcile` bind to the declaring node for `System.Tags` and multi-target links; `reconcile` cascades `item > presets > defaults`.
- Hierarchy is scalar `links.parent` (`int | string | null`; `null` detaches). Write-back is line-preserving and atomic, rewriting created ids plus `links:` references; `--verbose` stays on `stderr`, `--json` keeps `stdout` JSON-only, exit codes are `0`/`1`/`2`.

## Pre-v0.9.0 Hardening
- Step 1 done: `Ctrl+C` no longer leaks `TaskCanceledException` (stderr message + exit `1`), `validate` checks the token up front, `.editorconfig` deduplicated, Core `CA2007` re-enabled with 0 warnings.
- Step 2 done: `docs/validation-codes.md` aligned with `v0.8.1` (`htmlProfile`, duplicate TFS ids, per-item aliases, signed quoted numerics, overflow); `README.md`, `CHANGELOG.md`, `SECURITY.md`, `docs/SPEC.md`, and `docs/PLAN.md` refreshed; `ValidationCodesParityTests` (3 tests) keeps every active code in the summary table and section headings.
- Step 3 done: `links:` scanning/rewriting extracted to `ManifestLinkReferencePatcher`; flow separator detection is now one linear pass with `(depth, inSingle, inDouble, escape)` state (no per-comma rescans). `ManifestIdPatcher.Patch` signature, line-preserving output, atomic write-back, and anonymous `item[index]` insertion unchanged; new flow edge-case test (commas/quotes/brackets in comments) — 629 tests pass.
- Step 4 done: `ManifestValidator` delegates ids to `WorkItemIdValidator` and link/parent-cycle handling to `WorkItemLinkValidator`; `Validate` signature, XML docs, diagnostics, locations, dedup order, and `clearsParent` behavior unchanged. Tests split into `WorkItemIdValidatorTests`/`WorkItemLinkValidatorTests`; full Stage 4 gate — format clean, build 0 warnings, **629 passed**.

- Step 5 done: `YamlDocumentSupport` split into `YamlLinksBuilder`, `YamlPolicyAndLegacySupport`, and `YamlFieldAndPresetBuilder`; facade signatures, XML docs, diagnostics, and locations unchanged. Scoped tests 99 passed; full Stage 4 gate — format clean, build 0 warnings, **629 passed**, 0 skipped.

## Next Action
Step 6: decompose `SyncExecutor.cs` and `CliCommandTests.cs`.
