# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [0.14.0] - 2026-12-12

### Security

- Resolved symbolic links and NTFS junctions across path segments in `AttachmentPathResolver`,
  rejecting attachments or local Markdown images whose real target escapes the manifest directory
  (`TFSSYNC1028`).
- Hardened `HtmlTransformer` against nested unsafe-element bypasses (fixed-point stripping),
  quote-splitting `>` inside attributes, slash-separated attributes (`<img/onerror=...>`), and
  HTML-entity-encoded `javascript:` / `vbscript:` / `data:text/html` URL schemes.

### Fixed

- Reported unreadable `descriptionFile` files with `TFSSYNC1005` instead of silently treating the
  description as empty.
- Handled percent-sign and HTML-encoded ampersand (`&amp;`) local image filenames safely without
  throwing `UriFormatException`, and avoided hashing inline image files twice per upload.
- Added transient retry (`429` / `503` with `Retry-After` / backoff) to `UploadAttachmentAsync` and
  capped inline non-JSON error snippets in `TfsApiException.Message` at 250 characters while keeping
  full `ResponseBody` truncation at 4096 characters.

### Changed

- Added OSS repository infrastructure (`CODE_OF_CONDUCT.md`, `.github/dependabot.yml`,
  `.github/ISSUE_TEMPLATE/config.yml`), documented the trust model in `SECURITY.md`, refreshed
  `.env.example`, enabled `PublishRepositoryUrl` / `PackageReleaseNotes`, expanded `ci.yml` triggers
  (`fix/**`, `chore/**`), and added `linux-arm64` single-file binaries to `release.yml`.
- Standardized user-facing CLI descriptions, `README.md`, and `docs/SPEC.md` on `version: "1"`
  manifest wording and documented cross-OS NTLM/PAT auth and SemVer stability guarantees.

## [0.13.0] - 2026-12-12

### Changed

- `apply --dry-run --online` (`OnlinePlanEvaluator`) now prefetches 2 or more managed `UPDATE`
  work items in chunked `workitemsbatch` requests instead of issuing N sequential `GET` calls,
  automatically falling back to per-item reads on missing items or batch errors to preserve
  per-item error isolation.
- Split `WorkItemManifestExporter` and `TfsHttpClient` into compact, cohesive partial files
  without changing public APIs or runtime behavior.

## [0.12.1] - 2026-12-12

### Fixed

- Normalized HTML void-element self-closing syntax (`<img ... />`, `<br />`, `<hr />`) in
  `DescriptionHtmlComparer`, so on-prem TFS stripping `/>` on save no longer causes false-positive
  `System.Description` updates for unchanged Markdown images or horizontal rules.
- Enabled strict CLI option parsing (`UseStrictParsing`) so unknown flags fail with exit code `2`
  instead of being silently ignored.

## [0.12.0] - 2026-12-11

### Added

- Manifest variables (ADR-0011): root `vars:` string defaults plus repeatable
  `--var KEY=VALUE` overrides on `validate`, `apply`, and `render-html`, with single-pass
  `{{name}}` interpolation (`[A-Za-z_][A-Za-z0-9_-]*`, `\{{` escapes a literal `{{`) across
  connection settings, item text, fields, link comments, attachments, and presets.
  Unresolved placeholders fail with `TFSSYNC1029`; malformed names, values, placeholders, or
  `--var` assignments fail with `TFSSYNC1030`. The manifest JSON schema declares `vars`, and
  `examples/07-vars-and-template/` demonstrates defaults, overrides, and escaping.
- Reusable template export through `tfssync pull --as-template` (ADR-0011): pulled numeric ids
  become deterministic local string ids, internal `links.parent` and inter-item link targets are
  rewritten to those ids, external numeric targets stay numeric, and `writeBack: false` is emitted
  so repeated applies do not overwrite the template.
- Rich read-only online diffs (ADR-0012): `OnlineFieldChange` exposes per-field current and desired
  values, terminal output renders `FIELD <name>: old -> new` with collapsed whitespace, HTML-stripped
  and truncated previews, and `--json` adds untruncated `fieldChanges` beside `changedFields`.
- Selective execution (ADR-0012): `tfssync apply --only <ids>` and `--with-children` work across
  `--dry-run`, `--dry-run --online`, and live `apply`, validating unknown selectors and missing
  uncreated local `CREATE` dependencies with exit `2` before any HTTP call.

