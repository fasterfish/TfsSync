# AGENTS.md — TfsSync Engineering Contract

This file is the binding contract for any AI coding agent or human contributor working on TfsSync.
It is self-contained and vendor-neutral: no external skill, editor, or agent configuration is
required. Follow it literally. When a request conflicts with this contract, stop and resolve the
conflict explicitly before changing code.

## 1. Project Identity & Architecture

TfsSync is a solo-maintained, high-performance open-source .NET CLI (`tfssync`) that declares,
validates, plans, and syncs work item hierarchies to self-hosted TFS / Azure DevOps Server, while
remaining API-compatible with Azure DevOps Services (Cloud). Input is cascading YAML presets plus
Markdown descriptions rendered to canonical TFS HTML.

- **Platform**: .NET 10 (`net10.0`), C# 14 (`LangVersion=latest`), `.slnx` solution, Central Package
  Management via `Directory.Packages.props`. Never put a package `Version` in a `.csproj`.
- **Layers** (inner layers must never reference outer ones):
  `Domain` → `Application` → `Infrastructure` → `Cli`.
  - `TfsSync.Core/Domain`: immutable models, validation codes, no I/O or third-party HTML/YAML.
  - `TfsSync.Core/Application`: presets, validation, planning, sync execution, HTML abstraction.
  - `TfsSync.Core/Infrastructure`: YAML, HTTP, JSON serialization, Markdig/HTML implementation.
  - `TfsSync.Cli`: thin Spectre.Console.Cli commands, DI composition, renderers, exit codes.
- **No heavy frameworks or legacy SDKs**: no MediatR, no Scriban, no
  `Microsoft.TeamFoundationServer.*` / `Microsoft.VisualStudio.Services.*` SDKs. Use `HttpClient`
  and `System.Text.Json`.
- **Approved libraries only**: `Spectre.Console`, `Spectre.Console.Cli`, `Markdig`, `YamlDotNet`,
  `Microsoft.Extensions.*`, `xunit.v3`, `NSubstitute`, `Shouldly`, `NetArchTest.Rules`.
  Never add or replace a NuGet package without an approved ADR. Never use FluentAssertions v8+.
- **Quality**: zero warnings. `TreatWarningsAsErrors=true`, `EnforceCodeStyleInBuild=true`,
  `AnalysisLevel=latest-all`, `Meziantou.Analyzer`, `SonarAnalyzer.CSharp`. Fix warnings properly;
  never add `<NoWarn>` or an unjustified `#pragma warning disable`.
- **Docs**: `Directory.Build.props` sets `GenerateDocumentationFile=true` for every project; public
  APIs need complete XML docs. Keep `README.md` accurate and its YAML valid.
- **Performance**: prefer source-generated JSON, `FrozenDictionary`/`FrozenSet`,
  `SearchValues`, `ReadOnlySpan<char>`, `[GeneratedRegex]` with timeouts, and streaming HTTP,
  without sacrificing readability. No `unsafe` or cold-path micro-optimization.

## 2. Mandatory Development Lifecycle & Stage Exit Gates

Every non-trivial change follows these stages in order. A stage is complete only when its exit
criteria pass; do not skip ahead.

### Stage 1 — Scope & Impact Check

Identify the affected layers, files, and public contracts. Determine whether the change affects the
manifest schema, CLI flags/output/exit codes, presets, `fieldAliases`, `linkAliases`, `htmlProfile`,
release artifacts, CI, or documentation. State the acceptance criteria and whether an ADR is needed.

**Exit**: written scope note listing affected layers, schema/CLI/CI/docs impact, test plan, and the
ADR decision (required or a one-line justification why not).

### Stage 2 — Design Gate (`docs/adr/`)

An ADR is **mandatory** before adding/replacing a dependency, changing public architecture or
layering, breaking manifest schema/CLI behavior, or introducing security-sensitive behavior.
Write `docs/adr/NNNN-kebab-title.md` comparing 2–3 realistic options, score each 1–5 against the six
criteria in `docs/SPEC.md` (Simplicity, Performance & Memory, Cleanliness, Ecosystem Maturity,
Cross-OS/Server-Cloud Compatibility, Extensibility), keep it ≤ 75 lines, set `Status: Proposed`,
and **stop for explicit user approval**. After approval set `Status: Accepted` and implement within
the ADR; update the ADR before any deviation.

**Exit**: approved ADR, or a recorded no-ADR rationale for a non-breaking internal change.

### Stage 3 — Implementation & Invariants

- Follow .NET 10 / C# 14 standards: nullable enabled, cancellation propagated, `ConfigureAwait(false)`
  in Core, guard clauses, `[GeneratedRegex]` with timeouts, no global mutable state.
