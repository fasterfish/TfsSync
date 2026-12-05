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
- **Arbitrary links**: `links:` adds relation links such as `related`, `predecessor`, or
  `testedBy` (see [Work item links](#work-item-links--linkaliases)). Existing relations are never
  duplicated or removed; `parent` relationships must use `parent` / `parentId`.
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
| `apply <manifest> [--project <name>] [--dry-run] [--write-back\|--no-write-back] [--json]` | Plans or executes creates, updates, parent links, and declared `links`. |
| `inspect <id>` | Fetches one work item by its collection-wide id and prints fields and relations. |

`apply` connection options are `--url <URL>`, `--auth <none|pat|ntlm>`, and
`--api-version <VERSION>`; `inspect` accepts the same connection options but no `--project`.

- `--dry-run` prints the plan without creating or updating anything.
- `--json` writes one JSON object instead of Spectre.Console tables.
- `--write-back` / `--no-write-back` override `defaults.writeBack`; passing both exits with `2`.
- `-v` / `--verbose` writes `[cli]`, `[sync]`, and `[http]` diagnostics to `stderr`, leaving
  stdout clean for tables, HTML, and `--json`.

Exit codes: `0` success, `1` runtime failure (TFS/HTTP error, failed branch, cancellation), `2`
invalid input, manifest, or configuration.

### Example output

```text
$ tfssync apply examples/manifest.yaml --dry-run
Sync plan
├── CREATE feat-yaml-sync YAML-based Work Item Sync
│   ├── CREATE task-preset-engine Implement cascading YAML preset resolver LINK -> feat-yaml-sync LINK Dependency-Forward -> #4321
│   └── CREATE task-tfs-client Implement Server/Cloud compatible REST client LINK -> feat-yaml-sync LINK Related -> task-preset-engine
└── UPDATE task-existing-follow-up Follow up on an existing work item LINK -> #1234
3 create(s), 1 update(s), 5 link(s).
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

```text
$ tfssync apply examples/manifest.yaml --dry-run --verbose
[cli] apply: loading manifest 'examples/manifest.yaml'
[cli] apply: plan contains 4 work item(s)
[cli] apply: dry run, no TFS requests will be sent
Sync plan
...
```

A live `apply` prints a summary table (`CREATED`, `UPDATED`, `UNCHANGED`, `SKIPPED`, `FAILED`) with
assigned ids; the `Details` column summarizes the created type/revision, changed field names, or
parent link. With `--json` it prints:

```json
{
  "dryRun": false,
  "writeBackApplied": true,
  "createdCount": 1,
  "updatedCount": 0,
  "unchangedCount": 0,
  "skippedCount": 0,
  "failedCount": 0,
  "items": [{ "key": "task-api", "outcome": "created", "id": 501, "message": "Task (rev 1)" }]
}
```

## Manifest & presets

Runnable examples:

- [examples/manifest.yaml](examples/manifest.yaml) — items, `parent`, `parentId`, item-level
  `htmlProfile`, `defaults.presets`, `defaults.writeBack`, manifest-level `fieldAliases`,
  `linkAliases`, and `links` that target both a manifest key and an external integer id.
- [examples/presets/base.yaml](examples/presets/base.yaml) — multi-document (`---`) preset file
  declaring the `aliases` and `base` presets.
- [examples/presets/backend-task.yaml](examples/presets/backend-task.yaml) —
  `presets: [base, aliases]` and Task defaults.
- [examples/onprem-ntlm-manifest.yaml](examples/onprem-ntlm-manifest.yaml) —
  `defaults.url` / `defaults.auth: ntlm` / `defaults.apiVersion` / `defaults.type`.

```yaml
version: "1"                 # expected schema version (other values emit TFSSYNC2000)
presetsPaths:                # non-recursive *.yaml / *.yml directories, relative to this file
  - ./presets
defaults:                    # manifest-wide fallbacks
  project: TfsSyncSandbox   # overridden by --project or TFS_PROJECT
  htmlProfile: inline-styled # plain | default | inline-styled
  presets: [backend-task]    # items that omit `presets` inherit this list
  writeBack: false           # insert created ids into this file after a live apply
fieldAliases:                # readable names -> TFS field reference names
  valueArea: System.ValueArea
linkAliases:                 # readable names -> TFS relation reference names
  blocks: System.LinkTypes.Dependency-Forward
items:                       # flat list; order is topologically sorted by parent
  - key: feat-yaml-sync      # required, unique, case-insensitive
    presets: [base, aliases] # overrides defaults.presets
    type: Feature            # required on create unless presets or defaults.type supply it
    title: "YAML-based Work Item Sync" # required on create
    descriptionMarkdown: |   # or descriptionFile: ./docs/api.md (mutually exclusive)
      ## Goal
      Automate work item decomposition for TFS / Azure DevOps via YAML presets.
    tags: [automation]
  - key: task-preset-engine
    parent: feat-yaml-sync   # link to another item in this manifest
    title: "Implement cascading YAML preset resolver" # type falls back to defaults.type
    descriptionMarkdown: |
      Support multi-level `presets`, cycle detection, and deterministic field merges.
    links:
      blocks: 4321           # unquoted integer -> existing TFS work item id
  - key: task-tfs-client
    parent: feat-yaml-sync
    htmlProfile: plain       # this item overrides preset/default HTML profile
    title: "Implement Server/Cloud compatible REST client"
    links:
      related: task-preset-engine # string -> key in this manifest
    fields:
      priority: 1            # preset alias -> Microsoft.VSTS.Common.Priority
  - key: task-existing-follow-up
    id: 4242                 # update existing item #4242 instead of creating
    parentId: 1234           # link to existing item #1234; not with `parent`
    presets: [base]
    type: Task
    title: "Follow up on an existing work item"
    fields:
      valueArea: Business    # alias -> System.ValueArea
```

`presets` accepts a list (`presets: [base, aliases]`) or a single string shorthand
(`presets: base`). An item's `presets` replaces, rather than merges with, `defaults.presets`.
Work item type resolution is `item.type` → preset `type` → `defaults.type`.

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

Aliases are inherited case-insensitively through `presets`; manifest aliases override preset
aliases. Alias keys inside `fields:` are expanded to their target reference names before field
layers merge, so `priority` and `Microsoft.VSTS.Common.Priority` target the same field. Aliases
cannot target `System.Title`, `System.Description`, or `System.Tags`; declaring either a reserved
field or both an alias and its target in one `fields:` block fails validation.

### Presets

Each directory in `presetsPaths` is scanned at its top level. A preset file may hold several
documents separated by `---`; every document with a `name:` becomes a preset. Manifests stay
single-document. `presets` accepts one name or a list; later entries override earlier ones, and a
preset's own values override the presets it lists. [examples/presets/base.yaml](examples/presets/base.yaml)
declares two presets in one file:

```yaml
name: aliases
fieldAliases:
  area: System.AreaPath
  iteration: System.IterationPath
  priority: Microsoft.VSTS.Common.Priority
  storyPoints: Microsoft.VSTS.Scheduling.StoryPoints

---
name: base
presets: [aliases]
htmlProfile: inline-styled
fields:
  area: TfsSyncSandbox
  iteration: TfsSyncSandbox
tags:
  - tfssync
```

[examples/presets/backend-task.yaml](examples/presets/backend-task.yaml) chains presets and adds
Task defaults:

```yaml
name: backend-task
presets: [base, aliases]
type: Task
fields:
  priority: 2
  storyPoints: 3
tags:
  - backend
  - dotnet
```

An item that omits `presets` inherits the whole `defaults.presets` list; declaring item `presets`
replaces that list. `defaults.type` is the final fallback when neither the item nor its presets
declare a type. [examples/manifest.yaml](examples/manifest.yaml) uses both, and
[examples/onprem-ntlm-manifest.yaml](examples/onprem-ntlm-manifest.yaml) relies on
`defaults.type`:

```yaml
version: "1"
defaults:
  url: "https://tfs.company.local/tfs/DefaultCollection/"
  auth: ntlm
  apiVersion: "5.1"
  project: MyProject
  type: Task
  writeBack: false
items:
  - key: onprem-onboarding
    title: "Verify on-premises TFS connectivity"
    descriptionMarkdown: |
      Run `tfssync apply examples/onprem-ntlm-manifest.yaml --dry-run` before
      sending any requests to the server.
    tags:
      - onprem
```

Merge precedence:

- **Scalars** (`type`, `htmlProfile`): later presets win over earlier ones, a preset wins over its
  parents, item `type` wins over preset `type` and `defaults.type`, and item `htmlProfile` wins
  over preset and `defaults.htmlProfile`.
- **`fields`**: compared case-insensitively after alias expansion; later presets, child presets,
  and item fields override earlier layers.
- **`tags`**: combined across parent presets, child presets, and item, deduplicated
  case-insensitively while preserving first-seen casing.

### Work item links & `linkAliases`

Declare arbitrary relation links with `links:`; values accept one scalar or a list. Link keys are
built-in aliases, custom aliases, or full dotted TFS relation reference names:

| Alias | TFS relation reference name |
| --- | --- |
| `predecessor` | `System.LinkTypes.Dependency-Reverse` |
| `successor` | `System.LinkTypes.Dependency-Forward` |
| `related` | `System.LinkTypes.Related` |
| `child` | `System.LinkTypes.Hierarchy-Forward` |
| `duplicate` | `System.LinkTypes.Duplicate-Forward` |
| `duplicateOf` | `System.LinkTypes.Duplicate-Reverse` |
| `testedBy` | `Microsoft.VSTS.Common.TestedBy-Forward` |
| `tests` | `Microsoft.VSTS.Common.TestedBy-Reverse` |

Add your own names with `linkAliases` at the manifest root or in any preset; item links inherit them
with the same precedence as `fieldAliases` (manifest aliases override preset aliases, both override
the built-ins). Any key containing a dot is used directly as the relation reference name:

```yaml
linkAliases:
  blocks: System.LinkTypes.Dependency-Forward

items:
  - key: task-api
    type: Task
    title: "Implement the REST client"
    links:
      blocks: 4321              # external work item id
      related: task-db          # key of another item in this manifest
      testedBy: [task-tests]    # list form
      Custom.Link.Reviewed: 1234 # full dotted reference name
```

**`int` vs `key` rule:** an unquoted YAML integer (`4321`) is an **external TFS work item id**;
a string such as `task-db`, and even a quoted `"1234"`, is a **manifest item key**. `validate` and
`apply --dry-run` stay fully offline and only check that numeric ids are positive. A live `apply`
verifies each external integer id exists in TFS (cached per run) before sending the relation link.

`parent` / `System.LinkTypes.Hierarchy-Reverse` is reserved: declare hierarchy with `parent` or
`parentId`, never in `links`. Existing links are never duplicated or removed; `apply` only adds
missing relations. See [examples/manifest.yaml](examples/manifest.yaml) for a runnable
`linkAliases` + `links` example.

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
