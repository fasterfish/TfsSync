# TfsSync

`tfssync` creates and updates work items in **self-hosted TFS / Azure DevOps Server** and **Azure
DevOps Services (Cloud)** from a single flat YAML manifest. Work items can inherit reusable
cascading presets, use readable field aliases, and carry Markdown descriptions rendered to
canonical TFS HTML.

- **Offline-first**: `validate`, `render-html`, and `apply --dry-run` never need a server.
- **Parent-first and branch-isolated**: parents are created before children, and a failing branch
  never aborts independent branches.
- **Server + Cloud**: one REST client for both URL shapes, PAT or NTLM authentication.

## Quick start

1. Download the latest single-file binary from
   [GitHub Releases](https://github.com/fasterfish/TfsSync/releases):
   `tfssync-v<version>-win-x64.zip`, `tfssync-v<version>-linux-x64.tar.gz`, or
   `tfssync-v<version>-osx-arm64.tar.gz`. Extract `tfssync.exe` / `tfssync`; no .NET runtime or
   container is required.
2. Validate and preview the bundled example completely offline:

```bash
tfssync validate examples/manifest.yaml
tfssync apply examples/manifest.yaml --dry-run
```

To build from source instead, see [Development](#development).

## Lifecycle & safety

`tfssync` keeps no local state. It reads YAML, sends REST requests, and exits.

- **No `id` → `CREATE`**: every apply creates a new work item unless `id` is present. Use
  `defaults.writeBack: true` or `--write-back` to let `tfssync` insert created ids into the
  manifest automatically (see below).
- **`id` → `UPDATE`**: sends a JSON Patch using upsert (`add`) semantics. Omitted fields and an
  omitted description are left untouched on the server. **Tags caveat**: TFS stores
  `System.Tags` as one string, so specifying `tags` on an update replaces the item's existing
  tags.
- **Parents**: `parent: key` links to another item in the same manifest; `parentId: 1234` links to
  an existing work item. `System.LinkTypes.Hierarchy-Reverse` is added only when the relationship
  is missing. Existing relations are never removed.
- **No deletions**: `tfssync` never deletes work items, even when they disappear from YAML.
- **Write-back**: `defaults.writeBack: true` (or `--write-back`) rewrites only the manifest text
  around matching `key:` lines. Comments, blank lines, quoting, key order, and `\r\n` / `\n` line
  endings are preserved. `--no-write-back` disables it for one run. Write-back happens after a
  live apply whenever at least one item was created, even if sibling branches failed or were
  skipped.
- **`apply --dry-run`**: if a server URL is configured anywhere (`--url`, `TFS_URL`, or
  `defaults.url`), connection settings are validated without sending HTTP requests; an invalid
  URL, `https://dev.azure.com/{org}/{project}`, unsupported auth mode, or `pat` without
  `TFS_PAT` exits with code `2`. With no URL configured, the plan is rendered purely offline.

### Typical workflow

1. Edit a manifest and presets, then run `tfssync validate manifest.yaml`.
2. Preview with `tfssync apply manifest.yaml --dry-run`.
3. Apply with `tfssync apply manifest.yaml`.
4. Commit the manifest; created ids are present when write-back was enabled.

## Configuration

Settings resolve in this order: **CLI flags → environment → manifest `defaults` → built-in
defaults**.

| Variable | Purpose | Default |
| --- | --- | --- |
| `TFS_URL` | Collection/organization root **without** project (`--url` overrides) | `defaults.url` |
| `TFS_PROJECT` | Target project (`--project` overrides) | `defaults.project` |
| `TFS_PAT` | Personal Access Token for `pat` auth (**Work Items: Read, write, & manage**) | — |
| `TFS_AUTH` | `none`, `pat`, or `ntlm` (`--auth` overrides) | `defaults.auth`; otherwise `pat` when `TFS_PAT` is set, else `none` |
| `TFS_API_VERSION` | `api-version` query value (`6.0` for Server 2020+/Cloud, `5.0`/`5.1` for TFS 2018/2019) | `defaults.apiVersion`; otherwise `6.0` |

Point the URL at the collection/organization root (`https://tfs.local/tfs/DefaultCollection/` or
`https://dev.azure.com/my-org/`) and pass the project separately. PATs are never written to logs,
URLs, or exception messages.

**PowerShell (on-prem TFS with Windows NTLM):**

```powershell
$env:TFS_URL = "https://tfs.local/tfs/DefaultCollection/"
$env:TFS_PROJECT = "MyProject"
tfssync apply examples/manifest.yaml --auth ntlm
```

**Bash (Cloud or on-prem with PAT):**

```bash
export TFS_URL="https://dev.azure.com/my-org/"
export TFS_PAT="<token>"
tfssync apply examples/manifest.yaml --project MyProject
```

## CLI reference

| Command | Description |
| --- | --- |
| `validate <manifest>` | Loads the manifest, resolves presets, and reports issues offline. |
| `render-html <path> [--profile <plain\|default\|inline-styled>]` | Renders a Markdown file or every manifest description to TFS HTML on `stdout`. |
| `apply <manifest> [--project <name>] [--dry-run] [--write-back\|--no-write-back] [--json]` | Plans or executes creates, updates, and parent links. |
| `inspect <id>` | Fetches one work item by its collection-wide id and prints fields and relations. |

`apply` connection options are `--url <URL>`, `--auth <none|pat|ntlm>`, and
`--api-version <VERSION>`; `inspect` accepts the same connection options but no `--project`.

- `--dry-run` prints the plan without creating or updating anything.
- `--json` writes one JSON object instead of Spectre.Console tables.
- `--write-back` / `--no-write-back` override `defaults.writeBack`; passing both exits with `2`.

Exit codes: `0` success, `1` runtime failure (TFS/HTTP error, failed branch, cancellation), `2`
invalid input, manifest, or configuration.

### Example output

```text
$ tfssync apply examples/manifest.yaml --dry-run
Sync plan
├── CREATE feat-yaml-sync YAML-based Work Item Sync
│   ├── CREATE task-preset-engine Implement cascading YAML preset resolver LINK -> feat-yaml-sync
│   └── CREATE task-tfs-client Implement Server/Cloud compatible REST client LINK -> feat-yaml-sync
└── UPDATE task-existing-follow-up Follow up on an existing work item LINK -> #1234
3 create(s), 1 update(s), 3 parent link(s).
Dry run — no TFS requests were sent.
```

```text
$ tfssync inspect 42
Work item #42 rev 7
┌──────────────────────────────┬───────────────────────┐
│ Field                        │ Value                 │
├──────────────────────────────┼───────────────────────┤
│ System.State                 │ Active                │
│ System.Title                 │ Login page crashes    │
│ System.WorkItemType          │ Bug                   │
└──────────────────────────────┴───────────────────────┘
┌────────────────────────────────────┬──────────────────────────────────────┐
│ Relation                           │ Target                               │
├────────────────────────────────────┼──────────────────────────────────────┤
│ System.LinkTypes.Hierarchy-Reverse │ https://tfs.local/…/_apis/wit/…/31   │
└────────────────────────────────────┴──────────────────────────────────────┘
```

A live `apply` prints a summary table (`CREATED`, `UPDATED`, `UNCHANGED`, `SKIPPED`, `FAILED`) with
assigned ids. With `--json` it prints:

```json
{
  "dryRun": false,
  "writeBackApplied": true,
  "createdCount": 1,
  "updatedCount": 0,
  "unchangedCount": 0,
  "skippedCount": 0,
  "failedCount": 0,
  "items": [{ "key": "task-api", "outcome": "created", "id": 501, "message": null }]
}
```

## Manifest & presets

Runnable examples:

- [examples/manifest.yaml](examples/manifest.yaml) — items, `parent`, `parentId`, item-level
  `htmlProfile`, `defaults.writeBack`, and manifest-level `fieldAliases`.
- [examples/presets/base.yaml](examples/presets/base.yaml) — base preset with aliases and tags.
- [examples/presets/backend-task.yaml](examples/presets/backend-task.yaml) — `extends: base` and
  Task defaults.
- [examples/onprem-ntlm-manifest.yaml](examples/onprem-ntlm-manifest.yaml) —
  `defaults.url` / `defaults.auth: ntlm` / `defaults.apiVersion`.

```yaml
version: "1"                 # expected schema version (other values emit TFSSYNC2000)
presetsPaths:                # non-recursive *.yaml / *.yml directories, relative to this file
  - ./presets
defaults:                    # manifest-wide fallbacks
  project: MyProject         # overridden by --project or TFS_PROJECT
  htmlProfile: inline-styled # plain | default | inline-styled
  url: "https://dev.azure.com/my-org/" # overridden by --url or TFS_URL
  auth: pat                  # none | pat | ntlm; overridden by --auth or TFS_AUTH
  apiVersion: "6.0"          # overridden by --api-version or TFS_API_VERSION
  writeBack: true            # insert created ids into this file after a live apply
fieldAliases:                # readable names -> TFS field reference names
  priority: Microsoft.VSTS.Common.Priority
  storyPoints: Microsoft.VSTS.Scheduling.StoryPoints
items:                       # flat list; order is topologically sorted by parent
  - key: feat-sync           # required, unique, case-insensitive
    preset: base
    type: Feature            # required on create unless a preset supplies it
    title: "Declarative work items" # required on create
    descriptionMarkdown: |   # or descriptionFile: ./docs/api.md (mutually exclusive)
      ## Goal
      Sync work items from YAML.
    fields:
      priority: 2            # alias -> Microsoft.VSTS.Common.Priority
      System.ValueArea: Business
    tags: [automation]
  - key: task-api
    parent: feat-sync        # link to another item in this manifest
    preset: backend-task
    title: "Implement the REST client"
    htmlProfile: plain       # this item overrides preset/default HTML profile
    fields:
      storyPoints: 5         # alias -> Microsoft.VSTS.Scheduling.StoryPoints
  - key: task-existing
    id: 1234                 # update existing item #1234 instead of creating
    parentId: 5678           # link to existing item #5678; not with `parent`
```

### Field aliases

Define `fieldAliases` in any preset and/or at the manifest root:

```yaml
# manifest root or preset
fieldAliases:
  priority: Microsoft.VSTS.Common.Priority
  storyPoints: Microsoft.VSTS.Scheduling.StoryPoints

items:
  - key: task-api
    type: Task
    title: "Implement the REST client"
    fields:
      priority: 1              # resolves to Microsoft.VSTS.Common.Priority
      storyPoints: 5           # resolves to Microsoft.VSTS.Scheduling.StoryPoints
```

Aliases are inherited case-insensitively through `extends`; manifest aliases override preset
aliases. Alias keys inside `fields:` are expanded to their target reference names before field
layers merge, so `priority` and `Microsoft.VSTS.Common.Priority` target the same field. Aliases
cannot target `System.Title`, `System.Description`, or `System.Tags`; declaring either a reserved
field or both an alias and its target in one `fields:` block fails validation.

### Preset inheritance

Each directory in `presetsPaths` is scanned at its top level. `extends` accepts one name or a list;
later parents and the child preset override earlier parents.

[examples/presets/base.yaml](examples/presets/base.yaml):

```yaml
name: base
htmlProfile: inline-styled
fieldAliases:
  area: System.AreaPath
  iteration: System.IterationPath
fields:
  area: TfsSyncSandbox
  iteration: TfsSyncSandbox
tags: [tfssync]
```

[examples/presets/backend-task.yaml](examples/presets/backend-task.yaml):

```yaml
name: backend-task
extends: base
workItemType: Task
fieldAliases:
  priority: Microsoft.VSTS.Common.Priority
  storyPoints: Microsoft.VSTS.Scheduling.StoryPoints
fields:
  priority: 2
  storyPoints: 3
tags: [backend, dotnet]
```

Merge precedence:

- **Scalars** (`workItemType`, `htmlProfile`): child preset wins over parents; item `type` wins
  over the preset; item `htmlProfile` wins over preset and `defaults.htmlProfile`.
- **`fields`**: compared case-insensitively after alias expansion; later parents, child presets,
  and item fields override earlier layers.
- **`tags`**: combined across parent presets, child preset, and item, deduplicated
  case-insensitively while preserving first-seen casing.

### HTML profiles

| Profile | Behaviour |
| --- | --- |
| `plain` | Sanitized Markdown HTML with no wrapper or inline styles. |
| `default` | Sanitized HTML wrapped in `<div class="tfs-description-content">`. |
| `inline-styled` | Wrapped HTML plus inline styles for tables, code blocks, and blockquotes so formatting survives the TFS Web UI without admin CSS. |

Markdown uses Markdig (`UseAdvancedExtensions()`): CommonMark plus GFM tables, task lists, fenced
code, and blockquotes. `<style>`, `<script>`, and `on*` attributes are stripped. Local images are
kept as links and are not uploaded as attachments.

### Validation

Validation codes are stable: `TFSSYNC1xxx` errors block `apply`, `TFSSYNC2xxx` are warnings. See
[docs/validation-codes.md](docs/validation-codes.md) for every code and its resolution hint.

## Development

Requires the .NET 10 SDK (`10.0.1xx`, pinned by `global.json`):

```bash
git clone https://github.com/fasterfish/TfsSync.git
cd TfsSync
dotnet format TfsSync.slnx --verify-no-changes
dotnet build TfsSync.slnx -c Release
dotnet test --solution TfsSync.slnx -c Release --filter "Category!=Integration"
```

Test tiers: **unit + architecture** (`TfsSync.Core.Tests`, `TfsSync.Architecture.Tests`, offline
with a mocked `HttpMessageHandler` and NetArchTest boundaries); **CLI contracts**
(`TfsSync.Cli.Tests`, commands/exit codes/rendering, offline); **live E2E**
(`TfsSync.Integration.Tests`, tagged `Category=Integration`, skipped unless
`TFS_INTEGRATION_URL`, `TFS_INTEGRATION_PROJECT`, and `TFS_INTEGRATION_PAT` are set).

Architecture decisions live in `docs/adr/`.

[MIT](LICENSE)