## [0.11.1] - 2026-12-11

### Fixed

- Inline Markdown images now upload under content-addressed filenames (`<name>.<sha256-8>.<ext>`) and
  reuse matching attachment URLs already present in `System.Description` during `apply` and
  `apply --dry-run --online`, making unchanged runs idempotent while still detecting modified image
  files.
- Replaced `architecture.svg` with a raster `architecture.png` in
  `examples/06-attachments-and-images/` because TFS / Azure DevOps serves `.svg` attachments with
  `application/octet-stream` and `nosniff`, preventing browsers from rendering them in `<img>`.
- Nested existing items referencing an in-manifest numeric `links.parent` under their parent node in
  `apply --dry-run` and `apply --dry-run --online` trees, and documented quoting `'@Me'` in PowerShell
  for `tfssync query`.

## [0.11.0] - 2026-12-11

### Added

- Declarative `attachments:` (manifest, `defaults`, presets, and JSON schemas) plus automatic upload and
  `<img src>` rewriting for local Markdown images through
  `POST {project}/_apis/wit/attachments`, with manifest-directory sandboxing
  (`TFSSYNC1027`/`TFSSYNC1028`), per-run SHA-256 upload deduplication, idempotent `AttachedFile`
  matching, and read-only dry-run/online display (ADR-0009).
- `tfssync query` read-only table and `--json` output for raw `--wiql` or structured filters
  (`--state`, `--type`, `--area`, `--iteration`, `--assigned-to`, `--tag`) with client-side `--top`
  (ADR-0010).
- `tfssync init` offline manifest scaffolding with `# yaml-language-server` schema hints,
  `--with-presets`, and `--force` overwrite protection (ADR-0010).
- `examples/06-attachments-and-images/` runnable example.

### Changed

- Decomposed `HtmlToMarkdownConverter` into compact internal tokenizer, parser, renderer, and
  post-processor files without changing conversion behavior.

## [0.10.0] - 2026-12-10

### Added

- `apply --dry-run --online` queries the live TFS state read-only and reports a
  `CREATE`/`UPDATE`/`UNCHANGED`/`ERROR` tree with the changed fields, parent diff, and link
  additions/removals; `--json` mirrors the same tree, plain `--dry-run` stays strictly offline
  with zero HTTP, and `--online` without `--dry-run` exits `2`.
- Zero-dependency HTML -> Markdown conversion (ADR-0007) through `--markdown` on `inspect --yaml`
  and `pull`; exported descriptions are clean `description: |` blocks without `htmlProfile: plain`,
  and `--markdown` without `--yaml` exits `2`.
- `tfssync pull` exports a subtree (`<id>`), an `--ids` list, or `--wiql` results into one v0.8
  manifest (ADR-0008): `workitemsbatch` in 200-id chunks with `$expand=relations` plus `wiql`
  queries, topological parent-first ordering, shared-field deduplication into `defaults.fields`
  (`--no-defaults`), `--depth` defaults, atomic `-o`/`--output`, and per-project
  `--skip-server-readonly`.
- `examples/05-pulled-subtree-markdown/manifest.yaml` demonstrates a real
  `tfssync pull 4240 --markdown` export.

## [0.9.1] - 2026-12-10

### Fixed

- `inspect` and `inspect --yaml` exclude the read-only `System.Parent` field by default, so it no
  longer duplicates `links.parent`; `--all-fields` and `--fields System.Parent` still show it.
- `inspect --yaml` emits `htmlProfile: plain` for exported raw HTML descriptions, preventing
  `render-html` and `apply` from wrapping TFS HTML in a second `tfs-description-content` container.
- `inspect --yaml` emits `tfs.project` from `System.TeamProject`, eliminating `TFSSYNC2001`
  warnings while command-line `--project` and `TFS_PROJECT` overrides still apply.

## [0.9.0] - 2026-12-10

### Added

- `inspect --yaml` exports one work item as a single-item v0.8 manifest on `stdout`: integer `id`
  for `UPDATE`, `type`, `title`, raw HTML `description`, editable `fields`, and `links` including
  `parent` and comments.
