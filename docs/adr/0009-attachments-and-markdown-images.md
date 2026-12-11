# ADR-0009: Declarative Attachments and Local Markdown Images

- **Status**: Accepted
- **Date**: 2026-12-11

## Context

Work item descriptions routinely reference screenshots, diagrams, and specification PDFs stored beside the
manifest. TFS / Azure DevOps has no inline binary field: a file must be uploaded to the attachment service
and referenced by its returned URL. Teams need this declaratively, repeatable across runs, validatable
offline, and independent of the process working directory.

## Options

1. **Direct REST attachment upload**: `POST {project}/_apis/wit/attachments?fileName=...&api-version=6.0`
   with `application/octet-stream` for declarative `attachments:` entries and for local Markdown `<img src>`
   paths, then rewrite both to the returned URL. Sandbox root is the manifest directory.
2. **Embed binaries as base64 `data:` URIs** in the rendered HTML: no upload call, but payloads balloon,
   HTML diffs become unreadable, TFS Web UI truncates large descriptions, and re-apply ordering is unstable.
3. **Manual upload only**: require users to upload files in the web UI and reference absolute URLs; zero file
   handling, but no declarative repeatability and no offline validation of local assets.

## Scoring (1–5 against `docs/SPEC.md` criteria)

| Criterion | Opt 1: Direct REST upload | Opt 2: Base64 embed | Opt 3: Manual upload |
| --- | :---: | :---: | :---: |
| Simplicity & Solo Maintainability | 4 | 3 | 5 |
| Performance & Memory | 5 | 1 | 5 |
| Code Cleanliness | 5 | 2 | 3 |
| Ecosystem Maturity | 5 | 4 | 5 |
| Cross-OS & Server/Cloud Compat | 5 | 3 | 2 |
| Extensibility | 4 | 2 | 1 |
| **Total** | **28 / 30** | **15 / 30** | **21 / 30** |

## Decision

Choose **Option 1**: upload each referenced file once per run through the attachment REST endpoint with
`application/octet-stream`, then substitute the returned attachment URL into `attachments:` relations and
into local Markdown image sources.

## Consequences

- Sandbox root is `ManifestDirectory` (`Path.GetDirectoryName(manifest.SourcePath)`), propagated through
  `SyncPlanItem`; local paths never resolve against `Environment.CurrentDirectory`. Offline validation rejects
  missing or unreadable files (`TFSSYNC1027`) and absolute or directory-escaping paths (`TFSSYNC1028`).
- Per-run uploads deduplicate by file SHA-256. `AttachedFile` relations carry GUID attachment URLs (not a
  numeric work item `TargetId`), so idempotent deduplication matches `Rel == "AttachedFile"` on
  `TfsWorkItemRelation.Attributes` (`name` and optional `comment`).
- `schemas/manifest.schema.json` and `schemas/preset.schema.json` gain the optional `attachments` property.
- `ITfsClient` gains `UploadAttachmentAsync`; CLI help, validation codes, and examples document the flow.
