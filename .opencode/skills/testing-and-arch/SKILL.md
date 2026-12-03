---
name: testing-and-arch
description: Unit testing (xUnit v3, NSubstitute, Shouldly), architecture tests (NetArchTest.Rules), and opt-in Cloud Azure DevOps Services E2E tests.
---

# Testing & Architecture Verification Standards

## Tier 1: Unit Tests (`TfsSync.Core.Tests`, `TfsSync.Cli.Tests`)
- Stack: `xunit.v3` (`<OutputType>Exe</OutputType>`), `NSubstitute`, `Shouldly`.
- Naming: `MethodName_StateUnderTest_ExpectedBehavior`.
- Cover happy path + boundary cases (`null`, empty/whitespace, cycles, missing keys, invalid YAML, HTTP 400/401/403/404/429/500, cancellation).
- Use `[Theory]` + `[InlineData]` / `TheoryData<...>` for compact parameterization.
- Zero real network calls. Clean up temp directories in `Dispose()`.

## Architecture Tests (`TfsSync.Architecture.Tests`)
- Stack: `NetArchTest.Rules` + `xunit.v3` + `Shouldly`.
- Enforced boundaries:
  1. `TfsSync.Core.Domain` must NOT depend on `Application`, `Infrastructure`, `Cli`, `YamlDotNet`, `Markdig`, `Spectre.Console`, `System.Net.Http`.
  2. `TfsSync.Core.Application` must NOT depend on `Infrastructure` or `Cli`.
  3. `TfsSync.Core` must NOT depend on `Cli` or `Spectre.Console`.
  4. Interfaces in `TfsSync.*` must start with `I`.
  5. CLI commands inheriting `Command` / `AsyncCommand` must be `sealed` and end with `Command`.
  6. Custom exceptions must end with `Exception`.

## Tier 3: Live E2E Integration Tests (`TfsSync.Integration.Tests`)
- Tag all live tests with `[Trait("Category", "Integration")]`.
- Read `TFS_INTEGRATION_URL`, `TFS_INTEGRATION_PROJECT`, `TFS_INTEGRATION_PAT`, optional `TFS_API_VERSION` (default `6.0`).
- If any required env var is missing/empty, dynamically skip (`Assert.Skip("...")` in xUnit v3) so offline `dotnet test` never fails.
- Tag every created work item with `tfssync-e2e` and a unique run GUID.
- Implement `IAsyncLifetime`: always delete created child & parent work items in `DisposeAsync()` (even on assertion failure) via `DELETE _apis/wit/workitems/{id}?api-version=6.0`.
