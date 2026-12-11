# ADR-0012: Rich Online Diffs and Selective Apply

- **Status**: Accepted
- **Date**: 2026-12-11

## Context

`apply --dry-run --online` currently prints only changed field names without showing current vs desired values, so
users must open TFS to learn what actually differs. Applying or previewing a subset of a large manifest also
requires temporarily editing the YAML, which risks committing accidental deletions or partial states.

## Options

1. **Structured `OnlineFieldChange` (`old -> new`) plus `apply --only <ids>`**: `OnlinePlanEvaluator`,
   `PlanRenderer`, and `--json` expose per-field current/desired values; `--only` (with optional
   `--with-children`) selects items and is validated before any HTTP call.
2. **Separate `tfssync diff` command and YAML comment-out workflow**: a new command splits the dry-run contract
   and forces manual manifest edits for partial runs.
3. **Verbose-only raw JSON patch dumps**: noisy HTML payloads, unreadable terminal output, and no selective
   execution.

## Scoring (1–5 against `docs/SPEC.md` criteria)

| Criterion | Opt 1: Field diffs + `--only` | Opt 2: `diff` + comment-out | Opt 3: Raw patch dumps |
| --- | :---: | :---: | :---: |
| Simplicity & Solo Maintainability | 5 | 2 | 4 |
| Performance & Memory | 5 | 4 | 5 |
| Code Cleanliness | 5 | 2 | 2 |
| Ecosystem Maturity | 5 | 3 | 4 |
| Cross-OS & Server/Cloud Compat | 5 | 4 | 5 |
| Extensibility | 5 | 3 | 1 |
| **Total** | **30 / 30** | **18 / 30** | **21 / 30** |

## Decision

Choose **Option 1**: extend the existing online evaluator and plan renderer with structured field changes and add
`apply --only` / `--with-children` selection validated before HTTP.

## Consequences

- `OnlinePlanItem` adds `FieldChanges` (`Field`, `CurrentValue`, `DesiredValue`) while keeping `ChangedFields`
  for `--json` backward compatibility; terminal output renders compact single-line `old -> new` previews with
  truncation for long values and HTML descriptions.
- `apply --only <ids>` accepts comma-separated or repeated local IDs / numeric TFS IDs (with or without `#`),
  works identically for `--dry-run`, `--dry-run --online`, and live `apply`, and `--with-children` includes
  in-manifest descendants.
- Unknown `--only` selectors or selections that omit an uncreated local `CREATE` parent/link dependency fail with
  exit `2` before any HTTP call; existing numeric `UPDATE` targets need not be selected.
