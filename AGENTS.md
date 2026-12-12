# AGENTS.md — TfsSync Engineering Contract

Binding contract for all contributors; follow it literally and resolve conflicts with the user first.

## 1. Project & Architecture

`tfssync` is a solo-maintained .NET CLI that syncs work item hierarchies to self-hosted TFS / Azure
DevOps Server and stays API-compatible with Azure DevOps Services.

- **Stack**: .NET 10, C# 14, `.slnx`, Central Package Management; never put a `Version` in a `.csproj`.
- **Layers** (inner never references outer): `Domain` → `Application` → `Infrastructure` → `Cli`,
  with `TfsSync.Cli` a thin Spectre front end.
- **Banned**: MediatR, Scriban, TFS/VSS SDKs; use `HttpClient` + `System.Text.Json`; new packages
  need an approved ADR.
- **Quality/style** live in `.editorconfig` + `Directory.Build.props`: fix warnings, never suppress.
  XML-doc public APIs; keep `README.md` YAML valid.

## 2. Lifecycle Modes

**Mode A — Feature / Minor Release (Stages 1–5)**

1. **Scope**: affected layers/files/contracts, schema/CLI/presets/aliases/`htmlProfile`/CI/docs
   impact, acceptance criteria, ADR decision.
2. **Design gate**: an ADR is mandatory for a new/replaced dependency, layering change, schema/CLI
   break, or security-sensitive behavior: `docs/adr/NNNN-kebab-title.md`, 2–3 options scored 1–5 on
   `docs/SPEC.md` criteria, ≤ 75 lines, `Status: Proposed`; **stop for approval**.
3. **Implementation** per §3; 4. **Verification** per §4.
5. **Parity**: help text, flags, exit codes (`0`/`1`/`2`), and example output match; each feature has
   an `examples/` manifest linked from `README.md`; CI validates all examples and publishes one
   file; validation codes and `PROGRESS.md`/`PLAN.md` are current.

**Mode B — Focused Sub-Step / Bugfix**: Stage 3 + §4 + a `docs/PROGRESS.md` refresh only; the
full-repo parity audit is a dedicated Stage 5 pass before tagging.

**Git (always)**: Conventional Commits on `feat/*`/`fix/*`/`chore/*`; never stage `.env`, logs,
`bin/`, `obj/`, or credentials; commit/push only when asked; never force-push or move tags.
Releases are SemVer tags on verified `main`.

## 3. Invariants

- Nullable enabled, cancellation propagated, `ConfigureAwait(false)` in Core, guard clauses, no
  mutable globals.
- **REST**: trailing `/` on base URLs, no hardcoded `/tfs/`, `api-version=6.0`, escaped segments,
  `application/json-patch+json`; keep NTLM and PAT (`Basic Base64(":pat")`).
- **Secrets**: never read, print, log, or commit `.env`, `TFS_PAT`, `TFS_INTEGRATION_PAT`, or
  `Authorization` headers (the schema rejects `tfs.pat`); never leak credentials or URLs in errors;
  never put real private/corporate server hostnames, internal project names, or personal emails in
  code, tests, examples, `docs/PROGRESS.md`, or commit messages — use neutral placeholders such as
  `tfs.local`, `MyProject`, `TfsSyncSandbox`.
- **Diagnostics**: `IDiagnosticLogger` (default `NullDiagnosticLogger.Instance`); `--verbose` to
  `stderr` via `StderrDiagnosticLogger(TextWriter)`.
- **Links**: hierarchy is scalar `links.parent` (`int | string | null`; legacy `parent`/`parentId`
  are gone) and explicit `null` detaches. Unquoted positive integers are external ids (verified and
  cached on live apply), non-numeric strings are local ids, quoted numerics fail `TFSSYNC1024`.
  Deferred forward links use a second pass preserving `Created`.
- **Write-back**: `ManifestIdPatcher` stays line-preserving (comments, blanks, quoting, key order,
  CRLF/LF) and rewrites created ids plus local references inside `links:` across `items`,
  `defaults`, and `inlinePresets` via a same-directory temp file + `File.Move(..., overwrite: true)`;
  write ids even if linking failed.
- **Diffing**: compare tags case-insensitively, numerics by value (excluding `System.Title` and
  thousands separators), parents, and links client-side; drop redundant ops and emit `UNCHANGED`
  without `PATCH`.
- **HTML**: sanitize in `HtmlTransformer` (called by `MarkdownCanonicalizer`): strip `<script>`,
  `<style>`, `<iframe>`, `<object>`, `<embed>`, and `on*`/`javascript:` only inside real tags, never
  plain/code text; support `plain`, `default`, `inline-styled`.

## 4. Verification & Guardrails

- Scoped loop: `dotnet test --project <csproj> -c Release --filter <expr>`.
- Full gate, once:
  `dotnet format TfsSync.slnx --verify-no-changes && dotnet build TfsSync.slnx -c Release && dotnet test --solution TfsSync.slnx -c Release --filter "Category!=Integration"`
- Cover happy path and edge cases; `TfsSync.Architecture.Tests` and the offline contract test
  (`validate` + `apply --dry-run` over all `examples/*/manifest.yaml`) must pass; live tests are
  `[Trait("Category", "Integration")]` and self-skip without `TFS_INTEGRATION_*`. Gate exit `0`,
  no warnings, no skipped offline tests, no network.
- **Stop on green**: if cited errors do not reproduce on a clean build/test, stop and report.
- **Cancellation safety**: never pass an already-cancelled token into
  `catch (OperationCanceledException)` or `finally` I/O; use `CancellationToken.None`.
- **Tooling discipline**: never run recursive `Get-ChildItem`/`find` over `src/`/`tests/`; use
  scoped `dotnet test --project`.
- **Context**: read only current-stage files, grep narrowly, never touch `bin/`, `obj/`, `logs/`,
  `.git/`; keep handoffs short.
