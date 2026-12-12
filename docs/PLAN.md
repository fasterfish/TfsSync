# Execution Plan — TfsSync

Execute strictly ONE phase per session. Check off completed tasks and update `docs/PROGRESS.md`.

> **Tooling note (.NET 10)**: xUnit v3 runs through Microsoft.Testing.Platform (`global.json` → `test.runner`). When passing a solution explicitly, use `dotnet test --solution TfsSync.slnx ...`; otherwise run `dotnet test -c Release ...` from the repository root.

## Phase 0: Solution, Tooling, Analyzers & Linting Foundation
- [x] Create `global.json` (`10.0.100`, `rollForward: latestFeature`), `TfsSync.slnx`, `Directory.Build.props`, `Directory.Packages.props`.
- [x] Configure `.editorconfig` (strict C# 14 style, file-scoped namespaces, naming rules, test/CLI relaxations) and `.gitattributes`.
- [x] Enable `TreatWarningsAsErrors=true`, `EnforceCodeStyleInBuild=true`, `AnalysisLevel=latest-all`, `Deterministic=true`, `Meziantou.Analyzer`, `SonarAnalyzer.CSharp`.
- [x] Enable `GenerateDocumentationFile=true` on `TfsSync.Core`.
- [x] Scaffold `src/TfsSync.Core`, `src/TfsSync.Cli` (`AssemblyName=tfssync`), `tests/TfsSync.Core.Tests`, `tests/TfsSync.Cli.Tests`, `tests/TfsSync.Architecture.Tests`, `tests/TfsSync.Integration.Tests` (all xUnit v3 with `<OutputType>Exe</OutputType>`).
- [x] Verify: `dotnet format --verify-no-changes`, `dotnet build TfsSync.slnx -c Release`, `dotnet test --solution TfsSync.slnx -c Release --filter "Category!=Integration"`.

## Phase 1: Architecture Tests & Core Domain
- [x] Implement `TfsSync.Architecture.Tests` (`NetArchTest.Rules`):
  - `TfsSync.Core.Domain` does NOT depend on `Application`, `Infrastructure`, `Cli`, `YamlDotNet`, `Markdig`, `Spectre.Console`, `System.Net.Http`.
  - `TfsSync.Core.Application` does NOT depend on `Infrastructure` or `Cli`.
  - `TfsSync.Core` does NOT depend on `Cli` or `Spectre.Console`.
  - Interfaces start with `I`; CLI commands are `sealed` and end with `Command`; custom exceptions end with `Exception`.
- [x] Implement Domain models (`WorkItemNode`, `WorkItemSpec`, `ManifestDocument`, `PresetDocument`, `ResolvedWorkItem`, `WorkItemPatchOperation`, `ValidationIssue`, `Result<T>`).
- [x] Add unit tests covering domain invariants and boundary conditions.
- [x] Verify format, Release build (0 warnings), and all offline tests.

## Phase 2: Cascading YAML Presets & Manifest Validation `[ADR-REQUIRED]`
- [x] Write **ADR-0001** (preset inheritance, merge semantics for scalars/maps/tags, cycle detection, error reporting).
- [x] Implement `PresetLoader`, `PresetResolver`, `ManifestLoader`, `ManifestValidator` using `YamlDotNet`.
- [x] Add unit tests: multi-level inheritance, diamond inheritance, cycle detection, missing preset, duplicate keys, mutually exclusive `descriptionMarkdown`/`descriptionFile`, missing file, malformed YAML, and valid manifests under `examples/*/manifest.yaml`.
- [x] Verify format, Release build (0 warnings), and all offline tests.

## Phase 3: Markdown-to-TFS-HTML Pipeline `[ADR-REQUIRED]`
- [x] Write **ADR-0002** (HTML canonicalization, `<style>`/`<script>` stripping, inline-style profiles without TFS admin CSS).
- [x] Implement `IDescriptionCanonicalizer`, `IHtmlTransformer`, `HtmlStyleProfile` (`plain`, `default`, `inline-styled`), `MarkdownCanonicalizer` (`Markdig` + `GeneratedRegex` + `FrozenDictionary`).
- [x] Add unit tests: empty/whitespace, headings, tables, fenced code, blockquotes, `<style>`/`<script>` stripping, determinism across repeated runs, profile differences.
- [x] Verify format, Release build (0 warnings), and all offline tests.

## Phase 4: Dual-Compatible TFS / Azure DevOps REST Client `[ADR-REQUIRED]`
- [x] Write **ADR-0003** (HTTP client design, Server `/tfs/Collection/` + Cloud `dev.azure.com/org/` URL compatibility, `api-version=6.0`, NTLM vs PAT auth, `System.Text.Json` source generation, retry policy).
- [x] Implement `TfsClientOptions`, `ITfsClient`, `TfsHttpClient`, `WorkItemPatchBuilder`, `TfsJsonContext` (source-generated), and `TfsApiException`.
- [~] Add `DeleteWorkItemAsync` to `ITfsClient` (needed for E2E cleanup in Phase 7) — dropped with Phase 7.
- [x] Add unit tests via custom `MockHttpMessageHandler`: Server & Cloud URLs, `$User%20Story` escaping, `application/json-patch+json`, PAT Basic header, NTLM handler option, `GET`/`POST`/`PATCH`/`DELETE`, error codes (400/401/403/404/429/500), cancellation.
- [x] Verify format, Release build (0 warnings), and all offline tests.

## Phase 5: Sync Engine (`SyncPlanner` / `SyncExecutor`) & `Spectre.Console` CLI
- [x] Implement `SyncPlanner` (topological flatten, HTML rendering, diff/patch preparation) and `SyncExecutor` (parent-first execution, local id -> TFS id mapping, `System.LinkTypes.Hierarchy-Reverse`, `--dry-run`, branch failure isolation).
- [x] Implement CLI commands in `TfsSync.Cli`: `inspect`, `validate`, `render-html`, and `apply` (with `--dry-run` planning) with DI (`TypeRegistrar`/`TypeResolver`), env var + flag precedence, deterministic exit codes (`0`, `1`, `2`).
- [x] Add unit tests for `SyncPlanner`/`SyncExecutor` (3-level tree, update+child, branch failure isolation) and CLI tests in `TfsSync.Cli.Tests` against `examples/*/manifest.yaml`.
- [x] Verify format, Release build (0 warnings), and all offline tests.

## Phase 6: Cross-OS Single-File Releases, CI/CD, GitHub Releases & Docs `[ADR-REQUIRED]`
- [x] Write **ADR-0004** (packaging strategy: self-contained single-file binaries for `win-x64`/`linux-x64`/`osx-arm64`; container images evaluated then dropped).
- [x] Evaluate container images; dropped in favour of self-contained single-file releases (ADR-0004 update).
- [x] Create `.github/workflows/ci.yml` (matrix `ubuntu-latest` + `windows-latest`: format check, Release build, offline tests).
- [x] Create `.github/workflows/release.yml` (triggered on tag `v*.*.*`: build/test, publish `win-x64` `.zip`, `linux-x64`/`osx-arm64` `.tar.gz`, SHA256SUMS, create GitHub Release with release notes).
- [x] Add `LICENSE` (MIT) and comprehensive `README.md` (quickstart, CLI reference, fields and presets, Server vs Cloud config, single-file releases).
- [x] Verify format, Release build (0 warnings), and all offline tests.

## Phase 7: Live E2E Integration Tests (Azure DevOps Services Cloud Sandbox) — DEFERRED
- [~] Deferred/dropped: live E2E integration tests are **not pursued** due to environment constraints (no stable Azure DevOps Services sandbox or credentials available); they are not part of the `v0.9.0` release gate.
- [~] Opt-in tests in `tests/TfsSync.Integration.Tests` (`[Trait("Category", "Integration")]`): Feature -> Task lifecycle with Markdown table/code, HTML & `Hierarchy-Reverse` verification, Task title/tags update, `DisposeAsync()` cleanup — not implemented.
- [~] Dropped: document sandbox setup (Agile process template, least-privilege PAT scope) in `README.md`.
- [~] Superseded: live integration verification; the offline suite (format, Release build, offline tests) remains the release gate.

## Phase 8: Manifest v0.8.0 Unification & Collection Policies (ADR-0005) `[ADR-REQUIRED]`
- [x] Step 1 — Domain/YAML/presets: `WorkItemTemplate`/`Preset`/`WorkItem`, unified `id`, `FieldValue`, dictionary `links` + `LinkTarget.Comment`, `inherit`/`reconcile` models, legacy-property rejection, recursive preset inheritance/cycles, and collection merge policies.
- [x] Step 2 - Planner/Diff/Reconcile: local-id graph edges, parent detach, append/replace field and per-link-type reconciliation.
- [x] Step 3 - CLI/JSON schema/docs: regenerate `schemas/*.json`, migrate README and `docs/validation-codes.md`, retire 1011/1012/1018, and implement v0.8 `ManifestIdPatcher` write-back.
- [x] Verify format, Release build (0 warnings), and all offline tests.

## Phase 9: Single-Item YAML Export via `inspect --yaml` (ADR-0006) `[ADR-REQUIRED]`
- [x] Step 1 (docs): ADR-0006 accepted, Phase 7 dropped due to environment constraints, plan/progress refreshed.
- [x] Core field filtering: offline editable-field filter by default, `--all-fields`, `--fields` with comma-separated names and prefix masks such as `Custom.*`, plus optional server `readOnly` field skip.
- [x] Single-item v0.8 YAML manifest export: `id` as integer for `UPDATE`, `type`, `title`, raw HTML `description`, editable `fields`, and `links` including `parent` and comments.
- [x] CLI `InspectSettings` / `InspectCommand` integration (`--yaml`, `--fields`, `--all-fields`, optional server read-only skip) preserving `stdout`/`stderr` separation and exit codes `0`/`1`/`2`.
- [x] Unit and CLI tests covering filtering, masks, export shape, and error paths.
- [x] Full Stage 4 verification: `dotnet format --verify-no-changes`, `dotnet build -c Release`, offline tests.
- [x] Stage 5 parity audit: README CLI reference and `inspect 4242 --yaml` example, `--skip-server-readonly` help text and ADR-0006 wording aligned to project field metadata (`_apis/wit/fields`), `docs/SPEC.md` updated, `CHANGELOG.md` / plan / progress refreshed for `v0.9.0`.

## Phase 10: Online Dry-Run Diff, HTML-to-Markdown Export & Multi-Item Pull (ADR-0007, ADR-0008)
- [x] Step 1: `apply --dry-run --online` read-only diff — `OnlinePlanEvaluator` (fields, tags, parent, links), tree & JSON rendering, exit codes, and unit/CLI tests proving no writes and zero HTTP for plain `--dry-run`.
- [x] Step 2: `IHtmlToMarkdownConverter` / `HtmlToMarkdownConverter` and `inspect --yaml --markdown` (ADR-0007).
- [x] Step 3: `workitemsbatch` + `wiql` in `ITfsClient`/`TfsHttpClient`, `WorkItemTreeLoader`, and multi-item export with `defaults:` deduplication (ADR-0008).
- [x] Step 4: `tfssync pull` CLI command with `--ids`, `--wiql`, `--depth`, `--output`, and tests.
- [x] Step 5: Stage 5 parity audit — `examples/05-pulled-subtree-markdown/manifest.yaml`, README CLI reference/examples/lifecycle, `docs/SPEC.md`, `CHANGELOG.md`, plan and progress aligned for `v0.10.0`.

## Phase 11: Converter Hygiene, Query & Init CLI, Attachments & Markdown Images (ADR-0009, ADR-0010)
- [x] Step 1: ADR-0009 & ADR-0010 accepted; split `HtmlToMarkdownConverter.cs` into compact internal files without behavior changes.
- [x] Step 2: `tfssync query` (`WiqlFilterBuilder`, table + `--json`, `--top`) and `tfssync init` (`--with-presets`, `--force`) + tests (ADR-0010).
- [x] Step 3: Core attachments & Markdown images (`WorkItemAttachment`, `TFSSYNC1027`/`TFSSYNC1028`, YAML/preset parsing, JSON schemas, `MarkdownImageRewriter`, `UploadAttachmentAsync`) + tests (ADR-0009).
- [x] Step 4: Planner/Executor/Online/CLI wiring for attachments & local Markdown images (SHA-256 upload cache, `AttachedFile` dedup, `PlanRenderer`, `ApplyJsonWriter`) + tests.
- [x] Step 5: Stage 5 parity audit (`examples/06-attachments-and-images/`, `docs/validation-codes.md`, `README.md`, `docs/SPEC.md`, `CHANGELOG.md`, `docs/PROGRESS.md`).

## Phase 12: Manifest Variables, Reusable Templates, Rich Online Diffs & Selective Apply (ADR-0011, ADR-0012)
- [x] Step 1: ADR-0011 & ADR-0012 accepted; Phase 12 planned.
- [x] Step 2: Core variables & template export (`vars:`, `TemplateInterpolator`, `TFSSYNC1029`/`TFSSYNC1030`, JSON schema, `WorkItemManifestExporter` template mode) + tests (ADR-0011).
- [x] Step 3: CLI `--var key=value` (`validate`, `apply`, `render-html`) and `pull --as-template` + tests (ADR-0011).
- [x] Step 4: Rich online field diffs (`old -> new` in `OnlinePlanEvaluator`, `PlanRenderer`, `--json`) and `apply --only` / `--with-children` + tests (ADR-0012).
- [x] Step 5: Stage 5 parity audit (`examples/07-vars-and-template/`, `docs/validation-codes.md`, `README.md`, `docs/SPEC.md`, `CHANGELOG.md`, `docs/PROGRESS.md`).

## Phase 13: Code Hygiene & Batched Online Dry-Run
- [x] Step 1: Split WorkItemManifestExporter.cs (709 lines) into compact files (<= 300 lines each) without behavior changes.
- [x] Step 2: Split TfsHttpClient.cs (775 lines) into cohesive partial files without behavior changes.
- [x] Step 3: Batch OnlinePlanEvaluator reads via GetWorkItemsBatchAsync (with per-item error fallback) + tests + v0.13.0 release notes.

## Phase 14: Security, Reliability & OSS Readiness (v0.14.0)
- [x] Step 1: Security & reliability fixes — real-path symlink sandbox (`TFSSYNC1028`), fixed-point/quote-aware/entity-decoded HTML sanitization, unreadable `descriptionFile` (`TFSSYNC1005`), safe `%` image paths + single SHA-256 hash, attachment upload retries and 250-char HTTP snippets + regression tests.
- [x] Step 2: OSS & packaging hygiene — review repository metadata, workflows, release notes, and public docs for external contributors.
- [ ] Step 3: Stage 5 parity audit — README/help/examples/validation codes/`CHANGELOG.md` aligned for the `v0.14.0` release gate.
