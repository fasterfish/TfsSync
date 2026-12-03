# Project Progress

- **Current Phase**: Phase 1 complete; Phase 2 (Cascading YAML Presets) next.
- **Approved ADRs**: none
- **Last Verified Command**: `dotnet format TfsSync.slnx --verify-no-changes` (0 files changed); `dotnet build TfsSync.slnx -c Release` (0 warnings, 0 errors); `dotnet test --solution TfsSync.slnx -c Release --filter "Category!=Integration"` (31 passed)

## Completed
- Phase 0: `global.json` (SDK 10.0.100, latestFeature), `TfsSync.slnx`, CPM, shared build props, strict `.editorconfig`, `.gitattributes`.
- Phase 0: zero-warning analyzers, XML docs on `TfsSync.Core`, and scaffolded Core/Cli plus four xUnit v3 test projects.
- Phase 1: `TfsSync.Core.Domain` models — `WorkItemNode`, `PresetDocument`, `ManifestDocument`/`ManifestDefaults`, `WorkItemSpec`, `ResolvedWorkItem`, `WorkItemPatchOperation`, `ValidationIssue`/`ValidationSeverity`, `Result`/`Result<T>`.
- Phase 1: `NetArchTest.Rules` boundaries for Domain/Application/Core, naming rules (interfaces, sealed `*Command`, `*Exception`), plus 22 Core unit tests for domain defaults, description-source conflicts, patch paths, and `Result` guards.

## Decisions & Notes
- Field values are modeled as `IReadOnlyDictionary<string, string>`; Phase 2 loader converts YAML scalars using invariant culture.
- `WorkItemPatchOperation.Value` is `object?` so Phase 4 can carry relation payloads as well as field strings.
- Spectre.Console.Cli 0.57.2 generic command bases do not inherit `Command`/`AsyncCommand`; arch tests select commands via `ICommand` and load the CLI assembly as `tfssync`.
- xUnit v3 uses Microsoft.Testing.Platform (`global.json` → `test.runner`); pass `--solution TfsSync.slnx` when naming the solution explicitly.
- Versions pinned: xunit.v3 4.0.3, Shouldly 4.3.0, NSubstitute 6.2.0, NetArchTest.Rules 1.3.2, Spectre.Console(.Cli) 0.57.2, Markdig 1.6.0, YamlDotNet 18.1.0, Microsoft.Extensions.* 10.0.15, Meziantou 3.0.344, Sonar 10.38.0.16364.
- `TfsSync.Integration.Tests` keeps one offline wiring test so filtered runs do not hit MTP exit code 8; real E2E stays `[Trait("Category","Integration")]`.
- CLI `Program.Main` remains a placeholder until Phase 5.

## Next Action
Start Phase 2: write ADR-0001, then implement preset/manifest loading, merging, cycle detection, and validation.
