# ADR-0002: Markdown-to-TFS-HTML Canonicalization & Style Profiles

- **Status**: Accepted (Autonomous - Pending Review)
- **Date**: 2026-12-03
- **Phase**: Phase 3

## Context
TFS/Azure DevOps work item descriptions are HTML, but authoring happens in Markdown. The rendered HTML must be deterministic, free of `<style>`/`<script>` elements, and optionally readable in the TFS Web UI without tenant-level CSS administration. Rendering must stay testable offline, work on Windows/Linux, and keep `Markdig` out of `TfsSync.Core.Domain` and `TfsSync.Core.Application`.

## Options Considered
1. **Option A — Markdig render + `[GeneratedRegex]` post-processing**: one shared advanced pipeline, then sanitize and inject compact inline styles with generated regexes.
2. **Option B — Custom `HtmlRenderer` subclass**: override block/inline writers to emit profile-specific markup and sanitize during rendering.
3. **Option C — DOM-based sanitizer (AngleSharp/HtmlAgilityPack)**: parse rendered HTML, remove nodes, and set style attributes on the DOM.

## Evaluation Matrix (1–5, criteria from docs/SPEC.md)
| Criterion | Option A | Option B | Option C |
| :--- | :---: | :---: | :---: |
| Simplicity & Solo Maintainability | 5 | 2 | 3 |
| Performance & Memory | 5 | 5 | 2 |
| Code Cleanliness | 4 | 3 | 4 |
| Ecosystem Maturity | 5 | 4 | 4 |
| Cross-OS & Server/Cloud Compatibility | 5 | 5 | 4 |
| Extensibility | 3 | 4 | 5 |
| **Total** | **27** | **23** | **22** |

## Pros & Cons
- **Option A**: + tiny surface, no new dependency, easy to unit test; - regex post-processing assumes well-formed Markdig output.
- **Option B**: + precise tag emission and sanitization; - many overrides, fragile against Markdig internals, slowest to maintain.
- **Option C**: + robust DOM editing; - requires a new NuGet package (ADR) and full DOM parse per render.

## Decision
Use **Option A**. `MarkdownCanonicalizer` (`Infrastructure.Markdown`) owns `Markdig` (`UseAdvancedExtensions()`) and delegates HTML work to `HtmlTransformer` (`Application.Html`) behind `IDescriptionCanonicalizer`/`IHtmlTransformer`. `HtmlStyleProfile` lives in `Domain`.

### Canonicalization contract
- `null`/whitespace Markdown renders as an empty string for every profile (no wrapper).
- Markdig output is emitted with `\n` line endings; no timestamps, GUIDs, or culture-dependent formatting (deterministic across runs).
- Sanitization always removes `<script>`/`<style>` elements (paired, self-closing, and unclosed), and strips `on*` event-handler attributes. It never rewrites text content or entities.
- `plain` returns the sanitized body. `default` wraps it in `<div class="tfs-description-content">`. `inline-styled` wraps it and merges compact styles into `table`, `th`, `td`, `pre`, `code`, `blockquote`, preserving any pre-existing `style` attribute.

### Profile parsing
- Names are case-insensitive: `plain`, `default`, `inline-styled` (alias `inlinestyled`).
- Missing/blank names default to `default`; unknown names fail `TryParse` and never throw.

## Consequences
- Positive: no new package, one Markdig pipeline instance, pure transform is fully unit-testable, TFS UI formatting without admin CSS.
- Trade-offs / Risks: regex injection is pragmatic, not a general HTML sanitizer; raw HTML outside the stripped elements passes through. If stricter sanitization is ever needed, Option C can replace `HtmlTransformer` without touching callers.
