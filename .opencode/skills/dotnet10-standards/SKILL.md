---
name: dotnet10-standards
description: C# 14 / .NET 10 coding standards, analyzer configuration, formatting, performance, and memory efficiency rules.
---

# .NET 10 & C# 14 Engineering Standards

## Language Features (Use Naturally)
- File-scoped namespaces, primary constructors, collection expressions (`[]`, `[.. items]`).
- `required` + `init` for DTOs/configs; `sealed` by default on concrete classes.
- C# 14 `field` contextual keyword for simple property validation instead of manual backing fields.
- `params ReadOnlySpan<T>` where it cleanly avoids heap allocations.
- `[GeneratedRegex]` for all regexes; `TimeProvider` instead of `DateTime.UtcNow`.
- Propagate `CancellationToken` on all async APIs; use `.ConfigureAwait(false)` in `TfsSync.Core`.
- Guard public method parameters with `ArgumentNullException.ThrowIfNull` / `ArgumentException.ThrowIfNullOrWhiteSpace`.

## Performance & Low Memory (Without Sacrificing Cleanliness)
- Use `System.Text.Json` source generation (`[JsonSerializable]`, `JsonSerializerContext`) for all TFS payloads.
- Use `FrozenDictionary` / `FrozenSet` for static lookup tables (style maps, allowed tags).
- Use `SearchValues<char>` / `SearchValues<string>` for repeated scanning.
- Prefer `ReadOnlySpan<char>` and `StringComparison.Ordinal` / `OrdinalIgnoreCase`.
- Stream HTTP bodies (`ReadAsStreamAsync` / `ReadFromJsonAsync`); avoid intermediate string copies.
- Never use `unsafe` or obscure micro-optimizations on cold paths; code clarity wins.

## Tooling & Analyzers
- `Directory.Build.props`: `net10.0`, `LangVersion=latest`, `Nullable=enable`, `ImplicitUsings=enable`, `TreatWarningsAsErrors=true`, `EnforceCodeStyleInBuild=true`, `AnalysisLevel=latest-all`, `Deterministic=true`, `Meziantou.Analyzer`, `SonarAnalyzer.CSharp`.
- `Directory.Packages.props`: `ManagePackageVersionsCentrally=true`, `CentralPackageTransitivePinningEnabled=true`. If a NuGet version is unavailable, pick the latest stable `net10.0`-compatible version and note it in `docs/PROGRESS.md`.
- `TfsSync.Core.csproj`: `<GenerateDocumentationFile>true</GenerateDocumentationFile>`.
- Suppress only genuinely noisy rules in `.editorconfig` (e.g., `CA1707` in tests, `CA1812` for DI-instantiated CLI commands).
- Mandatory gate: `dotnet format --verify-no-changes` must exit `0`.
