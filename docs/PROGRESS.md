# Project Progress

- **Current Phase**: Phase 3 complete; Phase 4 (dual-compatible TFS REST client) next.
- **Approved ADRs**: ADR-0001 Cascading YAML Presets — Accepted (Autonomous - Pending Review); ADR-0002 Markdown-to-TFS-HTML — Accepted (Autonomous - Pending Review).
- **Last Verified Command**: `dotnet format TfsSync.slnx --verify-no-changes` (0 files changed); `dotnet build TfsSync.slnx -c Release` (0 warnings, 0 errors); `dotnet test --solution TfsSync.slnx -c Release --filter "Category!=Integration"` (117 passed).

## Completed
- Phase 0: solution tooling, CPM, strict analyzers/editorconfig, Core/Cli + four xUnit v3 projects.
- Phase 1: immutable domain models (`WorkItemNode`, presets/manifest, specs, patches, `Result<T>`, validation issues) and architecture/domain tests.
- Phase 2: `PresetLoader`, `ManifestLoader`, `PresetCatalog`, `PresetResolver`, `ManifestValidator` + `ValidationReport` with stable `TFSSYNC1xxx`/`2xxx` codes and 36 unit tests.
- Phase 3: `docs/adr/0002-markdown-to-tfs-html.md`.
- Phase 3: `HtmlStyleProfile` + parser (`plain`/`default`/`inline-styled`), `IDescriptionCanonicalizer`, `IHtmlTransformer`, `HtmlTransformer`, `MarkdownCanonicalizer` (shared Markdig `UseAdvancedExtensions()` pipeline).
- Phase 3: 50 new tests incl. profiles/wrappers, headings, tables, fenced code, blockquotes, script/style/event-handler stripping, style merging, determinism, LF-only output, Application↛Markdig boundary.

## Decisions & Notes
- Markdig 1.6.0 added to `TfsSync.Core` (already approved list). `Markdig.Markdown.ToHtml` is fully qualified because `Infrastructure.Markdown` shadows the type name.
- `[GeneratedRegex]` uses `matchTimeoutMilliseconds: 1000` to satisfy MA0009; inline styles live in a `FrozenDictionary` keyed `OrdinalIgnoreCase`.
- Sanitization strips paired/self-closing/unclosed `<script>`/`<style>` and `on*` attributes; existing `style` values are preserved and merged (piggyback declarations win).
- Empty/whitespace Markdown yields empty HTML for every profile; no wrapper is emitted. `default`/`inline-styled` wrap in `<div class="tfs-description-content">`.
- Existing notes: values are `IReadOnlyDictionary<string,string>`; xUnit v3 uses MTP (`--project` or `--solution`); integration tests stay offline unless `TFS_INTEGRATION_*` is set.

## Next Action
Start Phase 4: write ADR-0003, then implement `TfsClientOptions`, `ITfsClient`/`TfsHttpClient`, `WorkItemPatchBuilder`, source-generated JSON, and `MockHttpMessageHandler` tests.
