---
name: tfs-rest-and-html
description: Dual compatibility between self-hosted Azure DevOps Server (TFS) and Azure DevOps Services (Cloud), NTLM/PAT auth, JSON Patch, and HTML sanitization.
---

# TFS / Azure DevOps Server & Cloud Compatibility Guide

## Dual URL & API Version Contract
- Normalize `BaseUrl` to always end with `/`. Never hardcode `/tfs/` in URL templates:
  - On-prem Server: `https://tfs.company.local/tfs/DefaultCollection/`
  - Cloud Services: `https://dev.azure.com/my-sandbox-org/`
- Default `api-version=6.0` (configurable). Supported identically by Azure DevOps Server 2020/2022+ and Azure DevOps Services Cloud.
- Endpoints (escape `{project}` and `{type}` via `Uri.EscapeDataString`):
  - `GET _apis/wit/workitems/{id}?$expand=relations&api-version={v}`
  - `POST {project}/_apis/wit/workitems/${type}?api-version={v}` (`Content-Type: application/json-patch+json`)
  - `PATCH _apis/wit/workitems/{id}?api-version={v}` (`Content-Type: application/json-patch+json`)
  - `DELETE _apis/wit/workitems/{id}?api-version={v}` (soft-delete to recycle bin; used for E2E cleanup)
- Note: `"User Story"` MUST become `$User%20Story`.

## JSON Patch & Relations
- Operations array: `[{"op":"add","path":"/fields/System.Title","value":"..."}]`.
- Tags field: `/fields/System.Tags` joined by `"; "`.
- Parent link (child -> parent): `path: "/relations/-"`, `value: { "rel": "System.LinkTypes.Hierarchy-Reverse", "url": "{BaseUrl}_apis/wit/workItems/{parentId}" }`.

## Authentication (Cross-OS)
- `AuthMode.Ntlm` (default on Windows on-prem): `UseDefaultCredentials = true`. No manual `Authorization` header.
- `AuthMode.Pat` (works on Linux, Windows, Cloud, and on-prem): `Authorization: Basic Base64(":" + pat)`.
- Never log PATs or `Authorization` headers in console output or `TfsApiException`.

## HTML Safety for TFS Fields
- TFS Web UI strips `<style>` and `<script>` tags. Always strip them deterministically via `[GeneratedRegex]` in `MarkdownCanonicalizer`.
- Support profiles: `plain` (raw sanitized HTML), `default` (wrapper `<div class="tfs-description-content">`), `inline-styled` (adds compact inline styles to `table`, `th`, `td`, `pre`, `code`, `blockquote` so rendering looks clean without TFS admin CSS).