- `inspect` filters to editable fields offline by default; `--fields` accepts comma-separated
  reference names or trailing-wildcard masks such as `Custom.*`, `--all-fields` keeps
  system/audit/read-only fields, and the optional `--skip-server-readonly` queries project field
  metadata (`_apis/wit/fields`) to hide fields the server marks read-only.

### Fixed

- `Ctrl+C` cancellation exits `1` with a clean message and no `TaskCanceledException` stack trace.
- `validate` observes the cancellation token, so an interrupted run stops promptly.

## [0.8.1] - 2026-12-09

### Fixed

- Preset `reconcile` policies cascade as `item > presets > defaults`, so a preset that declares
  `reconcile` is no longer shadowed by `defaults`.
- Only hierarchy (`links.parent`) cycles are rejected; non-parent link cycles no longer abort
  validation.
- Deferred forward links are grouped per relation type and preserve their `comment` on the second
  pass.
- Numeric diffing compares values by value and excludes `System.Title` and thousands separators,
  eliminating false-positive updates for formatted numbers.
- Write-back also rewrites local ids inside `links:` and replaces the manifest atomically through a
  same-directory temp file, preserving comments, quoting, key order, and CRLF/LF.
- `htmlProfile`, `fieldAliases`, and `linkAliases` may be declared on individual items, with
  `item > preset > defaults` precedence.
- Duplicate positive integer TFS ids (`TFSSYNC1009`), integer overflow in ids and link targets, and
  signed quoted numeric strings such as `"-123"` / `"+123"` (`TFSSYNC1024`) are rejected.
- HTML sanitization is tag-scoped and also strips `<iframe>`, `<object>`, and `<embed>`; `on*`
  attributes and `javascript:` URLs are removed only inside real tags, never from plain or code text.
- HTTP 203 responses and non-JSON bodies now surface as clear `TfsApiException` failures instead of
  being treated as successful payloads.
- `--json` keeps `stdout` strictly JSON-only (errors and warnings go to `stderr`), and the dry-run
  payload reports `clearsParent`, `tagsDeclared`, `tags`, and the effective `reconcile` policy.
- `inspect` pre-validates the id, so `0`, negative, and non-numeric ids exit `2` before any request.
- Connection URLs reject query strings, fragments, and embedded userinfo before a request is sent.
- `release.yml` runs the GitHub Release job with least-privilege `permissions`.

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
  account changes, and empty/non-empty transitions still produce updates.
- Preset discovery is lazy: manifests without `presetsPaths` no longer scan an implicit `./presets`
  folder, and only preset files referenced by `defaults` or work items (plus their transitive
  parents) are loaded and validated. Unreferenced files, even malformed ones, are ignored. A named
  preset referenced with no configured directory now fails with a clear `TFSSYNC1006` message.
- Preset, inline-preset, and item fields that name the same field through a short name
  (`Discipline`) and its reference name (`Microsoft.VSTS.Common.Discipline`), in any casing, now
  merge into one entry with last-source precedence, and outgoing create/update patches never repeat
  a `/fields/...` path (fixes `HTTP 400 VS403691: A field cannot be updated more than once in the
  same update`).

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

[0.14.0]: https://github.com/fasterfish/TfsSync/compare/v0.13.0...v0.14.0
[0.13.0]: https://github.com/fasterfish/TfsSync/compare/v0.12.1...v0.13.0
[0.12.1]: https://github.com/fasterfish/TfsSync/compare/v0.12.0...v0.12.1
[0.12.0]: https://github.com/fasterfish/TfsSync/compare/v0.11.1...v0.12.0
[0.11.1]: https://github.com/fasterfish/TfsSync/compare/v0.11.0...v0.11.1
[0.11.0]: https://github.com/fasterfish/TfsSync/compare/v0.10.0...v0.11.0
[0.10.0]: https://github.com/fasterfish/TfsSync/compare/v0.9.1...v0.10.0
[0.9.0]: https://github.com/fasterfish/TfsSync/compare/v0.8.1...v0.9.0
[0.8.1]: https://github.com/fasterfish/TfsSync/compare/v0.8.0...v0.8.1
[0.8.0]: https://github.com/fasterfish/TfsSync/compare/v0.7.1...v0.8.0
[0.7.1]: https://github.com/fasterfish/TfsSync/releases/tag/v0.7.1
