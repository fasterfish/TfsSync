# ADR-0011: Manifest Variables and Reusable Templates

- **Status**: Accepted
- **Date**: 2026-12-11

## Context

Teams reuse recurring sprint/release work item trees — hand-authored or pulled from TFS — across iterations and
projects. Today each reuse requires copying the manifest and hand-editing titles, iteration paths, tags, and
numeric IDs, which is error-prone and invisible to offline validation.

## Options

1. **Declarative `vars:` + CLI `--var key=value` with `{{name}}` interpolation**: manifest-level string defaults
   overridden per invocation; offline failures `TFSSYNC1029` (unresolved variable) / `TFSSYNC1030` (invalid name
   or `--var` syntax); `pull --as-template` exports deterministic local string ids with `writeBack: false`.
2. **External template preprocessor** (Scriban/Jinja/envsubst) outside `tfssync`: no new core code, but adds
   external tooling, breaks offline schema/validation diagnostics, and splits error reporting across tools.
3. **Environment-variable substitution only** (`$VAR`): familiar to shell users, but collides with PowerShell
   expansion, has no manifest defaults, and cannot cleanly express reusable pulled templates.

## Scoring (1–5 against `docs/SPEC.md` criteria)

| Criterion | Opt 1: `vars:` + `--var` | Opt 2: External preprocessor | Opt 3: Env vars only |
| --- | :---: | :---: | :---: |
| Simplicity & Solo Maintainability | 5 | 2 | 4 |
| Performance & Memory | 5 | 4 | 5 |
| Code Cleanliness | 5 | 3 | 3 |
| Ecosystem Maturity | 4 | 5 | 5 |
| Cross-OS & Server/Cloud Compat | 5 | 3 | 2 |
| Extensibility | 5 | 2 | 1 |
| **Total** | **29 / 30** | **19 / 30** | **20 / 30** |

## Decision

Choose **Option 1**: built-in `vars:` defaults plus repeatable `--var key=value` overrides, resolved by a
`TemplateInterpolator` before validation and planning.

## Consequences

- `vars:` in `manifest.yaml` supplies string defaults; repeatable `--var key=value` on `validate`, `apply`, and
  `render-html` overrides them.
- Interpolation uses `{{name}}` (`[A-Za-z_][A-Za-z0-9_-]*`, `\{{` escapes literal `{{`) across `tfs.project`,
  `tfs.url`, item `title`, `description`, `descriptionFile` path and contents, `fields`, `links` comments, and
  `attachments` (`path`, `name`, `comment`). Unresolved variables fail offline with `TFSSYNC1029`; invalid names
  or `--var` syntax fail with `TFSSYNC1030`.
- `pull --as-template` converts pulled numeric IDs to deterministic local string IDs, rewrites internal
  `links.parent` and inter-item link targets to those local IDs (keeping external numeric targets untouched),
  and emits `writeBack: false` so repeated template applies do not overwrite the template file.
- `schemas/manifest.schema.json` gains the optional `vars` property.
