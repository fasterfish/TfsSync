# Project Progress

- **Current Phase**: Phase 2 complete; Phase 3 (Markdown-to-TFS-HTML) next.
- **Approved ADRs**: ADR-0001 Cascading YAML Presets & Manifest Validation — Accepted (Autonomous - Pending Review).
- **Last Verified Command**: `dotnet format TfsSync.slnx --verify-no-changes` (0 files changed); `dotnet build TfsSync.slnx -c Release` (0 warnings, 0 errors); `dotnet test --solution TfsSync.slnx -c Release --filter "Category!=Integration"` (67 passed).

## Completed
- Phase 0: solution tooling, CPM, strict analyzers/editorconfig, Core/Cli + four xUnit v3 projects.
- Phase 1: immutable domain models (`WorkItemNode`, presets/manifest, specs, patches, `Result<T>`, validation issues) and architecture/domain tests.
- Phase 2: `docs/adr/0001-cascading-yaml-presets.md`.
- Phase 2: `PresetLoader` (`LoadFile`/`Parse`/`LoadDirectories`), `ManifestLoader` (`Load`/`Parse`) in `Infrastructure.Yaml` with strict duplicate-key checking.
- Phase 2: `PresetCatalog`, `PresetResolver` (topological multi-parent resolution), `ManifestValidator` + `ValidationReport` in `Application`.
- Phase 2: stable `ValidationCodes` (`TFSSYNC1000`–`1010`, warnings `TFSSYNC2000`–`2002`) and structured issues.
- Phase 2: 36 new unit tests covering multi-level/diamond inheritance, cycles, missing presets/files, duplicate YAML/work-item keys, description conflicts, malformed YAML, and `examples/manifest.yaml`.

## Decisions & Notes
- `PresetDocument.Extends` is now `IReadOnlyList<string>` so diamonds are representable; parents apply in declaration order, shared ancestors once.
- Field keys merge `OrdinalIgnoreCase` keeping first-seen spelling and last value; tags append base-first, dedupe `OrdinalIgnoreCase`, keep first-seen casing.
- Loaders are instance services (ready for Phase 5 DI). Loaders return `Result<T>`; validation returns `ValidationReport` so warnings do not block resolved items.
- `ManifestDocument.SourcePath` anchors relative preset paths and `descriptionFile` paths (normalized to absolute); omitted preset paths default to `<manifest-dir>/presets`.
- Both `presetsPaths` and `presetPaths` manifest aliases are accepted.
- Scoped `.editorconfig` suppression: `CA1812` for reflection-instantiated YAML DTOs in `YamlModels.cs` only.
- Existing notes: values are `IReadOnlyDictionary<string,string>`; xUnit v3 uses MTP (`--project` or `--solution`); integration tests stay offline unless `TFS_INTEGRATION_*` is set.

## Next Action
Start Phase 3: write ADR-0002, then implement the Markdown → sanitized TFS HTML pipeline (`plain`, `default`, `inline-styled`).
