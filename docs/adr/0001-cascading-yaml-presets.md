# ADR-0001: Cascading YAML Presets & Manifest Validation

- **Status**: Accepted (Autonomous - Pending Review)
- **Date**: 2026-12-03
- **Phase**: Phase 2

## Context
Presets must inherit through `extends`, support diamonds (multiple parents), and merge deterministically: scalars override, field maps merge case-insensitively, tags merge with deduplication. Malformed YAML, duplicate keys, cycles, missing presets, and missing description files must produce stable, machine-readable errors instead of exceptions. The loaders are I/O adapters; merge and validation logic must stay testable in `TfsSync.Core.Application`.

## Options Considered
1. **Option A — Typed YamlDotNet DTOs + pure resolver/validator**: Deserialize strict camel-case DTOs with `WithDuplicateKeyChecking()`, map to domain records, then merge/validate in `Application`.
2. **Option B — Manual `YamlStream` node walking**: Walk `YamlMappingNode`/`YamlScalarNode` trees to retain line numbers and detect duplicate keys by hand.
3. **Option C — Generic dictionary binding + custom node deserializers**: Bind to `Dictionary<object, object>` and hand-write `INodeDeserializer` implementations for every document type.

## Evaluation Matrix (1–5, criteria from docs/SPEC.md)
| Criterion | Option A | Option B | Option C |
| :--- | :---: | :---: | :---: |
| Simplicity & Solo Maintainability | 5 | 2 | 2 |
| Performance & Memory | 4 | 4 | 3 |
| Code Cleanliness | 5 | 3 | 2 |
| Ecosystem Maturity | 5 | 4 | 3 |
| Cross-OS & Server/Cloud Compatibility | 5 | 5 | 5 |
| Extensibility | 4 | 3 | 4 |
| **Total** | **28** | **21** | **19** |

## Pros & Cons
- **Option A**: + least code, duplicate-key checking built in, DTOs mirror the documented YAML; - semantic errors report file/location but not the exact YAML line.
- **Option B**: + precise line numbers; - large hand-written traversal, easy to miss scalar/sequence variants, high maintenance cost.
- **Option C**: + maximum control over locations; - custom deserializers are the most complex and the least readable option.

## Decision
Use **Option A**. `PresetLoader`/`ManifestLoader` (`Infrastructure.Yaml`) own YamlDotNet and convert into domain records. `PresetResolver`/`ManifestValidator` (`Application`) are pure and depend only on the domain. Loaders return `Result<T>`; validation returns a report carrying issues plus resolved items.

### Merge contract
- `extends` accepts a scalar or sequence; parents apply in declaration order (later parents win), then the current preset.
- Scalars (`workItemType`, `htmlProfile`) use the most-derived non-null value.
- Field keys compare `OrdinalIgnoreCase`; the first-seen spelling is kept and the last value wins.
- Tags append base-first, deduplicate `OrdinalIgnoreCase`, and keep first-seen casing. Item tags append after preset tags.
- A resolved preset has `Extends = []` and the requested name.

### Error contract
- Cycles report `TFSSYNC1007` with the chain (`a -> b -> a`); missing presets report `TFSSYNC1006`.
- YAML syntax/duplicate mapping keys report `TFSSYNC1000`; manifest schema errors report `TFSSYNC1001`.
- Duplicate preset names `TFSSYNC1008`, duplicate work item keys `TFSSYNC1009`, description conflicts `TFSSYNC1004`, missing description files `TFSSYNC1003`, missing create-time `type`/`title` `TFSSYNC1010`.
- Non-fatal findings (unsupported version, missing project default, empty item list) use warning codes `TFSSYNC2xxx`.
- Any error suppresses resolved items; warnings never block a successful report.
- Relative `presetsPaths`/`presetPaths` and `descriptionFile` paths resolve against the manifest directory; an omitted preset path defaults to `<manifest-dir>/presets`.

## Consequences
- Positive: small, testable surface; no custom parser; all YAML coupling stays in Infrastructure.
- Trade-offs / Risks: semantic issue locations stop at the document/key path, not a YAML line; preset names and keys are case-insensitive by design.
