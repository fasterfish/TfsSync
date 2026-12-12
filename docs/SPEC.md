# Technical Specification — TfsSync

## 1. Purpose
Open-source **.NET 10** CLI (`tfssync`) for declaring, validating, planning, and syncing work item hierarchies (Epic -> Feature -> User Story -> Task / Bug) to **self-hosted Azure DevOps Server / TFS**, while remaining 100% API-compatible with **Azure DevOps Services (Cloud)** for integration testing and broader open-source usability.

## 2. Core Functional Requirements
- **Cascading YAML Presets**: Reusable base presets referenced via `presets` and overridden by team/task presets; recursive inheritance with cycle detection; deterministic merge rules. `inherit` (`extend` default | `override`) controls local composition of collection fields and multi-target link types and binds to the declaring node.
- **Manifest Hierarchy (version: "1")**: Flat `items` list with a unified `id` (unquoted positive integer = update; non-numeric string = targetable create; omitted = anonymous create), `presets`, `type`, `title`, inline `description` or external `descriptionFile`, `htmlProfile`, dictionary `links`, `attachments`, `fields`, `inherit`, and `reconcile`. Hierarchy is the scalar `links.parent` (`int | string | null`; `null` detaches). `attachments` lists manifest-relative paths or `{ path, name, comment }` entries and is inherited across presets and `defaults`; every declared file and local Markdown image is validated offline inside the manifest-directory sandbox (`TFSSYNC1027` missing/unreadable, `TFSSYNC1028` absolute, escaping, or symlink/junction path whose real target leaves the manifest directory). Parent cycles, self-parenting, unknown local ids, policy misuse, and legacy v0.7 properties are rejected; the planner orders dependencies (parents and linked local ids) first.
- **Manifest Variables & Reusable Templates (v0.12)**: Root `vars:` supplies string defaults, overridden by repeatable CLI `--var KEY=VALUE` on `validate`, `apply`, and `render-html`. A single-pass `TemplateInterpolator` expands `{{name}}` (`[A-Za-z_][A-Za-z0-9_-]*`; `\{{` escapes a literal `{{`) before validation and planning across `tfs.*`, item `type` / `title` / `description` / `descriptionFile`, `fields`, link comments, attachments, and presets, reporting `TFSSYNC1029` (undefined) / `TFSSYNC1030` (malformed). `pull --as-template` exports deterministic local string ids, rewrites internal `links.parent` and inter-item links, preserves external numeric targets, and emits `writeBack: false` so the template stays reusable (ADR-0011).
- **Rich Online Diffs & Selective Apply (v0.12)**: `OnlineFieldChange` adds per-field current/desired values to `apply --dry-run --online` (`FIELD <name>: old -> new`, HTML-stripped and truncated in the terminal; untruncated `fieldChanges` beside `changedFields` in `--json`). `apply --only <ids>` accepts comma-separated or repeated local/numeric ids and works for plain `--dry-run`, `--dry-run --online`, and live `apply`; `--with-children` adds in-manifest descendants. `OnlinePlanEvaluator` batches 2+ managed `UPDATE` reads through chunked `workitemsbatch` requests with a per-item `GET` fallback on missing items or batch errors. Unknown selectors or missing uncreated local `CREATE` dependencies exit `2` before any HTTP call (ADR-0012).
- **Markdown -> TFS HTML Pipeline**: `Markdig` (`UseAdvancedExtensions()`) + deterministic post-processing profiles (`plain`, `default`, `inline-styled`). Always strips `<style>` and `<script>` tags and hardens `HtmlTransformer` against nested unsafe-element bypasses (fixed-point stripping), quote-splitting `>` inside attributes, slash-separated attributes (`<img/onerror=...>`), and HTML-entity-encoded `javascript:` / `vbscript:` / `data:text/html` URL schemes; optional safe inline styles for tables, code blocks, and blockquotes so formatting survives TFS Web UI without admin CSS privileges. The reverse direction converts TFS HTML back to Markdown for `--markdown` exports with a zero-dependency `HtmlToMarkdownConverter` (ADR-0007); exported Markdown omits `htmlProfile: plain` so a re-apply renders it once.
- **TFS / Azure DevOps REST Client**:
  - Direct `HttpClient` + `System.Text.Json` source generation (`application/json-patch+json`).
  - Dual-target URL design: `{CollectionBaseUrl}{Project}/_apis/wit/...` (works identically for `https://tfs.local/tfs/DefaultCollection/` and `https://dev.azure.com/{org}/`).
  - Default `api-version=6.0` (configurable), supported identically by Azure DevOps Server 2020/2022+ and Azure DevOps Services Cloud.
  - Bulk reads through `workitemsbatch` (up to 200 ids per request, `$expand=relations`) and WIQL id queries through `wiql`, both on `api-version=6.0`, so a `pull` costs one request per 200 items plus one query.
  - Attachments upload through `POST {project}/_apis/wit/attachments?fileName=...` with `application/octet-stream`; one coordinator per run deduplicates identical content by SHA-256 and rewrites local Markdown `<img src>` values to the returned URLs. Idempotent re-runs match existing `AttachedFile` relations on `Attributes` (`name` plus optional `comment`).
  - Auth modes: `Ntlm` (`UseDefaultCredentials = true`, Windows on-prem) and `Pat` (Basic Auth `:{pat}`, cross-OS on-prem & Cloud).
  - Resiliency: timeouts, transient retry (429 / 5xx with `Retry-After` / backoff), typed `TfsApiException` without leaking secrets.
