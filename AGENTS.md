# AGENTS.md — TfsSync (.NET 10 CLI)

## Project Goal
Solo-maintained, high-performance open-source .NET 10 CLI to manage self-hosted TFS / Azure DevOps Server (and compatible Azure DevOps Services) work items via cascading YAML presets and Markdown descriptions.

## Hard Constraints (Non-Negotiable)
1. **Platform**: .NET 10 (`net10.0`), C# 14 (`LangVersion=latest`), `.slnx`, Central Package Management (`Directory.Packages.props`). Never put package `Version` in `.csproj`.
2. **Zero Warnings**: `TreatWarningsAsErrors=true`, `EnforceCodeStyleInBuild=true`, `AnalysisLevel=latest-all`, `Meziantou.Analyzer`, `SonarAnalyzer.CSharp`. Fix warnings properly; never add `<NoWarn>` or unjustified `#pragma warning disable`.
3. **Formatting**: `.editorconfig` + `dotnet format --verify-no-changes` must pass at phase completion.
4. **Performance & Low Memory**: Prefer `System.Text.Json` source generation, `FrozenDictionary`, `SearchValues`, `ReadOnlySpan<char>`, `GeneratedRegex`, and streaming HTTP — without sacrificing readability.
5. **Solo Maintainability**: Keep architecture flat, clean, and pragmatic. No unnecessary abstractions or heavy frameworks (no MediatR, no Scriban, no legacy `Microsoft.TeamFoundationServer.*` SDKs).
6. **Approved Libraries Only**: `Spectre.Console`, `Spectre.Console.Cli`, `Markdig`, `YamlDotNet`, `Microsoft.Extensions.*`, `xunit.v3`, `NSubstitute`, `Shouldly`, `NetArchTest.Rules`. Do NOT add new NuGet packages without an ADR. (Never use FluentAssertions v8+.)
7. **Documentation**: Enable `GenerateDocumentationFile=true` on `TfsSync.Core` (XML docs on public APIs). Keep `README.md` accurate.
8. **Testing**: Every feature MUST include unit tests (happy path + edge cases) AND pass `TfsSync.Architecture.Tests`. Live TFS integration tests MUST be tagged `[Trait("Category", "Integration")]` and auto-skip when env vars are absent.
9. **Secrets Hygiene**: NEVER read, print, log, or commit `.env`, `TFS_PAT`, `TFS_INTEGRATION_PAT`, or `Authorization` headers.
10. **Git Discipline**: Do NOT run `git push` or `git commit` when invoked by `scripts/run-overnight.ps1` (the orchestrator handles verified commits/pushes). In interactive mode, commit only when asked.
11. **Examples & README References**: Every user-facing feature (manifest options, preset inheritance, `fieldAliases`, `htmlProfile`, CLI flags) MUST have runnable, valid examples under `examples/`. Every manifest in `examples/` MUST pass offline `validate` and `apply --dry-run` in `TfsSync.Cli.Tests`, and `README.md` MUST explicitly link to those files in `examples/`.

## Design-First Gate (`[ADR-REQUIRED]`)
- **Interactive Mode (default)**: Before implementing any phase marked `[ADR-REQUIRED]` in `docs/PLAN.md`, write an ADR in `docs/adr/` comparing 2–3 options against the 6 criteria in `docs/SPEC.md`, set `Status: Proposed`, and STOP for user approval.
- **Autonomous / Overnight Mode** (when prompt explicitly contains `[MODE: AUTONOMOUS]`): Write the ADR in `docs/adr/`, objectively score all 2–3 options against `docs/SPEC.md`, pick the highest-scoring pragmatic option, set `Status: Accepted (Autonomous - Pending Review)`, and immediately proceed to implement that phase.

## Token-Saving Protocol
- **One Phase Per Session**: Execute strictly the requested phase from `docs/PLAN.md`. Never work ahead.
- **Lazy Reading**: Start by reading `docs/PROGRESS.md` and only the active phase in `docs/PLAN.md`. Never read `bin/`, `obj/`, `logs/`, or unrelated files.
- **Scoped Verification**: During iteration run `dotnet test --filter <TestClass>`. Run full `dotnet format --verify-no-changes && dotnet build TfsSync.slnx -c Release && dotnet test --solution TfsSync.slnx -c Release --filter "Category!=Integration"` ONCE when finishing the phase.
- **On-Demand Skills** (load `.opencode/skills/<name>/SKILL.md` ONLY when needed):
  - `dotnet10-standards` — C# 14, analyzers, perf/memory, formatting
  - `design-adr` — writing compact ADRs
  - `testing-and-arch` — xUnit v3, NSubstitute, Shouldly, NetArchTest, Cloud E2E tests
  - `tfs-rest-and-html` — Server/Cloud API compatibility, NTLM/PAT, Markdig HTML
  - `docker-cross-os` — Linux & Windows Dockerfiles, CI matrix, GitHub Releases
  - `git-and-release` — Conventional Commits, versioning, release workflow
- **Handoff**: Update `docs/PROGRESS.md` (max 35 lines) and check off completed items in `docs/PLAN.md`. Keep final reply under 15 lines.
