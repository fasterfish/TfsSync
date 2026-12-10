# ADR-0008: Multi-Item, Subtree, and WIQL Export via `tfssync pull`

- **Status**: Accepted
- **Date**: 2026-12-10

## Context

`tfssync inspect --yaml` exports a single work item. Teams onboarding existing Epics, Features, or query results into YAML need a multi-item export that fetches hierarchies or query matches efficiently, preserves parent-child links, and factors shared fields into `defaults:`.

## Options

1. **Dedicated `tfssync pull` command backed by `workitemsbatch` and `wiql`**: adds `pull [<id>] [--ids <list>] [--wiql <query>] [--depth <n>] [--output <file>]` plus `inspect` filtering/markdown flags, fetches items in batches of up to 200 via `POST _apis/wit/workitemsbatch?api-version=6.0` (`$expand=Relations`), orders parents before children, and deduplicates shared fields across 2+ items into `defaults:`.
2. **Overload `tfssync inspect` with multi-item/tree/WIQL flags**: keeps one command name but mixes single-item diagnostic table output with multi-item file generation and `defaults:` extraction.
3. **Fetch items one by one via `GET _apis/wit/workitems/{id}`**: simpler HTTP surface, but causes N+1 latency and throttling on medium/large work item trees.

## Scoring (1–5 against `docs/SPEC.md` criteria)

| Criterion | Opt 1: Dedicated `pull` + batch | Opt 2: Overload `inspect` | Opt 3: Single-item GET loop |
| --- | :---: | :---: | :---: |
| Simplicity & Solo Maintainability | 4 | 3 | 5 |
| Performance & Memory | 5 | 5 | 2 |
| Code Cleanliness | 5 | 3 | 4 |
| Ecosystem Maturity | 5 | 5 | 4 |
| Cross-OS & Server/Cloud Compat | 5 | 5 | 4 |
| Extensibility | 4 | 3 | 3 |
| **Total** | **28 / 30** | **24 / 30** | **22 / 30** |

## Decision

Choose **Option 1**: introduce `tfssync pull` using `workitemsbatch` (chunked at 200 items) and `wiql`, topological parent-first ordering, and automatic `defaults:` extraction (opt-out via `--no-defaults`).

## Consequences

- `ITfsClient` and `TfsHttpClient` gain `GetWorkItemsBatchAsync` and `QueryWorkItemIdsAsync` on `api-version=6.0`.
- `WorkItemManifestExporter` extends cleanly from single-item to multi-item manifests without duplicating quoting, filtering, or `--markdown` logic.
- `inspect` stays focused on inspecting one work item while sharing field-selection and export primitives.