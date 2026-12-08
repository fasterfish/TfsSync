# ADR-0005: Manifest v0.8.0 Unification & Collection Policies

- **Status**: Accepted
- **Date**: 2026-12-08
- **Phase**: Phase 8 (Manifest v0.8.0)

## Context
`v0.7` manifests carry parallel spellings for the same concept: `key` vs `id`, `parent` vs `parentId` vs `links`, top-level `tags` vs `fields`, and presets shaped differently from items. Composition and server behaviour are implicit (tags always union locally and always append remotely), so repeatable syncs and organisation-wide tag policies cannot be expressed. `v0.8.0` collapses each concept to one spelling, makes composition (`inherit`) and synchronization (`reconcile`) explicit, and supersedes the `key`/`parent`/`tags` design of ADR-0001 while retaining its lazy preset loading and error contract.
## Options Considered
1. **Option A — Clean break (`v0.8.0`)**: one `id`, preset = `WorkItemTemplate`, dictionary `links`, explicit `inherit`/`reconcile`; legacy keys rejected outright.
2. **Option B — Deprecation window**: keep `key`, flat `parent`, top-level `tags` for one minor release with warnings, remove them in `v0.9.0`.
3. **Option C — Keep legacy shapes, bolt on policies**: retain `key`/`parentId`/`tags` and add `inherit`/`reconcile` around them.
## Evaluation Matrix (1–5, criteria from docs/SPEC.md)
| Criterion | Option A | Option B | Option C |
| :--- | :---: | :---: | :---: |
| Simplicity & Solo Maintainability | 5 | 3 | 2 |
| Performance & Memory | 5 | 4 | 4 |
| Code Cleanliness | 5 | 3 | 2 |
| Ecosystem Maturity | 5 | 5 | 4 |
| Cross-OS & Server/Cloud Compatibility | 5 | 5 | 5 |
| Extensibility | 5 | 4 | 4 |
| **Total** | **30** | **24** | **21** |
## Pros & Cons
- **Option A**: + one spelling, one template shape, one merge path; validation, schemas, and tests share code; - every example, schema, and README block changes in a single release.
- **Option B**: + gentler upgrade; - two code paths and dual-shape validation for a solo project, and the ambiguity survives the release that was meant to remove it.
- **Option C**: + smallest diff now; - keeps three ways to express hierarchy and two ways to express tags, so policies remain unenforceable.
## Decision
Use **Option A**: a clean break with zero compatibility shims. `v0.8` rejects legacy `key`, top-level `parent`/`parentId`/`tags`/`assignedTo`/`areaPath`/`iterationPath`/`state`, and per-item `inline:` with `TFSSYNC1001`. One record `WorkItemTemplate` (type, title, description, descriptionFile, htmlProfile, presets, fields, links, inherit, reconcile) is shared: `Preset` = template + `name`, `WorkItem` = template + `id`, root `defaults` = template.
### 1. One identifier: `id`
| `id` value | Interpretation | Plan |
| :--- | :--- | :--- |
| `1227887` | existing TFS work item | `UPDATE`; may be a link target |
| `feat-auth` | local manifest reference | `CREATE`; targetable; edge in the topological sort |
| omitted / `null` | anonymous item | `CREATE`; never targetable |
| `"12345"` | ambiguous | `TFSSYNC1024` at validation |
String ids must be unique (`TFSSYNC1009`); created items are written back by `ManifestIdPatcher`.
### 2. Preset == WorkItem without `id`
Named presets come only from root `inlinePresets` or an explicitly configured presets directory (lazy loading and `TFSSYNC1006` unchanged); `presets:` is recursive and `A -> B -> A` fails with `TFSSYNC1007`; per-item `inline:` is removed.
### 3. Lean top-level surface
Only pipeline-relevant attributes stay at top level: `id`, `type`, `title`, `description` (renamed from `descriptionMarkdown`), `descriptionFile`, `htmlProfile`, `presets`, `links`, `fields`, `inherit`, `reconcile`. `tags`, `assignedTo`, `areaPath`, `iterationPath`, `state` exist only in `fields`, by canonical reference name or the existing short aliases (`Tags` <-> `System.Tags`); `fieldAliases` still apply.
```yaml
inlinePresets: [{ name: story-base, type: User Story, fields: { System.Tags: [base] } }]
items:
- { id: feat-auth, title: Sign-in, presets: [story-base], fields: { System.Tags: "auth; web", System.AssignedTo: user@example.com }, links: { parent: epic, related: [12345, story-2] }, inherit: { fields: { System.Tags: override } }, reconcile: { fields: { System.Tags: replace }, links: { related: replace } } }
```
`title` + `fields.System.Title` and `description` + `fields.System.Description` conflict (`TFSSYNC1017`); `fields.System.Tags` accepts a YAML list or a `;`-delimited string and normalizes to a case-insensitive set.
### 4. `links` dictionary and scalar `parent`
`links` is keyed by alias (`parent`, `child`, `related`, `predecessor`, `successor`, …) or canonical `System.LinkTypes.*`; keys are canonicalized before merge, so alias plus reference declarations collapse instead of colliding. `links.parent` is strictly scalar (`int | string | null`); an array is `TFSSYNC1025`.

