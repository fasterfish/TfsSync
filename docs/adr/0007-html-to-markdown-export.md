# ADR-0007: HTML-to-Markdown Conversion for YAML Export (`--markdown`)

- **Status**: Accepted
- **Date**: 2026-12-10

## Context

`tfssync inspect --yaml` (and upcoming `pull`) currently exports `System.Description` as raw HTML with `htmlProfile: plain` so re-applying does not double-wrap TFS markup. While lossless, raw HTML is noisy to edit by hand. Users need an opt-in `--markdown` export flag that converts TFS HTML into clean CommonMark/GFM Markdown while keeping raw HTML as the lossless default.

## Options

1. **Zero-dependency deterministic converter in `TfsSync.Core` (`GeneratedRegex` + `WebUtility.HtmlDecode`)**: implements `IHtmlToMarkdownConverter` in `Application.Html` and `HtmlToMarkdownConverter` in `Infrastructure.Markdown`, stripping the outer `tfs-description-content` wrapper and converting headings, paragraphs, `<br>`, inline emphasis/code, fenced `<pre><code>`, links, nested lists, blockquotes, and GFM tables with zero new packages.
2. **Add third-party NuGet packages (`ReverseMarkdown` + `HtmlAgilityPack`)**: delegates conversion to external DOM/HTML libraries, adding two new transitive dependency graphs to maintain and audit.
3. **Keep raw HTML export only**: avoids converter logic entirely but forces users to hand-edit raw TFS HTML tags in exported manifests.

## Scoring (1–5 against `docs/SPEC.md` criteria)

| Criterion | Opt 1: Zero-dep converter | Opt 2: ReverseMarkdown + HAP | Opt 3: Raw HTML only |
| --- | :---: | :---: | :---: |
| Simplicity & Solo Maintainability | 5 | 4 | 4 |
| Performance & Memory | 5 | 3 | 5 |
| Code Cleanliness | 4 | 4 | 4 |
| Ecosystem Maturity | 4 | 4 | 5 |
| Cross-OS & Server/Cloud Compat | 5 | 5 | 5 |
| Extensibility | 4 | 3 | 1 |
| **Total** | **27 / 30** | **23 / 30** | **24 / 30** |

## Decision

Choose **Option 1**: implement a deterministic, zero-dependency `HtmlToMarkdownConverter` for `--markdown` export while preserving raw HTML + `htmlProfile: plain` as the default lossless mode.

## Consequences

- `Directory.Packages.props` gains zero new runtime dependencies, keeping single-file binaries compact and fast.
- Exported `--markdown` items omit `htmlProfile: plain` so `MarkdownCanonicalizer` renders them back to canonical TFS HTML on `render-html` or `apply`.
- Complex or unrecognized HTML fragments fall back cleanly to decoded inline text/markup without throwing.