# TfsSync

[![CI](https://github.com/fasterfish/TfsSync/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/fasterfish/TfsSync/actions/workflows/ci.yml)
[![NuGet](https://img.shields.io/nuget/v/TfsSync.svg)](https://www.nuget.org/packages/TfsSync)
[![GitHub Release](https://img.shields.io/github/v/release/fasterfish/TfsSync.svg)](https://github.com/fasterfish/TfsSync/releases)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)

`tfssync` creates and updates work items in **self-hosted TFS / Azure DevOps Server** and **Azure DevOps Services (Cloud)** from one flat YAML manifest. Items inherit cascading presets and carry Markdown descriptions rendered to canonical TFS HTML.

- **Offline-first** — `validate`, `render-html`, and `apply --dry-run` need no server.
- **Parent-first** — parents are created before children; a failing branch never aborts independent branches.
- **Server + Cloud** — one REST client for both URL shapes, PAT or NTLM.

## Quick start

1. Install from NuGet as a global .NET tool (requires the .NET 10 runtime):

   ```bash
   dotnet tool install -g TfsSync
   ```

   Alternatively, download the single-file binary for `win-x64`, `linux-x64`, `linux-arm64`, or `osx-arm64` from [GitHub Releases](https://github.com/fasterfish/TfsSync/releases) and extract `tfssync.exe` / `tfssync`; it needs no .NET runtime or container.
2. Validate and preview a bundled example entirely offline:

```bash
tfssync validate examples/01-presets-composition/manifest.yaml
tfssync apply examples/01-presets-composition/manifest.yaml --dry-run
```

To build from source, see [Development](#development).

## Configuration

Settings resolve in this order: **CLI flags → environment → manifest `tfs` → built-in defaults**.

| Variable | Purpose | Default |
| --- | --- | --- |
| `TFS_URL` | Collection/organization root **without** project (`--url` overrides) | `tfs.url` |
| `TFS_PROJECT` | Target project (`--project` overrides) | `tfs.project` |
| `TFS_PAT` | Personal Access Token for `pat` auth (**Work Items: Read, write, & manage**) | — |
| `TFS_AUTH` | `none`, `pat`, or `ntlm` (`--auth` overrides) | `tfs.auth`; `pat` when `TFS_PAT` is set, else `none` |
| `TFS_API_VERSION` | `api-version` query value (`6.0` for Server 2020+/Cloud, `5.0`/`5.1` for TFS 2018/2019) | `tfs.apiVersion`; otherwise `6.0` |

Point the URL at the collection/organization root (`https://tfs.local/tfs/DefaultCollection/` or `https://dev.azure.com/my-org/`) and pass the project separately. The URL must not include a query string, fragment, or embedded user information (`user:pass@`); `tfssync` rejects those before sending a request. PATs are never written to logs, URLs, or exception messages.

```powershell
$env:TFS_URL = "https://tfs.local/tfs/DefaultCollection/"   # on-prem NTLM
tfssync apply examples/01-presets-composition/manifest.yaml --auth ntlm --project MyProject
$env:TFS_URL = "https://dev.azure.com/my-org/"              # Cloud or on-prem PAT
$env:TFS_PAT = "<token>"
tfssync apply examples/01-presets-composition/manifest.yaml --project MyProject
```

`--auth ntlm` uses Windows Integrated Authentication out of the box on Windows, whereas Linux/macOS requires a Kerberos ticket (`kinit`) or `--auth pat` with `TFS_PAT`.

## CLI reference

| Command | Description |
| --- | --- |
| `validate <manifest> [--var <KEY=VALUE>]` | Loads the manifest, resolves presets and variables, and reports issues offline. |
| `render-html <path> [--profile <plain\|default\|inline-styled>] [--var <KEY=VALUE>]` | Renders Markdown or every manifest description to TFS HTML on `stdout`. |
| `apply <manifest> [--project <name>] [--dry-run] [--online] [--only <ids>] [--with-children] [--var <KEY=VALUE>] [--write-back\|--no-write-back] [--json]` | Plans or executes creates, updates, parent links, and declared `links`. |
| `inspect <id> [--yaml] [--markdown] [--fields <list>] [--all-fields] [--skip-server-readonly]` | Fetches one work item and prints its fields and relations, or exports it as a single-item `version: "1"` YAML manifest. |
| `pull [<id>] [--ids <list>] [--wiql <query>] [--project <name>] [--depth <n>] [-o\|--output <path>] [--fields <list>] [--all-fields] [--skip-server-readonly] [--markdown] [--no-defaults] [--as-template]` | Exports a work item subtree, a list of ids, or WIQL results as one `version: "1"` YAML manifest. |
| `query [--wiql <query>] [--project <name>] [--state <state>] [--type <type>] [--area <path>] [--iteration <path>] [--assigned-to <user>] [--tag <tag>] [--top <n>] [--json]` | Queries work items read-only and prints a table or strict JSON. |
| `init [directory] [--project <name>] [--url <url>] [--auth <mode>] [--with-presets] [--force]` | Scaffolds a manifest and optional presets directory offline. |
| `--version` | Prints the CLI version. |

`apply` accepts `--url`, `--auth`, and `--api-version`; repeatable `--var KEY=VALUE` overrides manifest `vars` before validation, and `--only <ids>` (comma-separated or repeated local ids / numeric TFS ids, optionally with `--with-children`) restricts the run to a subset of the plan. `inspect` accepts the connection options but no `--project`. By default `inspect` filters to editable fields offline; `--fields` takes comma-separated reference names or trailing-wildcard masks such as `Custom.*,Microsoft.VSTS.*`, and `--all-fields` also shows system, audit, and read-only fields. `--skip-server-readonly` is optional: it queries project field metadata (`_apis/wit/fields`) and hides the fields the server marks read-only. `--yaml` writes a single-item `version: "1"` manifest to `stdout` with the raw HTML `description` unchanged; the export also declares `tfs.project` when the item reports one and sets `htmlProfile: plain` so raw TFS HTML is not wrapped again on `render-html` or `apply`. `--markdown` (with `--yaml`) converts that HTML to Markdown, emits a clean `description: |` block, and omits `htmlProfile: plain`; `--markdown` without `--yaml` exits `2`. `--dry-run` plans without writing, `--dry-run --online` queries the current TFS state read-only and reports `CREATE` / `UPDATE` / `UNCHANGED` / `ERROR` with `FIELD <name>: old -> new` previews (HTML-stripped for descriptions and truncated at 60 characters), the parent diff, and link additions and removals (`--online` without `--dry-run` exits `2`, `--json` mirrors the same tree plus untruncated `fieldChanges`, and plain `--dry-run` stays strictly offline with zero requests), `--json` replaces tables with one JSON object (stdout stays strictly JSON-only; errors and warnings go to `stderr`), and `--write-back` / `--no-write-back` override root `writeBack` (passing both exits `2`). An `apply --dry-run --json` item also reports `clearsParent`, `tagsDeclared`, `tags`, and the effective `reconcile` policy. Offline dry-run plans list `ATTACH <name>` for declared attachments and `IMAGE <src>` for local Markdown images (`attachments` in `--json`); `apply --dry-run --online` adds `+ ATTACH <name>` for missing files (`attachmentsToAdd` in `--json`) and stays read-only with zero uploads. `-v` / `--verbose` sends diagnostics to `stderr`, keeping stdout clean for tables, HTML, and `--json`. `--help` is available on every command.

`pull` takes exactly one source: `pull <id>` (the item with its whole child subtree), `pull --ids 1,2,3`, or `pull --wiql "<query>"` (uses `--project` or `TFS_PROJECT`). `--depth` defaults to unlimited for `<id>` and to `0` for `--ids` / `--wiql`, so only the roots are exported unless you raise it. Items are emitted parent-first, and fields every item shares are deduplicated into `defaults.fields` unless `--no-defaults` is passed. `--markdown` converts descriptions, `--fields` / `--all-fields` filter them like `inspect`, and `--skip-server-readonly` queries `_apis/wit/fields` once per unique project. Clean YAML goes to `stdout` (`-v` diagnostics stay on `stderr`), or `-o` / `--output` writes it atomically as UTF-8. `--as-template` exports the same tree as a reusable template: numeric ids become deterministic local string ids, internal `links.parent` and inter-item link targets are rewritten to those ids (external numeric targets stay numeric), and `writeBack: false` is emitted so repeated applies do not edit the template.

`query` is read-only and never writes to TFS. It prints a compact table (ID, type, state, assigned-to, title) or, with `--json`, one strict JSON object on `stdout` with `project`, `wiql`, `totalCount`, `returnedCount`, `truncated`, and `items`. Pass a raw `--wiql` query, or structured filters (`--state`, `--type`, `--area`, `--iteration`, `--assigned-to`, `--tag`); `--wiql` is mutually exclusive with the structured filter flags. `--assigned-to` accepts `@Me`; quote it as `'@Me'` in PowerShell, which otherwise interprets unquoted `@Me` as splatting. `--top` defaults to `50` and is applied client-side before the `workitemsbatch` fetch, so no server-specific `$top` is sent. The project comes from `--project` or `TFS_PROJECT`.

`init` is purely offline scaffolding. It writes a valid `manifest.yaml` whose first line is the `# yaml-language-server: $schema=...` hint, plus `tfs.project` (default `MyProject`) and starter parent/child items. `--with-presets` also creates `presets/team.yaml` and sets `presetsPaths: [./presets]`. Existing scaffold files are refused unless `--force` is passed.

Exit codes: `0` success, `1` runtime failure (TFS/HTTP error, failed branch, cancellation), `2` invalid input, manifest, or configuration.

### Example output

```text
$ dotnet run --project src/TfsSync.Cli -- apply examples/03-presets-and-defaults/manifest.yaml --dry-run
Sync plan
├── CREATE feat-yaml-sync YAML-based Work Item Sync
│   ├── TAGS append: sprint-42; tfssync; automation
│   ├── CREATE task-preset-engine Implement cascading YAML preset resolver
│   │   ├── PARENT -> feat-yaml-sync
│   │   └── TAGS append: tfssync; backend; dotnet; sprint-42
│   └── CREATE task-tfs-client Implement Server/Cloud compatible REST client
│       ├── PARENT -> feat-yaml-sync
│       ├── LINK Dependency-Reverse (replace) -> task-preset-engine
│       ├── LINK Related (append) -> #1234
│       └── TAGS append: rest-api
└── UPDATE #4242 Follow up on an existing work item
    ├── PARENT -> #1234
    └── TAGS append: sprint-42; tfssync
3 create(s), 1 update(s), 5 link(s).
Dry run — no TFS requests were sent.
```

```text
$ dotnet run --project src/TfsSync.Cli -- apply examples/03-presets-and-defaults/manifest.yaml --dry-run --verbose
[cli] apply: loading manifest 'examples/03-presets-and-defaults/manifest.yaml'
[cli] apply: plan contains 4 work item(s)
[cli] apply: dry run, no TFS requests will be sent
```

The `[cli]` lines go to `stderr`; stdout is the same plan table and summary shown above. A live `apply` prints a summary table (`CREATED`, `UPDATED`, `UNCHANGED`, `SKIPPED`, `FAILED`) with assigned ids; `Details` summarizes the created type/revision, changed field names, or parent link. `--json` writes one object with the same counts and per-item outcomes instead.

```text
$ tfssync apply examples/05-pulled-subtree-markdown/manifest.yaml --dry-run --online
Online dry run
├── UPDATE #4240 YAML-based Work Item Sync
│   └── FIELD System.State: Active -> Closed
├── UPDATE #4241 Implement cascading YAML preset resolver
│   ├── FIELD Microsoft.VSTS.Scheduling.RemainingWork: 6 -> 8
│   └── + Related -> #4242
└── UPDATE #4242 Batch work items through workitemsbatch
    └── PARENT #4260 -> #4240
0 create(s), 3 update(s), 0 unchanged, 0 error(s).
Online dry run — read current TFS state; no changes were written.
```

`--dry-run --online` sends only read-only requests (batched `workitemsbatch` reads with per-item `GET` fallback); the tree lists the fields that would actually change, parent moves, link `+` / `-` differences, and `+ ATTACH` lines for missing files. It exits `1` when any item reports `ERROR`.

```text
$ tfssync init ./sprint --project MyProject --with-presets
Created C:\work\sprint\manifest.yaml
Created C:\work\sprint\presets\team.yaml
Next: tfssync validate manifest.yaml
```

```text
$ tfssync query --project MyProject --state Active --assigned-to '@Me' --top 10
┌──────┬───────┬────────┬─────────────┬─────────────────────────────────┐
│ ID   │ Type  │ State  │ Assigned To │ Title                           │
├──────┼───────┼────────┼─────────────┼─────────────────────────────────┤
│ 4242 │ Task  │ Active │ Marat       │ Batch work items through ...    │
│ 4243 │ Bug   │ Active │ Marat       │ Fix flaky nightly restore       │
└──────┴───────┴────────┴─────────────┴─────────────────────────────────┘
Showing 2 of 12 work item(s).
```

```text
$ tfssync inspect 4242 --yaml
version: "1"
tfs:
  project: MyProject
items:
  - id: 4242
    type: Task
    title: Follow up on an existing work item
    htmlProfile: plain
    description: |
      <div>Investigate the flaky nightly restore.</div>
    fields:
      System.AreaPath: 'MyProject\Server'
      System.IterationPath: 'MyProject\Sprint 42'
      System.State: Active
      Custom.ReleaseTrain: "2026.1"
    links:
      parent: 1234
```

The export is one `item` with an integer `id` (an `UPDATE`), the raw HTML `description`, editable `fields`, and `links` including `parent` and comments; paste it under `items:` in any manifest.

```text
$ tfssync pull 4240 --markdown
version: "1"
tfs:
  project: TfsSyncSandbox
defaults:
  fields:
    System.AreaPath: 'TfsSyncSandbox\Server'
    System.IterationPath: 'TfsSyncSandbox\Sprint 42'
    System.Tags:
      - onprem
      - sync
items:
  - id: 4240
    type: Feature
    title: YAML-based Work Item Sync
    description: |
      ## Goal

      Sync a whole work item subtree out of TFS and back in from one reviewable manifest.

      - One `item` per work item, parents before children
      - Shared `System.AreaPath`, `System.IterationPath`, and tags in `defaults.fields`
    fields:
      Microsoft.VSTS.Common.Priority: 1
      System.State: Active
  - id: 4241
    type: Task
    title: Implement cascading YAML preset resolver
    description: |
      Replace the legacy string keys with the invariant local-id graph, then confirm the
      result with `tfssync validate examples/01-presets-composition/manifest.yaml`.
    fields:
      Microsoft.VSTS.Scheduling.RemainingWork: 8
      System.State: Closed
    links:
      parent: 4240
      related:
        - target: 4242
          comment: Shares the REST client fixtures
  - id: 4242
    type: Task
    title: Batch work items through workitemsbatch
    description: |
      Fetch up to 200 ids per `workitemsbatch` request with `$expand=relations`, so the
      exporter can rebuild `links.parent` without one round trip per work item.
    fields:
      Microsoft.VSTS.Scheduling.RemainingWork: 4
      System.State: Active
    links:
      parent: 4240
```

The subtree arrives parent-first with Markdown descriptions, no `htmlProfile: plain`, and one `defaults.fields` entry per shared field; the complete file is [example 05](examples/05-pulled-subtree-markdown/manifest.yaml).

## Lifecycle & safety

`tfssync` keeps no local state. It reads YAML, sends REST requests, and exits.

- **Unified `id`**: `id: 4242` (unquoted positive integer) updates an existing TFS item; `id: feat-auth` (non-numeric string) creates an item and makes it targetable by local links; an omitted or `null` id creates an anonymous item. A quoted numeric id such as `"4242"` is ambiguous and fails with `TFSSYNC1024`.
- **`UPDATE`**: fetches the item and diffs fields, tag sets, numeric values, the parent relation, and links client-side, dropping redundant operations and reporting `UNCHANGED` without a `PATCH` when nothing differs. Omitted fields and an omitted description stay untouched.
- **Hierarchy**: `links.parent` is a scalar local id, an unquoted TFS id, or `null`. A value sets or reparents the hierarchy link; `null` detaches the current parent. Parents are always created before children, and forward local references use a dependency-first plan.
- **Other links**: `links.related`, `links.predecessor`, and full relation names accept a scalar or list of local ids, integer ids, or `{ target, comment }`. They append by default; declare `reconcile.links.<type>: replace` to make one link type exact.
- **No deletions**: items removed from YAML are never deleted in TFS. A `reconcile: replace` collection policy removes stale tags or links from a managed field/type only.
- **Write-back**: root `writeBack: true` or `--write-back` replaces created local `id` values with their assigned integers in place, preserving comments, blank lines, quoting, key order, and `\r\n` / `\n`. It also rewrites local references inside `links:` and swaps the manifest atomically through a same-directory temp file. It runs whenever at least one item was created, even if sibling branches fail. `--no-write-back` disables it for one run.
- **`apply --dry-run`**: validates connection settings without HTTP when a URL is configured; an invalid URL (including `https://dev.azure.com/{org}/{project}`), unsupported auth mode, or `pat` without `TFS_PAT` exits `2`. With no URL the plan is rendered purely offline. Add `--dry-run --online` to query the live TFS state read-only and report the real `CREATE` / `UPDATE` / `UNCHANGED` / `ERROR` diff instead of the declared plan. Items display local ids for `CREATE` and `#1234` for `UPDATE`, with `PARENT` and per-type `LINK` policy lines.

## Manifest overview

> **IDE autocomplete:** add `# yaml-language-server: $schema=https://raw.githubusercontent.com/fasterfish/TfsSync/main/schemas/manifest.schema.json` as line 1 of a manifest, and point preset files at `https://raw.githubusercontent.com/fasterfish/TfsSync/main/schemas/preset.schema.json`. VS Code and other YAML Language Server clients then offer key completion, hover descriptions, and inline errors for unknown keys such as `tfs.pat`. Every example already carries the hint.

Runnable examples:

| Approach | Manifest | Demonstrates |
| --- | --- | --- |
| 01 — Preset composition | [examples/01-presets-composition/manifest.yaml](examples/01-presets-composition/manifest.yaml) | Presets in separate files under [`presets/`](examples/01-presets-composition/presets); every item declares `presets`; no `defaults`. |
| 02 — All-in-one defaults | [examples/02-defaults-all-in-one/manifest.yaml](examples/02-defaults-all-in-one/manifest.yaml) | A single manifest with `tfs:` (on-prem NTLM) and a preset-shaped `defaults`; no preset files. |
| 03 — Presets + defaults | [examples/03-presets-and-defaults/manifest.yaml](examples/03-presets-and-defaults/manifest.yaml) | External multi-document presets combined with `defaults` overrides and per-item `presets`. |
| 04 — Inline presets | [examples/04-inline-presets-all-in-one/manifest.yaml](examples/04-inline-presets-all-in-one/manifest.yaml) | `inlinePresets` plus `defaults`, fully self-contained in one manifest. |
| 05 — Pulled subtree (Markdown) | [examples/05-pulled-subtree-markdown/manifest.yaml](examples/05-pulled-subtree-markdown/manifest.yaml) | A real `tfssync pull 4240 --markdown` export: Markdown descriptions, `defaults.fields` deduplication, and parent/related links. |
| 06 — Attachments & local images | [examples/06-attachments-and-images/manifest.yaml](examples/06-attachments-and-images/manifest.yaml) | Shared `defaults.attachments` inheritance, an object-form attachment, and a local Markdown image rewritten on live `apply`. |
| 07 — Variables & reusable templates | [examples/07-vars-and-template/manifest.yaml](examples/07-vars-and-template/manifest.yaml) | `vars:` defaults with `--var` overrides, `{{name}}` placeholders with `\{{` escaping, and a parent/child tree for `--only` / `--with-children`. |

Each example validates and plans offline with the same commands as the [Quick start](#quick-start). The `version: "1"` manifest shape:

```yaml
version: "1"                        # other values emit TFSSYNC2000
writeBack: true
tfs: {url: "https://tfs.local/tfs/DefaultCollection/", auth: ntlm, apiVersion: "6.0", project: TfsSyncSandbox}
defaults:                           # a WorkItemTemplate without `name` or `id`
  type: Task
  htmlProfile: inline-styled
  fieldAliases: {area: System.AreaPath, priority: Microsoft.VSTS.Common.Priority}
  linkAliases: {blocks: System.LinkTypes.Dependency-Forward}
  fields: {area: TfsSyncSandbox, System.Tags: "sprint-42; onprem"}
  reconcile: {fields: {System.Tags: replace}}
items:
  - id: feat-yaml-sync              # local string -> CREATE and targetable
    type: Feature
    title: "YAML-based Work Item Sync"
    description: |                  # or descriptionFile: ./docs/api.md
      ## Goal
      Automate work item decomposition for TFS / Azure DevOps via YAML presets.
    fields:
      System.Tags: [architecture]
  - id: task-preset-engine
    title: "Implement cascading YAML preset resolver"
    links:
      parent: feat-yaml-sync        # scalar local id
      blocks: 4321                  # unquoted integer -> existing TFS work item id
  - id: 4242                        # unquoted integer -> UPDATE
    title: "Follow up on an existing work item"
    links:
      parent: 1234
    fields:
      System.ValueArea: Business
```

`presets` accepts a list (`presets: [base, aliases]`) or a single string (`presets: base`); `inlinePresets` is covered in [Presets](#presets). Legacy v0.7 properties (`key`, top-level `parent` / `parentId`, `tags`, `assignedTo`, `areaPath`, `iterationPath`, `state`, `relations`, `descriptionMarkdown`, per-item `inline`) are rejected with `TFSSYNC1001`.

## Work item fields

Only pipeline-relevant properties stay at the top level; everything else is a field.

| Property | TFS mapping | Notes |
| --- | --- | --- |
| `id` | Work item id | Unquoted positive integer updates; a non-numeric string creates and is targetable; omitted/null creates anonymously. |
| `type` | Work item type | Required on create unless presets or `defaults.type` supply it. |
| `title` | `System.Title` | Required on create. |
| `description` / `descriptionFile` | `System.Description` | Inline Markdown or a manifest-relative file; mutually exclusive. |
| `htmlProfile` | Shapes `System.Description` | `plain`, `default`, or `inline-styled`. |
| `attachments` | `AttachedFile` relations | List of manifest-relative paths or `{ path, name, comment }`; inherited across presets and `defaults`. See [Attachments & local Markdown images](#attachments--local-markdown-images). |
| `presets` | — | Merge-time only; inherited from `defaults` when omitted. |
| `links` | Relation reference names | `parent` is scalar; other types take a scalar/list. See [Work item links](#work-item-links--linkaliases). |
| `fields` | Any writable TFS field | Reference name or alias → scalar; `System.Tags` also accepts a list or `;`-delimited string. |
| `inherit` | — | Local composition: `extend` (default) or `override` for collection fields/link types. |
| `reconcile` | — | Server reconciliation: `append` (default) or `replace` for collection fields/link types. |

### Arbitrary & custom fields (`fields:`)

Any writable TFS field — standard (`System.AreaPath`, `System.IterationPath`, `System.AssignedTo`, `System.State`, `Microsoft.VSTS.Scheduling.OriginalEstimate`, …) or organization-specific (`Custom.*`, `MyOrg.*`) — goes directly into `fields:` under its exact TFS reference name with a scalar value (string, number, or boolean):

```yaml
defaults:
  fieldAliases:
    priority: Microsoft.VSTS.Common.Priority

items:
  - id: task-api
    type: Task
    title: "Implement the REST client"
    fields:
      System.Tags: [backend]
      priority: 1                                          # alias -> Microsoft.VSTS.Common.Priority
      System.AreaPath: 'MyProject\Server'
      System.IterationPath: 'MyProject\Sprint 42'
      System.AssignedTo: 'DOMAIN\alice'                    # e-mail/UPN on Cloud
      System.State: Active
      Microsoft.VSTS.Scheduling.OriginalEstimate: 8        # number
      Custom.ReleaseTrain: "2026.1"                        # organization-specific
      Custom.IsBreaking: true                              # boolean
```

`System.Tags` (or the shorter `Tags` alias) accepts a YAML list or a semicolon-delimited string and is normalized to a case-insensitive set. Its `inherit` policy controls local composition; its `reconcile` policy controls server synchronization.

**Reserved fields.** `System.Title` and `System.Description` conflict with the top-level `title` and `description` / `descriptionFile` properties and fail with `TFSSYNC1017` when both spellings are declared. `System.Tags` is not reserved; declare it in `fields:`.

> **Discover names:** run `tfssync inspect <existing-id>` on any existing work item to print the exact TFS field reference names and relation type names for your server and process template.

**`fieldAliases` (optional).** A readability shortcut declared in `defaults`, a preset, or an individual item; the closest declaration wins (`item > preset > defaults`). Full reference names always work without an alias; aliases are expanded before field layers merge, so both spellings target the same field. An alias cannot target a reserved field (`TFSSYNC1015`), and one `fields:` block cannot declare both an alias and its target (`TFSSYNC1016`).

## Attachments & local Markdown images

Declare files beside the manifest and let `tfssync` upload them:

```yaml
defaults:
  attachments:
    - ./assets/release-checklist.txt          # scalar path, inherited by every item
items:
  - id: feat-attachments
    type: Feature
    title: "Attachments and local images"
    description: |
      ![Architecture](./assets/diagram.png)   # local Markdown image
    attachments:
      - path: ./assets/diagram.png
        name: architecture-diagram.png        # optional name shown in TFS
        comment: "High-level architecture"    # optional comment
```

Every path is relative to the manifest directory and sandboxed there: missing or unreadable files fail offline with `TFSSYNC1027`, and blank, absolute, `file:`-URI, or directory-escaping paths fail with `TFSSYNC1028`. The sandbox also resolves symbolic links and NTFS junctions across every path segment, so a link whose real target escapes the manifest directory is rejected with `TFSSYNC1028`. `validate`, `render-html`, and `apply --dry-run` check them with no network access. On live `apply`, each unique file is uploaded once per run via `POST {project}/_apis/wit/attachments` with `application/octet-stream`, deduplicated by SHA-256, and linked as an `AttachedFile` relation; local `<img src>` values in `description` and `descriptionFile` are rewritten to the returned attachment URLs. Re-runs match existing `AttachedFile` relations by `name` and `comment`, so unchanged declared attachments stay idempotent. See [example 06](examples/06-attachments-and-images/manifest.yaml).

Inline Markdown images upload under content-addressed file names (`<name>.<sha256-8>.<ext>`, for example `diagram.9f2c41ab.png`), so re-applying an unchanged image reuses the attachment URL already present in `System.Description` and reports `UNCHANGED` with zero re-uploads, while an edited image gets a new name and re-uploads automatically. Declarative `attachments:` keep their clean `name` unchanged.

TFS / Azure DevOps serves `.svg` attachments with `application/octet-stream` and `X-Content-Type-Options: nosniff`, so browsers block `.svg` inside `<img>`; use `.png`, `.jpg`, or `.gif` for inline images (`.svg` still works as a downloadable `attachments:` file).

## Manifest variables & reusable templates

Declare reuse points once and override them per run:

```yaml
version: "1"
writeBack: false
vars:
  project: TfsSyncSandbox
  sprint: Sprint 42
  owner: Marat
tfs:
  project: "{{project}}"
defaults:
  fields:
    System.AssignedTo: "{{owner}}"
    System.Tags: ["{{sprint}}", "owner-{{owner}}"]
items:
  - id: release-epic
    type: Epic
    title: "{{sprint}} release epic"
    description: |
      Release owner: {{owner}}.
      The escape \{{sprint}} stays literal; {{sprint}} becomes a value.
  - id: release-qa
    type: Task
    title: "QA sign-off for {{sprint}}"
    links:
      parent: release-epic
```

`vars:` supplies string defaults; repeatable `--var KEY=VALUE` overrides them on `validate`, `apply`, and `render-html` (the last repeated key wins, and a value may contain `=` or be empty). Interpolation runs before validation and planning, in one pass: `{{name}}` names match `[A-Za-z_][A-Za-z0-9_-]*`, inserted values are never rescanned, and `\{{` emits a literal `{{`. Placeholders are expanded in `tfs.*`, item `type` / `title` / `description` / `descriptionFile`, `fields`, link comments, attachments, and preset bodies. An undeclared variable fails with `TFSSYNC1029`; a malformed name, `vars` value, placeholder, or `--var` assignment fails with `TFSSYNC1030`. A backslash directly before `{{` starts an escape, so keep Windows path separators in their own variable (example 07 uses `pathSeparator`).

`tfssync pull <id> --as-template` turns an existing tree into the same reusable shape: numeric ids become deterministic local string ids, `links.parent` and inter-item links are rewritten to those ids, external numeric targets stay numeric, and `writeBack: false` is emitted so applying the template never rewrites it. See [example 07](examples/07-vars-and-template/manifest.yaml).

## Rich online diffs & selective apply

`tfssync apply <manifest> --dry-run --online` is read-only and shows what actually differs, field by field:

```text
$ tfssync apply examples/05-pulled-subtree-markdown/manifest.yaml --dry-run --online
Online dry run
├── UPDATE #4240 YAML-based Work Item Sync
│   └── FIELD System.State: Active -> Closed
├── UPDATE #4241 Implement cascading YAML preset resolver
│   ├── FIELD Microsoft.VSTS.Scheduling.RemainingWork: 6 -> 8
│   └── + Related -> #4242
└── UPDATE #4242 Batch work items through workitemsbatch
    └── PARENT #4260 -> #4240
0 create(s), 3 update(s), 0 unchanged, 0 error(s).
Online dry run — read current TFS state; no changes were written.
```

Previews collapse whitespace and truncate at 60 characters; `System.Description` previews strip HTML and show `(HTML changed)` for markup-only edits. `--json` keeps `changedFields` and adds untruncated `fieldChanges` (`field`, `currentValue`, `desiredValue`) beside it.

Restrict any mode — plain `--dry-run`, `--dry-run --online`, or live `apply` — with `--only`:

```bash
tfssync apply examples/07-vars-and-template/manifest.yaml --dry-run --only release-epic --with-children
tfssync apply examples/07-vars-and-template/manifest.yaml --only release-qa,release-deploy
```

`--only` accepts comma-separated or repeated local ids and numeric TFS ids (`4242` or `#4242`); `--with-children` adds in-manifest descendants of the selected items. Unknown or blank selectors, and selections that omit an uncreated local `CREATE` parent or link dependency, exit `2` before any HTTP request. Existing numeric `UPDATE` targets need not be selected.

## Merge precedence

`defaults` is preset-shaped and merges lowest priority first:

1. **Item omits `presets`**: `defaults.presets` (and parents) → `defaults` → `item`.
2. **Item declares `presets`**: `defaults` → `item.presets` (and parents) → `item`.

Later presets in a chain win, and a preset wins over its parents. Alias maps merge case-insensitively (`defaults` over preset aliases; built-in link aliases are lowest), `fields` compare case-insensitively after alias expansion, and collection values combine according to the declaring node's `inherit` policy (`extend` unions case-insensitively; `override` replaces and `[]` clears).

`defaults.type` follows the same layers: an item omitting `presets` resolves `item.type` → `defaults.type` → `defaults.presets` type; an item declaring `presets` resolves `item.type` → `item.presets` type → `defaults.type`.

## Presets

Configure `presetsPaths` to point at preset directories; each directory's top level is indexed for `*.yaml` / `*.yml`, but only files that declare a referenced preset (and its transitive parents) are loaded and validated. Without `presetsPaths`, no directory is scanned, so every named preset must come from `inlinePresets`. Manifests stay single-document, but a preset file may hold several `---`-separated documents, each becoming a preset named by its `name:` (see [`presets/team.yaml`](examples/03-presets-and-defaults/presets/team.yaml)). `presets:` accepts one name or a list and is recursive; `a -> b -> a` fails with `TFSSYNC1007`. `inlinePresets` embeds the same preset bodies in the manifest, and `defaults` is a preset-shaped body without `name:`. Presets have no `id`, and per-item `inline:` was removed; use `inlinePresets` and `presets:` instead. Inheritance follows [Merge precedence](#merge-precedence); the [examples table](#manifest-overview) has a runnable version of each approach.

## Work item links & `linkAliases`

`links` is a dictionary keyed by built-in alias (`parent`, `predecessor`, `successor`, `related`, `child`, `duplicate`, `duplicateOf`, `testedBy`, `tests`), your own `linkAliases` in `defaults`, presets, or items, or any full dotted TFS relation reference name (`Custom.Link.Reviewed` needs no alias). `linkAliases` follow the same `item > preset > defaults` precedence as `fieldAliases`; discover exact names with `tfssync inspect <existing-id>`.

```yaml
items:
  - id: task-api
    links:
      parent: feat-api             # scalar local id; also int or null
      related: task-db             # local id
      testedBy: [task-tests, 4321] # list; unquoted integer is a TFS id
      predecessor:
        target: task-db
        comment: "Depends on the schema"
      Custom.Link.Reviewed: 1234   # full dotted name
```

**`int` vs local id:** an unquoted integer (`4321`) is an **external TFS id**; a non-numeric string such as `task-db` is a **local id**. `validate` and `apply --dry-run` stay offline and only check that numeric ids are positive and local ids exist. A live `apply` verifies each external id exists in TFS (cached per run) before linking.

`links.parent` is scalar: a value sets or reparents the hierarchy link, and `null` detaches it. Other link types are only added by default; declare `reconcile.links.<type>: replace` to remove stale targets of that type.

## Collection policies: `inherit` & `reconcile`

Both mirror the `fields` / `links` shape and apply only to collections: `System.Tags` and multi-target link types. `links.default` is the fallback for every link type. Declaring a policy for a scalar field or `links.parent` fails with `TFSSYNC1026`.

**`inherit`** (default `extend`) governs local composition. It binds to the declaring node: a child item or derived preset inherits values, not the policy, unless the policy is repeated or declared in `defaults`. `override` replaces inherited values; an explicit `[]` clears them.

**`reconcile`** (default `append`) governs server synchronization of a managed collection:

| Value after preset resolution | `append` (default) | `replace` |
| --- | --- | --- |
| value/field absent | unmanaged: no server change | unmanaged: no server change |
| `[]` | no-op (`UNCHANGED`) | remove every current value of that field/link type |
| `[a, b]` | add missing values only; `UNCHANGED` when desired ⊆ current | exact 1:1 within that field/link type; `UNCHANGED` when equal |

`reconcile: replace` is destructive for links and tags; use it only when the manifest owns the complete collection. Omitted collections stay unmanaged.

## HTML profiles

| Profile | Behaviour |
| --- | --- |
| `plain` | Sanitized Markdown HTML with no wrapper or inline styles. |
| `default` | Sanitized HTML wrapped in `<div class="tfs-description-content">`. |
| `inline-styled` | Wrapped HTML plus inline styles for tables, code, and blockquotes so formatting survives the TFS Web UI without admin CSS. |

Markdown uses Markdig (`UseAdvancedExtensions()`): CommonMark plus GFM tables, task lists, fenced code, and blockquotes. `HtmlTransformer` strips `<script>`, `<style>`, `<iframe>`, `<object>`, and `<embed>` elements, event-handler (`on*`) attributes, and scriptable URL schemes (`javascript:`, `vbscript:`, `data:text/html`), including nested or slash-separated forms such as `<img/onerror=...>`; replays reach a fixed point, so nested unsafe elements cannot survive, and plain text and code blocks are left untouched. Local Markdown images are validated offline and uploaded as TFS attachments on live `apply`; see [Attachments & local Markdown images](#attachments--local-markdown-images).

## Validation

Validation codes are stable: `TFSSYNC1xxx` errors block `apply`, `TFSSYNC2xxx` are warnings. See [docs/validation-codes.md](docs/validation-codes.md) for every code and its resolution hint.

## Versioning & stability

`0.x` releases follow SemVer on the path to `v1.0.0`. Starting with `v1.0.0`, SemVer guarantees stability of CLI commands and flags, exit codes (`0` / `1` / `2`), `version: "1"` manifests, and additive-only `--json` output; `TfsSync.Core` internals are not published as a stable NuGet SDK.

## Development

Requires the .NET 10 SDK (`10.0.1xx`, pinned by `global.json`):

```bash
dotnet format TfsSync.slnx --verify-no-changes
dotnet build TfsSync.slnx -c Release
dotnet test --solution TfsSync.slnx -c Release --filter "Category!=Integration"
```

Tests: **unit + architecture** (`TfsSync.Core.Tests`, `TfsSync.Architecture.Tests`, offline); **CLI contracts** (`TfsSync.Cli.Tests`, offline); **live E2E** (`TfsSync.Integration.Tests`, `Category=Integration`, skipped without `TFS_INTEGRATION_*`). ADRs live in `docs/adr/`.

[MIT](LICENSE) · [Contributing](CONTRIBUTING.md) · [Security](SECURITY.md) · [Code of Conduct](CODE_OF_CONDUCT.md) · [Changelog](CHANGELOG.md)
