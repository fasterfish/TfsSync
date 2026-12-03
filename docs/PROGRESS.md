# Project Progress

- **Current Phase**: Phase 1 (Not started)
- **Approved ADRs**: none
- **Last Verified Command**: `dotnet format TfsSync.slnx --verify-no-changes` (0 files changed); `dotnet build TfsSync.slnx -c Release` (0 warnings, 0 errors); `dotnet test --solution TfsSync.slnx -c Release --filter "Category!=Integration"` (4 passed)

## Completed
- Phase 0: `global.json` (SDK 10.0.100, latestFeature), `TfsSync.slnx`, CPM (`Directory.Packages.props`), shared build props, strict `.editorconfig`, `.gitattributes`.
- `TreatWarningsAsErrors`, `EnforceCodeStyleInBuild`, `AnalysisLevel=latest-all`, `Deterministic`, Meziantou + Sonar analyzers; XML docs enabled on `TfsSync.Core`.
- Scaffolded `TfsSync.Core`, `TfsSync.Cli` (`AssemblyName=tfssync`), and four xUnit v3 (`OutputType=Exe`) test projects with smoke/wiring/architecture tests.

## Decisions & Notes
- xUnit v3 4.0.3 uses Microsoft.Testing.Platform; `global.json` opts in via `test.runner`. `.NET 10` requires `dotnet test --solution ...` when the slnx is passed explicitly.
- Versions pinned: xunit.v3 4.0.3, Shouldly 4.3.0, NSubstitute 6.2.0, NetArchTest.Rules 1.3.2, Spectre.Console(.Cli) 0.57.2, Markdig 1.6.0, YamlDotNet 18.1.0, Microsoft.Extensions.* 10.0.15, Meziantou 3.0.344, Sonar 10.38.0.16364.
- `TfsSync.Integration.Tests` has one offline wiring test so the filtered run does not hit MTP exit code 8 ("no tests ran"); real E2E stays `[Trait("Category","Integration")]`.
- CLI `Program.Main` is a temporary placeholder; Spectre.Console.Cli command tree arrives in Phase 5.

## Next Action
Start Phase 1: architecture boundary tests and Core domain models (`docs/PLAN.md`).
