# Technical Specification — TfsSync

## 1. Purpose
Open-source **.NET 10** CLI (`tfssync`) for declaring, validating, planning, and syncing work item hierarchies (Epic -> Feature -> User Story -> Task / Bug) to **self-hosted Azure DevOps Server / TFS**, while remaining 100% API-compatible with **Azure DevOps Services (Cloud)** for integration testing and broader open-source usability.

## 2. Core Functional Requirements
- **Cascading YAML Presets**: Reusable base presets inherited via `extends` and overridden by team/task presets; cycle detection; deterministic merge rules (scalars override, field maps merge case-insensitively, tags merge/deduplicate or replace).
- **Manifest Hierarchy**: Flat `items` list of work items with unique `key`, optional existing `id` (update vs create), `preset`, `type`, `title`, inline `descriptionMarkdown` or external `descriptionFile`, `fields`, `tags`, and an explicit parent reference: `parent` (the key of another item in the same manifest) or `parentId` (an existing TFS work item). Parent cycles, self-parenting, unknown keys, and conflicting `parent`/`parentId` declarations are rejected during validation; the planner topologically orders items parent-first.
- **Markdown -> TFS HTML Pipeline**: `Markdig` (`UseAdvancedExtensions()`) + deterministic post-processing profiles (`plain`, `default`, `inline-styled`). Always strips `<style>` and `<script>` tags; optional safe inline styles for tables, code blocks, and blockquotes so formatting survives TFS Web UI without admin CSS privileges.
- **TFS / Azure DevOps REST Client**:
  - Direct `HttpClient` + `System.Text.Json` source generation (`application/json-patch+json`).
  - Dual-target URL design: `{CollectionBaseUrl}{Project}/_apis/wit/...` (works identically for `https://tfs.local/tfs/DefaultCollection/` and `https://dev.azure.com/{org}/`).
  - Default `api-version=6.0` (configurable), supported identically by Azure DevOps Server 2020/2022+ and Azure DevOps Services Cloud.
  - Auth modes: `Ntlm` (`UseDefaultCredentials = true`, Windows on-prem) and `Pat` (Basic Auth `:{pat}`, cross-OS on-prem & Cloud).
  - Resiliency: timeouts, transient retry (429 / 5xx with `Retry-After` / backoff), typed `TfsApiException` without leaking secrets.
- **CLI Commands (`tfssync`)**:
  - `inspect <id>` — fetch and render work item fields and parent/child relations.
  - `validate <manifest>` — offline preset resolution, schema/rule validation, error report (exit code `2` on validation failure).
  - `render-html <path> [--profile ...]` — preview sanitized TFS HTML for a `.md` file or manifest.
  - `plan <manifest>` — render deterministic topological execution tree (`CREATE` / `UPDATE` / `LINK`) from the flat item list.
  - `apply <manifest> [--dry-run]` — execute the plan parent-first, map created parent keys to their new IDs (`System.LinkTypes.Hierarchy-Reverse`), link to external `parentId` items directly, isolate branch failures, print summary table.

## 3. Architecture & Project Layout
```text
TfsSync/
├── .github/workflows/
│   ├── ci.yml                      # Matrix ubuntu-latest + windows-latest
│   └── release.yml                 # Tag v*.*.* -> Win/Lin single-file zips + GHCR + GitHub Release
├── src/
│   ├── TfsSync.Core/               # Domain/, Application/, Infrastructure/
│   └── TfsSync.Cli/                # Thin Spectre.Console.Cli layer + DI composition root
├── tests/
│   ├── TfsSync.Core.Tests/         # Unit tests (offline, fast)
│   ├── TfsSync.Cli.Tests/          # CLI command & exit-code tests (offline)
│   ├── TfsSync.Architecture.Tests/ # NetArchTest.Rules boundary checks
│   └── TfsSync.Integration.Tests/  # Opt-in Live E2E tests against Cloud Azure DevOps Services
├── Dockerfile.linux                # Chiseled/non-root Linux runtime
├── Dockerfile.windows              # Windows Server Core build -> Nano Server runtime
└── TfsSync.slnx
```

## 4. Three-Tier Testing Strategy
1. **Tier 1 — Unit & Architecture Tests (offline, always run)**: Mocked `HttpMessageHandler`, `NSubstitute`, `Shouldly`, `NetArchTest.Rules`. Covers happy paths, edge cases, NTLM/PAT wiring, and both Server (`/tfs/DefaultCollection/`) & Cloud (`dev.azure.com/org/`) URL shapes.
2. **Tier 2 — CLI Contract Tests (offline, always run)**: Run `validate`, `render-html`, `plan`, `apply --dry-run` against `examples/manifest.yaml`.
3. **Tier 3 — Live E2E Integration Tests (opt-in, `[Trait("Category", "Integration")]`)**: Targets a free Azure DevOps Services cloud sandbox using `api-version=6.0` and a least-privilege PAT (`TFS_INTEGRATION_URL`, `TFS_INTEGRATION_PROJECT`, `TFS_INTEGRATION_PAT`). Creates a uniquely tagged parent+child hierarchy, verifies HTML & links via `GetWorkItemAsync`, updates an item, and **deletes created work items in `DisposeAsync()`**. Automatically skipped when env vars are unset.

## 5. ADR Evaluation Criteria (Mandatory Scoring Matrix, 1–5)
1. **Simplicity & Solo Maintainability** — low cognitive load for 1 developer.
2. **Performance & Memory** — low allocations, fast startup, streaming I/O.
3. **Code Cleanliness** — readability, analyzer compliance, testability.
4. **Ecosystem Maturity** — popularity and long-term health in .NET.
5. **Cross-OS & Server/Cloud Compatibility** — works cleanly on Windows/Linux, Docker, Server & Cloud.
6. **Extensibility** — ease of adding future capabilities (JSON Schema generation, custom fields).
