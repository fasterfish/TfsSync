# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [0.8.0] - 2026-12-08

### Breaking Changes

- Manifest v0.8.0 uses one identifier, `id`; `key` is rejected with `TFSSYNC1001`. An unquoted
  positive integer updates an existing TFS item, a non-numeric string creates a targetable local
  item, and an omitted/null id creates an anonymous item.
- Hierarchy is `links.parent` (scalar `int | string | null`). Top-level `parent` / `parentId` are
  rejected; `links.parent: null` detaches the hierarchy link.
- Top-level `tags`, `assignedTo`, `areaPath`, `iterationPath`, and `state` are rejected; declare
  them in `fields:` (for tags, `System.Tags` or the `Tags` alias, accepting a list or a
  semicolon-delimited string).
- `descriptionMarkdown` was renamed to `description`; `descriptionFile` is unchanged.
- Presets are `WorkItemTemplate`s with `name` and no `id`; per-item `inline:` is replaced by root
  `inlinePresets` plus `presets:`.
- `System.Title` / `System.Description` in `fields` conflict with `title` / `description`
  (`TFSSYNC1017`); `System.Tags` is now a normal collection field.
- New validation codes `TFSSYNC1024` (quoted numeric id), `TFSSYNC1025` (`links.parent` sequence),
  and `TFSSYNC1026` (policy on a scalar). `TFSSYNC1011`, `TFSSYNC1012`, and `TFSSYNC1018` are
  retired.

### Added

- `inherit` (`extend` default | `override`) controls local composition of `System.Tags` and
  multi-target link types; it binds to the declaring preset, item, or `defaults` body.
- `reconcile` (`append` default | `replace`, including `reconcile.links.default`) controls
  server-side collection synchronization, including exact link-type replacement and tag removal.
- Dictionary `links` with local-id, external-id, and `{ target, comment }` targets, plus scalar
  parent set/reparent/detach handling.
- Local-id write-back replaces created `id` values with assigned TFS ids in place, preserving
  comments, quoting, key order, and line endings.
- `--json` dry-run and live output expose `localId` / `id` and `parentLocalId` / `parentId` instead
  of the legacy `key` fields.
- `dotnet tool` packaging: `dotnet tool install -g TfsSync` installs the `tfssync` command.

### Fixed

- Idempotent `apply` runs no longer report false-positive updates for identity fields such as
  `System.AssignedTo`, `Microsoft.VSTS.Common.ResolvedBy`, or custom user fields when the manifest
  names a user by display name and TFS returns `DisplayName <uniqueName>`; different display names,
  account changes, and empty/non-empty transitions still produce updates. Target: `0.7.2`.
- Preset discovery is lazy: manifests without `presetsPaths` no longer scan an implicit `./presets`
  folder, and only preset files referenced by `defaults` or work items (plus their transitive
  parents) are loaded and validated. Unreferenced files, even malformed ones, are ignored. A named
  preset referenced with no configured directory now fails with a clear `TFSSYNC1006` message.
- Preset, inline-preset, and item fields that name the same field through a short name
  (`Discipline`) and its reference name (`Microsoft.VSTS.Common.Discipline`), in any casing, now
  merge into one entry with last-source precedence, and outgoing create/update patches never repeat
  a `/fields/...` path (fixes `HTTP 400 VS403691: A field cannot be updated more than once in the
  same update`). Target: `0.7.2`.

## [0.7.1] - 2026-12-06

### Fixed

- Idempotent `apply` runs no longer report false-positive `System.Description` updates when
  on-prem TFS normalizes description HTML (unquoted `class`/`id` values, trailing spaces before
  closing block/cell tags); outgoing PATCH HTML is unchanged.

## [0.7.0] - 2026-12-05

### Added

- Normalized manifest schema: `tfs:` (`url`, `auth`, `apiVersion`, `project`), root `writeBack:`,
  root `inlinePresets:`, and preset-shaped `defaults:`.
- Cascading presets: multi-document preset files (`---`), `presetsPaths`, per-item `presets`, and
  `inlinePresets`.
- Arbitrary `links:` maps with built-in and user-defined `linkAliases`, plus full dotted TFS relation
  reference names.
- JSON Schemas for manifests and presets (`schemas/manifest.schema.json`,
  `schemas/preset.schema.json`).
- `--json` output for dry-run and live apply, and `--verbose` diagnostics on `stderr`.
- Single-file, self-contained releases for `win-x64`, `linux-x64`, and `osx-arm64`.

### Changed

- Updates diff fields, tags, numeric values, parent relations, and links client-side; redundant
  operations are dropped and unchanged items are reported as `UNCHANGED` without a `PATCH`.

### Fixed

- Write-back is line-preserving (comments, blank lines, quoting, key order, CRLF/LF) and runs
  whenever at least one item was created, even if deferred linking failed.

[0.8.0]: https://github.com/fasterfish/TfsSync/compare/v0.7.1...v0.8.0
[0.7.1]: https://github.com/fasterfish/TfsSync/releases/tag/v0.7.1