- **CLI Commands (`tfssync`)**:
  - `inspect <id> [--yaml] [--markdown] [--fields <list>] [--all-fields] [--skip-server-readonly]` — fetch and render work item fields and parent/child relations. `--yaml` emits a single-item `version: "1"` manifest (integer `id`, `type`, `title`, raw HTML `description`, editable `fields`, `links`); fields are filtered to editable ones offline by default, `--fields` takes comma-separated reference names or masks such as `Custom.*`, `--all-fields` keeps system/audit/read-only fields, and `--skip-server-readonly` optionally queries project field metadata (`_apis/wit/fields`) to hide server read-only fields. `--markdown` (with `--yaml`) converts the HTML description to Markdown and omits `htmlProfile: plain`; `--markdown` alone exits `2`.
  - `validate <manifest> [--var <KEY=VALUE>]` — offline preset/variable resolution, schema/rule validation, error report (exit code `2` on validation failure).
  - `render-html <path> [--profile ...] [--var <KEY=VALUE>]` — preview sanitized TFS HTML for a `.md` file or manifest.
  - `apply <manifest> [--dry-run] [--online] [--only <ids>] [--with-children] [--var <KEY=VALUE>]` — render a deterministic `CREATE` / `UPDATE` plan with `PARENT`, per-type `LINK` policy, `ATTACH`, and local-image `IMAGE` lines, or execute it dependency-first: map created local ids to new ids (`System.LinkTypes.Hierarchy-Reverse`), link to external ids directly, upload declared attachments and local Markdown images (ADR-0009), isolate branch failures, print summary table. `--dry-run` stays strictly offline with zero HTTP; `--dry-run --online` reads the current TFS state (no writes) and reports the live `CREATE` / `UPDATE` / `UNCHANGED` / `ERROR` tree with per-field `FIELD <name>: old -> new` previews, parent diff, link changes, and `+ ATTACH` additions (`--json` mirrors it via `fieldChanges` / `changedFields` / `attachments` / `attachmentsToAdd`); `--online` without `--dry-run` exits `2`. `--only` / `--with-children` select a subset in every mode and are validated before HTTP.
  - `pull [<id>] [--ids <list>] [--wiql <query>] [--project <name>] [--depth <n>] [-o|--output <path>] [--fields <list>] [--all-fields] [--skip-server-readonly] [--markdown] [--no-defaults] [--as-template]` — export a subtree (`<id>`), a list of ids, or WIQL results as one `version: "1"` manifest: exactly one source, parent-first ordering, shared fields deduplicated into `defaults.fields` unless `--no-defaults`, `--depth` defaulting to unlimited for `<id>` and `0` for the other sources, atomic UTF-8 `--output`, and clean YAML on `stdout`. `--as-template` emits deterministic local string ids, rewritten internal links, and `writeBack: false` (ADR-0011).
  - `query [--wiql <query>] [--project <name>] [--state <state>] [--type <type>] [--area <path>] [--iteration <path>] [--assigned-to <user>] [--tag <tag>] [--top <n>] [--json]` — read-only WIQL or structured-filter query (ADR-0010): compact table or strict JSON-only `stdout`, `--wiql` mutually exclusive with the structured flags, `@Me` support in `--assigned-to`, and client-side `--top` (default `50`) applied before `workitemsbatch`.
  - `init [directory] [--project <name>] [--url <url>] [--auth <mode>] [--with-presets] [--force]` — offline manifest scaffolding (ADR-0010): `# yaml-language-server` schema hint, `--with-presets` creating `presets/team.yaml` with `presetsPaths: [./presets]`, and overwrite refusal unless `--force` is passed.