- Preserve the dual Server/Cloud REST contract: normalize base URLs with a trailing `/`, never
  hardcode `/tfs/`, default `api-version=6.0`, escape project/type segments, use
  `application/json-patch+json`, and keep NTLM (`UseDefaultCredentials`) and PAT
  (`Basic Base64(":pat")`) modes working.
- **Secrets hygiene**: never read, print, log, or commit `.env`, `TFS_PAT`, `TFS_INTEGRATION_PAT`, or
  `Authorization` headers. The manifest schema rejects `tfs.pat`; tokens come only from environment.
  Exception messages and diagnostic logs must not leak credentials or URLs containing them.
- **Diagnostics**: Core and Infrastructure depend on `IDiagnosticLogger`; default to
  `NullDiagnosticLogger.Instance`. All `--verbose` output goes to `stderr` only via the injected
  `StderrDiagnosticLogger(TextWriter)`, keeping `stdout` clean for tables, HTML, and `--json`.
- **Write-back**: `ManifestIdPatcher` must remain line-preserving (comments, blank lines, quoting,
  key order, CRLF/LF). Write back created ids whenever a create succeeded, even if deferred linking
  failed.
- **Links**: `parent` / `parentId` are reserved for hierarchy. Unquoted integer link targets are
  external ids verified and cached on live apply; string/quoted targets are manifest keys. Deferred
  forward links use a second pass and must preserve the `Created` outcome.
- **Diffing**: updates fetch current state, compare fields (tag sets case-insensitively, numerics by
  value), parent relations, and links client-side, drop redundant operations, and report
  `UNCHANGED` without a `PATCH` when nothing differs.
- **HTML**: sanitization belongs to `HtmlTransformer` (invoked by `MarkdownCanonicalizer`). Strip
  `<script>`, `<style>`, and `on*` attributes deterministically; support `plain`, `default`, and
  `inline-styled` profiles.
- Keep architecture flat and pragmatic; no speculative abstractions.

**Exit**: code compiles with zero warnings, invariants above hold, and no secrets or generated
artifacts are introduced.

### Stage 4 — Verification Gate (Mandatory before handoff)

During iteration run scoped tests (`dotnet test --project <test project> --filter <class>`). Before
completion run the full gate **once**:

```bash
dotnet format TfsSync.slnx --verify-no-changes && dotnet build TfsSync.slnx -c Release && dotnet test --solution TfsSync.slnx -c Release --filter "Category!=Integration"
```

The change must include unit tests for the happy path and edge cases, pass
`TfsSync.Architecture.Tests`, and pass the offline contract test that runs `validate` and
`apply --dry-run` against **every** `examples/*/manifest.yaml`. Live tests are tagged
`[Trait("Category", "Integration")]` and auto-skip when integration environment variables are
absent.

**Exit**: format/build/test gate exits `0`; new behavior is covered; no warnings, skipped offline
tests, or network access.

### Stage 5 — Parity & Review Gate

Verify the user-facing surface matches the code:

- CLI `--help` text, flags, exit codes (`0` success, `1` runtime, `2` invalid input), and example
  output.
- Every user-facing feature has a runnable manifest under `examples/`, and `README.md` links to it.
- `README.md` is verified against actual CLI output, and all embedded YAML is valid.
- `.github/workflows/ci.yml` smoke paths still validate every example and publish a single file.
- `docs/validation-codes.md` lists every `TFSSYNC1xxx`/`TFSSYNC2xxx` code with severity and fix.
- `docs/PROGRESS.md` is updated (≤ 35 lines) and completed `docs/PLAN.md` items are checked off.

**Exit**: docs, examples, help, validation codes, and CI agree with the implementation; no stale
references remain.

### Stage 6 — Git & Release Hygiene

Use Conventional Commits (`feat(core): ...`, `fix(cli): ...`, `chore(tooling): ...`,
`docs(adr): ...`, `ci(release): ...`, `test(sync): ...`). Branch as `feat/*`, `fix/*`, or `chore/*`.
Never stage or read `.env`, `*.log`, `bin/`, `obj/`, PATs, or credentials. Inspect the staged diff
before committing. Commit or push **only when explicitly requested**; never force-push shared
branches or move published tags. Releases are SemVer tags `vMAJOR.MINOR.PATCH` on verified `main`
commits and trigger the release workflow.

**Exit**: clean, minimal commit(s) with no secrets or artifacts; no unrequested commits or pushes.

## 3. Token & Context Discipline

- Read only files relevant to the current stage. Start from `docs/PROGRESS.md` and the active plan
  item when one exists.
- Never read or search `bin/`, `obj/`, `logs/`, `.git/`, or unrelated generated files.
- Inspect targeted files with grep/globs instead of dumping the whole repository.
- Run scoped tests during iteration; run the full Stage 4 gate once at the end.
- Keep handoff notes concise: what changed, why, verification results, remaining risks.
