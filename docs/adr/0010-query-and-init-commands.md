# ADR-0010: Dedicated `query` and `init` Commands

- **Status**: Accepted
- **Date**: 2026-12-11

## Context

`tfssync pull --wiql` can answer ad-hoc WIQL questions, but it always produces a manifest, which is heavy for
read-only exploration. New users also start from a hand-written `manifest.yaml` and frequently get the schema
hint, `presetsPaths`, or folder layout wrong. Both needs are currently served by documentation snippets rather
than by the CLI contract.

## Options

1. **Dedicated `tfssync query` and `tfssync init` commands**: `query` renders a read-only table or `--json`,
   `init` scaffolds a valid manifest and optional presets directory offline.
2. **Extend `pull` and `validate` with mode flags** (for example `pull --table` and `validate --init`): one more
   flag surface on commands that already carry source/exclusion semantics, mixing read-only display with
   manifest generation.
3. **Documentation-only WIQL recipes and copy-paste manifest templates**: no new code, but no discoverability,
   no schema hint, and no guardrails against overwriting files or malformed scaffolds.

## Scoring (1–5 against `docs/SPEC.md` criteria)

| Criterion | Opt 1: `query` + `init` | Opt 2: Overload `pull`/`validate` | Opt 3: Docs only |
| --- | :---: | :---: | :---: |
| Simplicity & Solo Maintainability | 5 | 3 | 5 |
| Performance & Memory | 5 | 4 | 5 |
| Code Cleanliness | 5 | 2 | 2 |
| Ecosystem Maturity | 5 | 5 | 5 |
| Cross-OS & Server/Cloud Compat | 5 | 5 | 4 |
| Extensibility | 4 | 2 | 1 |
| **Total** | **29 / 30** | **21 / 30** | **22 / 30** |

## Decision

Choose **Option 1**: add a dedicated read-only `tfssync query` command and an offline `tfssync init` command,
sharing existing field-selection, JSON, and YAML primitives.

## Consequences

- `query` reuses `QueryWorkItemIdsAsync` + `GetWorkItemsBatchAsync` (zero new REST endpoints) and applies
  `--top` client-side before the batch fetch, preserving `ITfsClient` compatibility across Server & Cloud.
- `init` emits a valid v0.8 `manifest.yaml` with a `# yaml-language-server` schema hint, creates `presets/`
  with `presetsPaths: [./presets]` when `--with-presets` is passed (matching `ManifestLoader`), and refuses to
  overwrite existing files unless `--force` is set.
- `query` never writes to TFS; both commands keep stdout/stderr separation and exit codes `0`/`1`/`2`.
- Help text, README usage examples, and CLI tests cover table output, `--json`, `--top`, `--with-presets`,
  `--force`, and the overwrite refusal path.
