# TfsSync

`tfssync` creates and updates work items in **self-hosted TFS / Azure DevOps Server** and **Azure DevOps Services (Cloud)** from one flat YAML manifest. Items inherit cascading presets and carry Markdown descriptions rendered to canonical TFS HTML.

- **Offline-first** — `validate`, `render-html`, and `apply --dry-run` need no server.
- **Parent-first** — parents are created before children; a failing branch never aborts independent branches.
- **Server + Cloud** — one REST client for both URL shapes, PAT or NTLM.

## Quick start

1. Install from NuGet as a global .NET tool (requires the .NET 10 runtime):

   ```bash
   dotnet tool install -g TfsSync
   ```

   Alternatively, download the single-file binary for `win-x64`, `linux-x64`, or `osx-arm64` from [GitHub Releases](https://github.com/fasterfish/TfsSync/releases) and extract `tfssync.exe` / `tfssync`; it needs no .NET runtime or container.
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

Point the URL at the collection/organization root (`https://tfs.local/tfs/DefaultCollection/` or `https://dev.azure.com/my-org/`) and pass the project separately. PATs are never written to logs, URLs, or exception messages.

```powershell
$env:TFS_URL = "https://tfs.local/tfs/DefaultCollection/"   # on-prem NTLM
tfssync apply examples/01-presets-composition/manifest.yaml --auth ntlm --project MyProject
$env:TFS_URL = "https://dev.azure.com/my-org/"              # Cloud or on-prem PAT
$env:TFS_PAT = "<token>"
tfssync apply examples/01-presets-composition/manifest.yaml --project MyProject
```

## CLI reference

| Command | Description |
| --- | --- |
| `validate <manifest>` | Loads the manifest, resolves presets, and reports issues offline. |
| `render-html <path> [--profile <plain\|default\|inline-styled>]` | Renders Markdown or every manifest description to TFS HTML on `stdout`. |
| `apply <manifest> [--project <name>] [--dry-run] [--write-back\|--no-write-back] [--json]` | Plans or executes creates, updates, parent links, and declared `links`. |
| `inspect <id>` | Fetches one work item by id and prints its fields and relations. |
| `--version` | Prints the CLI version. |

`apply` accepts `--url`, `--auth`, and `--api-version`; `inspect` accepts the same connection options but no `--project`. `--dry-run` plans without writing, `--json` replaces tables with one JSON object, and `--write-back` / `--no-write-back` override root `writeBack` (passing both exits `2`). `-v` / `--verbose` sends diagnostics to `stderr`, keeping stdout clean for tables, HTML, and `--json`. `--help` is available on every command.

Exit codes: `0` success, `1` runtime failure (TFS/HTTP error, failed branch, cancellation), `2` invalid input, manifest, or configuration.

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
```

The `[cli]` lines go to `stderr`; stdout is the same plan table and summary shown above. A live `apply` prints a summary table (`CREATED`, `UPDATED`, `UNCHANGED`, `SKIPPED`, `FAILED`) with assigned ids; `Details` summarizes the created type/revision, changed field names, or parent link. `--json` writes one object with the same counts and per-item outcomes instead.

## Lifecycle & safety

`tfssync` keeps no local state. It reads YAML, sends REST requests, and exits.

- **No `id` → `CREATE`**: creates a new item unless `id` is present; root `writeBack: true` or `--write-back` inserts created ids back into the manifest.
- **`id` → `UPDATE`**: fetches the item and diffs fields, tag sets, numeric values, parent relations, and links client-side, dropping redundant operations and reporting `UNCHANGED` without a `PATCH` when nothing differs. Other changes use a JSON Patch with upsert (`add`) semantics; omitted fields and an omitted description stay untouched. **Tags caveat**: `System.Tags` is one string, so `tags` on an update replaces the item's existing tags.
- **Parents / links**: `parent: key` links another manifest item, `parentId: 1234` links an existing item, and hierarchy is added only when missing. `links:` adds relations such as `related`, `predecessor`, or `testedBy` (see [Work item links](#work-item-links--linkaliases)); hierarchy must use `parent` / `parentId`.
- **No deletions**: items removed from YAML are never deleted in TFS.
- **Write-back**: rewrites only the manifest text around matching `key:` lines, preserving comments, blank lines, quoting, key order, and `\r\n` / `\n`. `--no-write-back` disables it for one run; write-back occurs whenever at least one item was created, even if sibling branches fail.
- **`apply --dry-run`**: validates connection settings without HTTP when a URL is configured; an invalid URL (including `https://dev.azure.com/{org}/{project}`), unsupported auth mode, or `pat` without `TFS_PAT` exits `2`. With no URL the plan is rendered purely offline.

## Manifest overview

> **IDE autocomplete:** add `# yaml-language-server: $schema=https://raw.githubusercontent.com/fasterfish/TfsSync/main/schemas/manifest.schema.json` as line 1 of a manifest, and point preset files at `https://raw.githubusercontent.com/fasterfish/TfsSync/main/schemas/preset.schema.json`. VS Code and other YAML Language Server clients then offer key completion, hover descriptions, and inline errors for unknown keys such as `tfs.pat`. Every example already carries the hint.

Runnable examples:

| Approach | Manifest | Demonstrates |
| --- | --- | --- |
| 01 — Preset composition | [examples/01-presets-composition/manifest.yaml](examples/01-presets-composition/manifest.yaml) | Presets in separate files under [`presets/`](examples/01-presets-composition/presets); every item declares `presets`; no `defaults`. |
| 02 — All-in-one defaults | [examples/02-defaults-all-in-one/manifest.yaml](examples/02-defaults-all-in-one/manifest.yaml) | A single manifest with `tfs:` (on-prem NTLM) and a preset-shaped `defaults`; no preset files. |
| 03 — Presets + defaults | [examples/03-presets-and-defaults/manifest.yaml](examples/03-presets-and-defaults/manifest.yaml) | External multi-document presets combined with `defaults` overrides and per-item `presets`. |
| 04 — Inline presets | [examples/04-inline-presets-all-in-one/manifest.yaml](examples/04-inline-presets-all-in-one/manifest.yaml) | `inlinePresets` plus `defaults`, fully self-contained in one manifest. |

Each example validates and plans offline with the same commands as the [Quick start](#quick-start). The normalized manifest shape:

```yaml
version: "1"                        # other values emit TFSSYNC2000
writeBack: false
tfs: {url: "https://tfs.local/tfs/DefaultCollection/", auth: ntlm, apiVersion: "6.0", project: TfsSyncSandbox}
defaults:                           # preset body without `name:`
  type: Task
  htmlProfile: inline-styled
  fieldAliases: {area: System.AreaPath, priority: Microsoft.VSTS.Common.Priority}
  linkAliases: {blocks: System.LinkTypes.Dependency-Forward}
  fields: {area: TfsSyncSandbox}
  tags: [sprint-42]
items:
  - key: feat-yaml-sync             # required, unique, case-insensitive
    type: Feature
    title: "YAML-based Work Item Sync"
    descriptionMarkdown: |          # or descriptionFile: ./docs/api.md
      ## Goal
      Automate work item decomposition for TFS / Azure DevOps via YAML presets.
  - key: task-preset-engine
    parent: feat-yaml-sync
    title: "Implement cascading YAML preset resolver"
    links:
      blocks: 4321                  # unquoted integer -> existing TFS work item id
  - key: task-existing-follow-up
    id: 4242
    parentId: 1234                  # never with `parent`
    title: "Follow up on an existing work item"
    fields:
      System.ValueArea: Business
```

`presets` accepts a list (`presets: [base, aliases]`) or a single string (`presets: base`); `inlinePresets` is covered in [Presets](#presets).

## Work item fields

Only a handful of item properties are regulated; everything else is declared through `fields:`.

| Property | TFS mapping | Notes |
| --- | --- | --- |
| `key` | — | Required, unique, case-insensitive; never sent to TFS. |
| `id` | Work item id | Updates that item instead of creating. |
| `type` | Work item type | Required on create unless presets or `defaults.type` supply it. |
| `title` | `System.Title` | Required on create. |
| `descriptionMarkdown` / `descriptionFile` | `System.Description` | Inline Markdown or a manifest-relative file; mutually exclusive. |
| `htmlProfile` | Shapes `System.Description` | `plain`, `default`, or `inline-styled`. |
| `tags` | `System.Tags` | List; on update it replaces existing tags. |
| `parent` / `parentId` | `System.LinkTypes.Hierarchy-Reverse` | Manifest key or existing id; never both. |
| `presets` | — | Merge-time only; inherited from `defaults` when omitted. |
| `links` | Relation reference names | See [Work item links](#work-item-links--linkaliases). |
| `fields` | Any writable TFS field | Reference name → scalar value. |

### Arbitrary & custom fields (`fields:`)

Any other writable TFS field — standard (`System.AreaPath`, `System.IterationPath`, `System.AssignedTo`, `System.State`, `Microsoft.VSTS.Scheduling.OriginalEstimate`, …) or organization-specific (`Custom.*`, `MyOrg.*`) — goes directly into `fields:` under its exact TFS reference name with a scalar value (string, number, or boolean):

```yaml
defaults:
  fieldAliases:
    priority: Microsoft.VSTS.Common.Priority

items:
  - key: task-api
    type: Task
    title: "Implement the REST client"
    tags: [backend]
    fields:
      priority: 1                                          # alias -> Microsoft.VSTS.Common.Priority
      System.AreaPath: 'MyProject\Server'
      System.IterationPath: 'MyProject\Sprint 42'
      System.AssignedTo: 'DOMAIN\alice'                    # e-mail/UPN on Cloud
      System.State: Active
      Microsoft.VSTS.Scheduling.OriginalEstimate: 8        # number
      Custom.ReleaseTrain: "2026.1"                        # organization-specific
      Custom.IsBreaking: true                              # boolean
```

**Reserved fields.** `System.Title`, `System.Description`, and `System.Tags` are reserved: express them with `title`, `descriptionMarkdown` / `descriptionFile`, and `tags`. Declaring any of them in `fields:` fails validation with `TFSSYNC1017`.

> **Discover names:** run `tfssync inspect <existing-id>` on any existing work item to print the exact TFS field reference names and relation type names for your server and process template.

**`fieldAliases` (optional).** A readability shortcut declared only in `defaults` or a preset — never on an individual `items` entry. Full reference names always work without an alias; aliases are expanded before field layers merge, so both spellings target the same field. An alias cannot target a reserved field (`TFSSYNC1015`), and one `fields:` block cannot declare both an alias and its target (`TFSSYNC1016`).

## Merge precedence

`defaults` is preset-shaped and merges lowest priority first:

1. **Item omits `presets`**: `defaults.presets` (and parents) → `defaults` → `item`.
2. **Item declares `presets`**: `defaults` → `item.presets` (and parents) → `item`.

Later presets in a chain win, and a preset wins over its parents. Alias maps merge case-insensitively (`defaults` over preset aliases; built-in link aliases are lowest), `fields` compare case-insensitively after alias expansion, and `tags` combine with first-seen casing.

`defaults.type` follows the same layers: an item omitting `presets` resolves `item.type` → `defaults.type` → `defaults.presets` type; an item declaring `presets` resolves `item.type` → `item.presets` type → `defaults.type`.

## Presets

Configure `presetsPaths` to point at preset directories; each directory's top level is indexed for `*.yaml` / `*.yml`, but only files that declare a referenced preset (and its transitive parents) are loaded and validated. Without `presetsPaths`, no directory is scanned, so every named preset must come from `inlinePresets`. Manifests stay single-document, but a preset file may hold several `---`-separated documents, each becoming a preset named by its `name:` (see [`presets/team.yaml`](examples/03-presets-and-defaults/presets/team.yaml)). `presets:` accepts one name or a list. `inlinePresets` embeds the same preset bodies in the manifest, and `defaults` is a preset-shaped body without `name:`. Inheritance follows [Merge precedence](#merge-precedence); the [examples table](#manifest-overview) has a runnable version of each approach.

## Work item links & `linkAliases`

`links:` values take a scalar or list. Keys may be built-in aliases (`predecessor`, `successor`, `related`, `child`, `duplicate`, `duplicateOf`, `testedBy`, `tests`), your own `linkAliases` in `defaults`/presets, or any full dotted TFS relation reference name (`Custom.Link.Reviewed` needs no alias). `linkAliases` follow the same precedence as `fieldAliases`; discover exact names with `tfssync inspect <existing-id>`.

```yaml
items:
  - key: task-api
    links:
      related: task-db            # manifest item key
      testedBy: [task-tests]      # list form
      System.LinkTypes.Dependency-Reverse: 4321   # external TFS id
      Custom.Link.Reviewed: 1234  # full dotted name
```

**`int` vs `key`:** an unquoted integer (`4321`) is an **external TFS id**; a string such as `task-db`, and even a quoted `"1234"`, is a **manifest key**. `validate` and `apply --dry-run` stay offline and only check that numeric ids are positive. A live `apply` verifies each external id exists in TFS (cached per run) before linking.

`parent` / `System.LinkTypes.Hierarchy-Reverse` is reserved: use `parent` or `parentId`, never `links`. Links are only added, never removed.

## HTML profiles

| Profile | Behaviour |
| --- | --- |
| `plain` | Sanitized Markdown HTML with no wrapper or inline styles. |
| `default` | Sanitized HTML wrapped in `<div class="tfs-description-content">`. |
| `inline-styled` | Wrapped HTML plus inline styles for tables, code, and blockquotes so formatting survives the TFS Web UI without admin CSS. |

Markdown uses Markdig (`UseAdvancedExtensions()`): CommonMark plus GFM tables, task lists, fenced code, and blockquotes. `<style>`, `<script>`, and `on*` attributes are stripped; local images stay links, not attachments.

## Validation

Validation codes are stable: `TFSSYNC1xxx` errors block `apply`, `TFSSYNC2xxx` are warnings. See [docs/validation-codes.md](docs/validation-codes.md) for every code and its resolution hint.

## Development

Requires the .NET 10 SDK (`10.0.1xx`, pinned by `global.json`):

```bash
dotnet format TfsSync.slnx --verify-no-changes
dotnet build TfsSync.slnx -c Release
dotnet test --solution TfsSync.slnx -c Release --filter "Category!=Integration"
```

Tests: **unit + architecture** (`TfsSync.Core.Tests`, `TfsSync.Architecture.Tests`, offline); **CLI contracts** (`TfsSync.Cli.Tests`, offline); **live E2E** (`TfsSync.Integration.Tests`, `Category=Integration`, skipped without `TFS_INTEGRATION_*`). ADRs live in `docs/adr/`.

[MIT](LICENSE)
