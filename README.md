# TfsSync

`tfssync` creates and updates work items in **self-hosted TFS / Azure DevOps Server** and **Azure
DevOps Services (Cloud)** from a single flat YAML manifest. Items inherit reusable cascading
presets, can use readable field aliases, and carry Markdown descriptions rendered to canonical TFS
HTML.

- **Offline-first**: `validate`, `render-html`, and `apply --dry-run` never need a server.
- **Parent-first and branch-isolated**: parents are created before children, and a failing branch
  never aborts independent branches.
- **Server + Cloud**: one REST client for both URL shapes, PAT or NTLM authentication.

## Quick start

1. Download the single-file binary for `win-x64`, `linux-x64`, or `osx-arm64` from
   [GitHub Releases](https://github.com/fasterfish/TfsSync/releases) and extract `tfssync.exe` /
   `tfssync`; no .NET runtime or container is required.
2. Validate and preview a bundled example completely offline:

```bash
tfssync validate examples/01-presets-composition/manifest.yaml
tfssync apply examples/01-presets-composition/manifest.yaml --dry-run
```

To build from source instead, see [Development](#development).

## Lifecycle & safety

`tfssync` keeps no local state. It reads YAML, sends REST requests, and exits.

- **No `id` → `CREATE`**: creates a new item unless `id` is present; root `writeBack: true` or
  `--write-back` inserts created ids back into the manifest.
- **`id` → `UPDATE`**: fetches the item, diffs fields and links client-side (including tag sets and
  numeric values), and reports `UNCHANGED` without writing when nothing differs. Other changes are
  sent as a JSON Patch with upsert (`add`) semantics; omitted fields and an omitted description
  stay untouched. **Tags caveat**: `System.Tags` is one string, so `tags` on an update replaces the
  item's existing tags.
- **Parents / links**: `parent: key` links another manifest item, `parentId: 1234` links an
  existing item, and hierarchy is added only when missing. `links:` adds relations such as
  `related`, `predecessor`, or `testedBy` (see
  [Work item links](#work-item-links--linkaliases)). `parent` relationships must use `parent` /
  `parentId`.
- **No deletions**: items removed from YAML are never deleted in TFS.
- **Write-back**: rewrites only the manifest text around matching `key:` lines, preserving
  comments, blank lines, quoting, key order, and `\r\n` / `\n`. `--no-write-back` disables it for
  one run; write-back occurs whenever at least one item was created, even if sibling branches fail.
- **`apply --dry-run`**: validates connection settings without HTTP when a URL is configured; an
  invalid URL (including `https://dev.azure.com/{org}/{project}`), unsupported auth mode, or `pat`
  without `TFS_PAT` exits `2`. With no URL the plan is rendered purely offline.

## Configuration

Settings resolve in this order: **CLI flags → environment → manifest `tfs` → built-in defaults**.

| Variable | Purpose | Default |
| --- | --- | --- |
| `TFS_URL` | Collection/organization root **without** project (`--url` overrides) | `tfs.url` |
| `TFS_PROJECT` | Target project (`--project` overrides) | `tfs.project` |
| `TFS_PAT` | Personal Access Token for `pat` auth (**Work Items: Read, write, & manage**) | — |
| `TFS_AUTH` | `none`, `pat`, or `ntlm` (`--auth` overrides) | `tfs.auth`; otherwise `pat` when `TFS_PAT` is set, else `none` |
| `TFS_API_VERSION` | `api-version` query value (`6.0` for Server 2020+/Cloud, `5.0`/`5.1` for TFS 2018/2019) | `tfs.apiVersion`; otherwise `6.0` |

Point the URL at the collection/organization root (`https://tfs.local/tfs/DefaultCollection/` or
`https://dev.azure.com/my-org/`) and pass the project separately. PATs are never written to logs,
URLs, or exception messages.

**PowerShell (on-prem NTLM, or Cloud with a PAT):**

```powershell
# On-prem NTLM
$env:TFS_URL = "https://tfs.local/tfs/DefaultCollection/"
tfssync apply examples/01-presets-composition/manifest.yaml --auth ntlm --project MyProject
# Cloud, or on-prem with a PAT
$env:TFS_URL = "https://dev.azure.com/my-org/"
$env:TFS_PAT = "<token>"
tfssync apply examples/01-presets-composition/manifest.yaml --project MyProject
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
`--dry-run` plans without writing, `--json` replaces tables with one JSON object, and
`--write-back` / `--no-write-back` override the root `writeBack` option (passing both exits with
`2`). `-v` / `--verbose` sends `[cli]`, `[sync]`, and `[http]` diagnostics to `stderr`, keeping
stdout clean for tables, HTML, and `--json`.

Exit codes: `0` success, `1` runtime failure (TFS/HTTP error, failed branch, cancellation), `2`
invalid input, manifest, or configuration.

### Example output

```text
$ dotnet run --project src/TfsSync.Cli -- apply examples/03-presets-and-defaults/manifest.yaml --dry-run
Sync plan
├── CREATE feat-yaml-sync YAML-based Work Item Sync
│   ├── CREATE task-preset-engine Implement cascading YAML preset resolver LINK 
│   │   -> feat-yaml-sync
│   └── CREATE task-tfs-client Implement Server/Cloud compatible REST client 
│       LINK -> feat-yaml-sync LINK Dependency-Reverse -> task-preset-engine 
│       LINK Related -> #1234
└── UPDATE task-existing-follow-up Follow up on an existing work item LINK -> 
    #1234
3 create(s), 1 update(s), 5 link(s).
Dry run — no TFS requests were sent.
```

```text
$ dotnet run --project src/TfsSync.Cli -- apply examples/03-presets-and-defaults/manifest.yaml --dry-run --verbose
[cli] apply: loading manifest 'examples/03-presets-and-defaults/manifest.yaml'
[cli] apply: plan contains 4 work item(s)
[cli] apply: dry run, no TFS requests will be sent
…followed by the same plan table.
```

The `[cli]` lines go to `stderr`. A live `apply` prints a summary table (`CREATED`, `UPDATED`,
`UNCHANGED`, `SKIPPED`, `FAILED`) with assigned ids; `Details` summarizes the created
type/revision, changed field names, or parent link. `--json` writes one object with the same
counts and per-item outcomes instead.

## Manifest & presets

Runnable examples:

| Approach | Manifest | Demonstrates |
| --- | --- | --- |
| 01 — Preset composition | [examples/01-presets-composition/manifest.yaml](examples/01-presets-composition/manifest.yaml) | Presets in separate files under [`presets/`](examples/01-presets-composition/presets); every item declares `presets`; no `defaults`. |
| 02 — All-in-one defaults | [examples/02-defaults-all-in-one/manifest.yaml](examples/02-defaults-all-in-one/manifest.yaml) | A single manifest with `tfs:` (on-prem NTLM) and a preset-shaped `defaults`; no preset files. |
| 03 — Presets + defaults | [examples/03-presets-and-defaults/manifest.yaml](examples/03-presets-and-defaults/manifest.yaml) | External multi-document presets combined with `defaults` overrides and per-item `presets`. |
| 04 — Inline presets | [examples/04-inline-presets-all-in-one/manifest.yaml](examples/04-inline-presets-all-in-one/manifest.yaml) | `inlinePresets` plus `defaults`, fully self-contained in one manifest. |

Each example validates and plans offline with the same commands as the
[Quick start](#quick-start).

The normalized manifest shape:

```yaml
version: "1"                        # expected schema version (other values emit TFSSYNC2000)
presetsPaths: [./presets]           # non-recursive *.yaml / *.yml directories, relative to this file
writeBack: false                    # root option: insert created ids into this file after a live apply
tfs:                                # connection settings; never store a PAT here (`tfs.pat` is rejected)
  url: "https://tfs.local/tfs/DefaultCollection/"   # collection/organization root, no project
  auth: ntlm                        # none | pat | ntlm
  apiVersion: "6.0"                 # api-version query value
  project: TfsSyncSandbox           # overridden by --project or TFS_PROJECT
inlinePresets:                      # optional preset definitions embedded in this file
  - name: base
    htmlProfile: inline-styled
    fieldAliases: {area: System.AreaPath, iteration: System.IterationPath}
    linkAliases: {blocks: System.LinkTypes.Dependency-Forward}
    fields: {area: TfsSyncSandbox}
defaults:                           # same schema as a preset body, minus `name:`
  presets: [base]                   # items that omit `presets` inherit this list
  type: Task
  fields:
    iteration: 'TfsSyncSandbox\Sprint 42'
  tags: [sprint-42]
items:                              # flat list; order is topologically sorted by parent
  - key: feat-yaml-sync             # required, unique, case-insensitive
    presets: [base]                 # replaces `defaults.presets`
    type: Feature                   # required on create unless presets or defaults.type supply it
    title: "YAML-based Work Item Sync"   # required on create
    descriptionMarkdown: |          # or descriptionFile: ./docs/api.md (mutually exclusive)
      ## Goal
      Automate work item decomposition for TFS / Azure DevOps via YAML presets.
    tags: [automation]
  - key: task-preset-engine
    parent: feat-yaml-sync          # link to another item in this manifest
    title: "Implement cascading YAML preset resolver"   # falls back to defaults.type
    links:
      blocks: 4321                  # unquoted integer -> existing TFS work item id
  - key: task-existing-follow-up
    id: 4242                        # update existing item #4242 instead of creating
    parentId: 1234                  # link to existing item #1234; never with `parent`
    presets: [base]
    type: Task
    title: "Follow up on an existing work item"
    fields:
      System.ValueArea: Business    # full reference names need no alias
```

`presets` accepts a list (`presets: [base, aliases]`) or a single string shorthand
(`presets: base`). See [Merge precedence](#merge-precedence) for how layers combine.

### Work item fields

Only a handful of item properties are regulated; they map to fixed TFS fields. Everything else is
declared through `fields:`.

| Property | TFS mapping | Notes |
| --- | --- | --- |
| `key` | — | Required, unique, case-insensitive; referenced by `parent` and `links`. Never sent to TFS. |
| `id` | Work item id | Updates that item instead of creating a new one. |
| `type` | Work item type | Required on create unless presets or `defaults.type` supply it. |
| `title` | `System.Title` | Required on create. |
| `descriptionMarkdown` / `descriptionFile` | `System.Description` | Inline Markdown, or a manifest-relative file; mutually exclusive. |
| `htmlProfile` | Shapes `System.Description` | `plain`, `default`, or `inline-styled`. |
| `tags` | `System.Tags` | List; on update it replaces the item's existing tags. |
| `parent` / `parentId` | `System.LinkTypes.Hierarchy-Reverse` | Manifest key, or an existing work item id; never both. |
| `presets` | — | Merge-time only; picked up from `defaults` when omitted. |
| `links` | Relation reference names | See [Work item links](#work-item-links--linkaliases). |
| `fields` | Any writable TFS field | Reference name → scalar value. |

**Arbitrary and custom fields.** Every other standard (`System.AreaPath`, `System.IterationPath`,
`System.AssignedTo`, `System.State`, `Microsoft.VSTS.Scheduling.OriginalEstimate`, …) or
organization-specific (`Custom.*`) TFS field goes directly into `fields:` under its full reference
name, with a scalar value — string, number, or boolean:

```yaml
items:
  - key: task-api
    type: Task
    title: "Implement the REST client"
    tags: [backend]
    fields:
      System.AreaPath: 'MyProject\Server'
      System.IterationPath: 'MyProject\Sprint 42'
      System.AssignedTo: 'DOMAIN\marat'                    # e-mail/UPN on Cloud
      System.State: Active
      Microsoft.VSTS.Scheduling.OriginalEstimate: 8        # number
      Custom.ReleaseTrain: "2026.1"                        # organization-specific
      Custom.IsBreaking: true                              # boolean
```

**Reserved fields.** `System.Title`, `System.Description`, and `System.Tags` must be expressed with
`title`, `descriptionMarkdown` / `descriptionFile`, and `tags`. Putting them in `fields:` fails
validation with `TFSSYNC1017`.

**Discovering names.** Run `tfssync inspect <existing-id>` to print the exact field reference names
and relation reference names for your server and process template, then use them verbatim.

**`fieldAliases`** (optional) is a readability shortcut declared in `defaults` or a preset — never
on an individual item. Full reference names work directly without any alias:

```yaml
defaults:
  fieldAliases:
    priority: Microsoft.VSTS.Common.Priority

items:
  - key: task-api
    type: Task
    title: "Implement the REST client"
    fields:
      priority: 1                    # expands to Microsoft.VSTS.Common.Priority
      Custom.ReleaseTrain: "2026.1"  # full names need no alias
```

Aliases are expanded before field layers merge, so `priority` and
`Microsoft.VSTS.Common.Priority` target the same field. An alias cannot target a reserved field,
and declaring both an alias and its target in one `fields:` block fails validation.

### Merge precedence

`defaults` is preset-shaped, so it merges in the same order as presets, lowest priority first:

1. **Item omits `presets`**: `defaults.presets` (and their parents) → `defaults` → `item`.
2. **Item declares `presets`**: `defaults` → `item.presets` (and their parents) → `item`.

Within a preset chain, later entries win and a preset wins over the presets it lists. Alias maps
merge case-insensitively (`defaults` over preset aliases; built-in link aliases are the lowest
layer). Scalars take the highest-priority declared value (so `item.type` always wins), `fields`
compare case-insensitively after alias expansion, and `tags` combine with first-seen casing.

### Presets

`presetsPaths` scans each directory's top level for `*.yaml` / `*.yml`. Manifests stay
single-document, but a preset file may hold several `---`-separated documents, each becoming a
preset named by its `name:` (see
[`presets/team.yaml`](examples/03-presets-and-defaults/presets/team.yaml)). `presets` accepts one
name or a list. `inlinePresets` embeds the same preset bodies in the manifest, and `defaults` is a
preset-shaped body without `name:`. Inheritance follows [Merge precedence](#merge-precedence);
the [examples table](#manifest--presets) has a runnable version of each approach.

### Work item links & `linkAliases`

`links:` declares arbitrary relation links; values take one scalar or a list. Keys are the
built-in names `predecessor`, `successor`, `related`, `child`, `duplicate`, `duplicateOf`,
`testedBy`, and `tests` (mapped to `System.LinkTypes.Dependency-Reverse` / `-Forward`,
`System.LinkTypes.Related`, `System.LinkTypes.Hierarchy-Forward`,
`System.LinkTypes.Duplicate-Forward` / `-Reverse`, and
`Microsoft.VSTS.Common.TestedBy-Forward` / `-Reverse`), your own `linkAliases`, or any full dotted
TFS relation reference name. `linkAliases` live in `defaults` or a preset and follow the same
precedence as `fieldAliases`; any key containing a dot is used verbatim, so `Custom.Link.Reviewed`
needs no alias. Discover exact names with `tfssync inspect <existing-id>`.

```yaml
defaults:
  linkAliases:
    blocks: System.LinkTypes.Dependency-Forward

items:
  - key: task-api
    type: Task
    title: "Implement the REST client"
    links:
      blocks: 4321                # unquoted integer -> external TFS work item id
      related: task-db            # string -> key of another item in this manifest
      testedBy: [task-tests]      # list form
      Custom.Link.Reviewed: 1234  # full dotted reference name
```

**`int` vs `key` rule:** an unquoted YAML integer (`4321`) is an **external TFS work item id**;
a string such as `task-db`, and even a quoted `"1234"`, is a **manifest item key**. `validate` and
`apply --dry-run` stay fully offline and only check that numeric ids are positive. A live `apply`
verifies each external integer id exists in TFS (cached per run) before sending the relation link.

`parent` / `System.LinkTypes.Hierarchy-Reverse` is reserved: declare hierarchy with `parent` or
`parentId`, never in `links`. Links are only added, never removed.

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

Requires the .NET 10 SDK (`10.0.1xx`, pinned by `global.json`). Clone, then run:

```bash
dotnet format TfsSync.slnx --verify-no-changes
dotnet build TfsSync.slnx -c Release
dotnet test --solution TfsSync.slnx -c Release --filter "Category!=Integration"
```

Test tiers: **unit + architecture** (`TfsSync.Core.Tests`, `TfsSync.Architecture.Tests`, offline);
**CLI contracts** (`TfsSync.Cli.Tests`, offline); **live E2E** (`TfsSync.Integration.Tests`, tagged
`Category=Integration`, skipped without `TFS_INTEGRATION_*` env vars). ADRs live in `docs/adr/`.

[MIT](LICENSE)