| `links.parent` | Local composition | Server |
| :--- | :--- | :--- |
| omitted | inherited from presets, else unset | untouched |
| value | set/reparent; last preset wins | hierarchy link set, replacing the current parent |
| `null` | clears inherited parent | detach hierarchy link |
Other link types accept a scalar or list of `int | string | { target, comment }`; `comment` maps to the TFS relation comment (today only bare scalars parse). A target resolves to a local `id` first, then a positive integer TFS id, else `TFSSYNC1020`; zero/negative integers are `TFSSYNC1019`.
### 5. `inherit` and `reconcile`
Both mirror the `fields`/`links` shape, with `links.default` as the per-type fallback, and apply only to collections: `System.Tags` and multi-target link types. Declaring either for a scalar field or `links.parent` is `TFSSYNC1026`.
**`inherit`** (`extend` default | `override`) governs local composition (`Presets -> WorkItem`, `Base -> Derived`). It binds to the declaring node: derived presets and child items inherit values, not the policy, unless it is declared in `defaults` or repeated locally. `extend` unions with case-insensitive dedupe; `override` replaces inherited values, and `[]` clears them to empty.

| Value after preset resolution | `reconcile: append` (default) | `reconcile: replace` |
| :--- | :--- | :--- |
| key/field absent | unmanaged: no server change | unmanaged: no server change |
| `[]` | no-op (`UNCHANGED`) | delete every current value of that field/link type |
| `[a, b]` | add missing values only; `UNCHANGED` when desired ⊆ current | exact 1:1 within that field/link type; `UNCHANGED` when equal |
### Implementation roadmap (follow-up, not this change set)
1. Domain/YAML/presets: `WorkItemTemplate`/`WorkItem`, unified `id`, `FieldValue` (scalar | list), `LinkTarget { target, comment }`, `inherit`/`reconcile` models, loader updates, preset cycle detection.
2. Planner/Diff/Reconcile: graph edges from string ids, parent detach, append/replace field and per-link-type diffs, `UNCHANGED` rules.
3. CLI/JSON schema/docs: `schemas/*.json`, every `examples/*/manifest.yaml`, README, `docs/validation-codes.md` (add 1024–1026, re-purpose 1017, retire 1011/1012/1018), write-back.
## Consequences
- Positive: one spelling per concept; presets and items share one shape and one test path; selective tag and link policies become expressible; diffing stays client-side and idempotent.
- Trade-offs / Risks: the hard break rewrites every example, schema, and README block at once; `reconcile: replace` is destructive for links and needs loud documentation; `fields` values widen from `string` to scalar-or-list, and `append` defaults mean stale server tags or links are only removed when `replace` is declared.
