# ADR-0006: Single-Item YAML Export via `inspect --yaml`

- **Status**: Accepted
- **Date**: 2026-12-09

## Context

`tfssync inspect <id>` currently prints a human-readable console table of fields and relations. For `v0.9.0`, users need to export a single work item into a v0.8 YAML manifest (`id` as an integer for `UPDATE`, `type`, `title`, raw HTML `description`, editable `fields`, and `links` including `parent` and comments), filter displayed/exported fields via `--fields`, and optionally skip server-defined read-only fields without adding external NuGet dependencies.

## Options

1. **Extend `inspect` (`--yaml`, `--fields`, `--all-fields`, optional server read-only skip) with offline editable-field filtering by default**: reuses `inspect` id validation and `TfsConnectionResolver`, filters known system/audit fields offline with zero extra HTTP calls, optionally queries project field metadata (`_apis/wit/fields`) when requested to skip server `readOnly` fields, and emits raw HTML `description` (Markdown conversion deferred).
2. **Add a separate `tfssync pull <id>` command**: introduces a new CLI command and settings surface immediately for single-item export before multi-item or tree export is needed.
3. **Always query server field metadata for every `inspect` run**: fetches project field definitions on every call to detect `readOnly` fields automatically without an opt-in flag.

## Scoring (1–5 against `docs/SPEC.md` criteria)

| Criterion | Opt 1: Extend `inspect` | Opt 2: Separate `pull` | Opt 3: Always query metadata |
| --- | :---: | :---: | :---: |
| Simplicity & Solo Maintainability | 5 | 3 | 3 |
| Performance & Memory | 5 | 4 | 2 |
| Code Cleanliness | 4 | 3 | 3 |
| Ecosystem Maturity | 5 | 5 | 4 |
| Cross-OS & Server/Cloud Compat | 5 | 5 | 3 |
| Extensibility | 4 | 5 | 3 |
| **Total** | **28 / 30** | **25 / 30** | **18 / 30** |

## Decision

Choose **Option 1**: extend `tfssync inspect <id>` with `--yaml`, `--fields`, `--all-fields`, and an opt-in flag to skip server read-only fields, keeping `description` as raw HTML in `v0.9.0`.

## Consequences

- `InspectSettings` and `InspectCommand` gain new options while keeping `--json`/table/error/exit-code contracts intact.
- Default `inspect` and `inspect --yaml` perform a single `GetWorkItemAsync` call; the server `readOnly` lookup (`_apis/wit/fields`) occurs only when explicitly enabled.
- Multi-item/hierarchy export (`pull`) and HTML-to-Markdown conversion remain cleanly separable follow-ups.