## 3. Architecture & Project Layout
```text
TfsSync/
├── .github/workflows/
│   ├── ci.yml                      # Matrix ubuntu-latest + windows-latest
│   └── release.yml                 # Tag v*.*.* -> Win/Linux/macOS single-file archives (incl. linux-arm64) + SHA256SUMS + GitHub Release
├── src/
│   ├── TfsSync.Core/               # Domain/, Application/, Infrastructure/
│   └── TfsSync.Cli/                # Thin Spectre.Console.Cli layer + DI composition root
├── tests/
│   ├── TfsSync.Core.Tests/         # Unit tests (offline, fast)
│   ├── TfsSync.Cli.Tests/          # CLI command & exit-code tests (offline)
│   ├── TfsSync.Architecture.Tests/ # NetArchTest.Rules boundary checks
│   └── TfsSync.Integration.Tests/  # Opt-in Live E2E tests against Cloud Azure DevOps Services
└── TfsSync.slnx
```

`TfsSync.Core.Application` owns the `TemplateInterpolator` (`vars:` / `--var`), `OnlinePlanEvaluator` + `OnlineFieldChange` (`old -> new` diffs), and `SyncPlanSelector` (`--only` / `--with-children`); the CLI layer only parses options and renders plans.

## 4. Three-Tier Testing Strategy
1. **Tier 1 — Unit & Architecture Tests (offline, always run)**: Mocked `HttpMessageHandler`, `NSubstitute`, `Shouldly`, `NetArchTest.Rules`. Covers happy paths, edge cases, NTLM/PAT wiring, and both Server (`/tfs/DefaultCollection/`) & Cloud (`dev.azure.com/org/`) URL shapes.
2. **Tier 2 — CLI Contract Tests (offline, always run)**: Run `validate`, `render-html`, `apply --dry-run` against every `examples/*/manifest.yaml`.
3. **Tier 3 — Live E2E Integration Tests (opt-in, `[Trait("Category", "Integration")]`)**: Targets a free Azure DevOps Services cloud sandbox using `api-version=6.0` and a least-privilege PAT (`TFS_INTEGRATION_URL`, `TFS_INTEGRATION_PROJECT`, `TFS_INTEGRATION_PAT`). Creates a uniquely tagged parent+child hierarchy, verifies HTML & links via `GetWorkItemAsync`, updates an item, and **deletes created work items in `DisposeAsync()`**. Automatically skipped when env vars are unset. Live E2E tests are **deferred and not pursued** for `v0.9.0` due to environment constraints (no stable sandbox or credentials available); they are not part of the release gate, matching `docs/PLAN.md` Phase 7.

## 5. ADR Evaluation Criteria (Mandatory Scoring Matrix, 1–5)
1. **Simplicity & Solo Maintainability** — low cognitive load for 1 developer.
2. **Performance & Memory** — low allocations, fast startup, streaming I/O.
3. **Code Cleanliness** — readability, analyzer compliance, testability.
4. **Ecosystem Maturity** — popularity and long-term health in .NET.
5. **Cross-OS & Server/Cloud Compatibility** — works cleanly on Windows/Linux, Server & Cloud.
6. **Extensibility** — ease of adding future capabilities (JSON Schema generation, custom fields).
