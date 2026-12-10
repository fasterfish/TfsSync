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

Point the URL at the collection/organization root (`https://tfs.local/tfs/DefaultCollection/` or `https://dev.azure.com/my-org/`) and pass the project separately. The URL must not include a query string, fragment, or embedded user information (`user:pass@`); `tfssync` rejects those before sending a request. PATs are never written to logs, URLs, or exception messages.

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
| `inspect <id> [--yaml] [--fields <list>] [--all-fields] [--skip-server-readonly]` | Fetches one work item and prints its fields and relations, or exports it as a single-item v0.8 YAML manifest. |
| `--version` | Prints the CLI version. |

`apply` accepts `--url`, `--auth`, and `--api-version`; `inspect` accepts the same connection options but no `--project`. By default `inspect` filters to editable fields offline; `--fields` takes comma-separated reference names or trailing-wildcard masks such as `Custom.*,Microsoft.VSTS.*`, and `--all-fields` also shows system, audit, and read-only fields. `--skip-server-readonly` is optional: it queries project field metadata (`_apis/wit/fields`) and hides the fields the server marks read-only. `--yaml` writes a single-item v0.8 manifest to `stdout` with the raw HTML `description` unchanged; the export also declares `tfs.project` when the item reports one and sets `htmlProfile: plain` so raw TFS HTML is not wrapped again on `render-html` or `apply`. `--dry-run` plans without writing, `--json` replaces tables with one JSON object (stdout stays strictly JSON-only; errors and warnings go to `stderr`), and `--write-back` / `--no-write-back` override root `writeBack` (passing both exits `2`). An `apply --dry-run --json` item also reports `clearsParent`, `tagsDeclared`, `tags`, and the effective `reconcile` policy. `-v` / `--verbose` sends diagnostics to `stderr`, keeping stdout clean for tables, HTML, and `--json`. `--help` is available on every command.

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

## Lifecycle & safety

`tfssync` keeps no local state. It reads YAML, sends REST requests, and exits.

- **Unified `id`**: `id: 4242` (unquoted positive integer) updates an existing TFS item; `id: feat-auth` (non-numeric string) creates an item and makes it targetable by local links; an omitted or `null` id creates an anonymous item. A quoted numeric id such as `"4242"` is ambiguous and fails with `TFSSYNC1024`.
- **`UPDATE`**: fetches the item and diffs fields, tag sets, numeric values, the parent relation, and links client-side, dropping redundant operations and reporting `UNCHANGED` without a `PATCH` when nothing differs. Omitted fields and an omitted description stay untouched.
- **Hierarchy**: `links.parent` is a scalar local id, an unquoted TFS id, or `null`. A value sets or reparents the hierarchy link; `null` detaches the current parent. Parents are always created before children, and forward local references use a dependency-first plan.
- **Other links**: `links.related`, `links.predecessor`, and full relation names accept a scalar or list of local ids, integer ids, or `{ target, comment }`. They append by default; declare `reconcile.links.<type>: replace` to make one link type exact.
- **No deletions**: items removed from YAML are never deleted in TFS. A `reconcile: replace` collection policy removes stale tags or links from a managed field/type only.
- **Write-back**: root `writeBack: true` or `--write-back` replaces created local `id` values with their assigned integers in place, preserving comments, blank lines, quoting, key order, and `\r\n` / `\n`. It also rewrites local references inside `links:` and swaps the manifest atomically through a same-directory temp file. It runs whenever at least one item was created, even if sibling branches fail. `--no-write-back` disables it for one run.
- **`apply --dry-run`**: validates connection settings without HTTP when a URL is configured; an invalid URL (including `https://dev.azure.com/{org}/{project}`), unsupported auth mode, or `pat` without `TFS_PAT` exits `2`. With no URL the plan is rendered purely offline. Items display local ids for `CREATE` and `#1234` for `UPDATE`, with `PARENT` and per-type `LINK` policy lines.

## Manifest overview

> **IDE autocomplete:** add `# yaml-language-server: $schema=https://raw.githubusercontent.com/fasterfish/TfsSync/main/schemas/manifest.schema.json` as line 1 of a manifest, and point preset files at `https://raw.githubusercontent.com/fasterfish/TfsSync/main/schemas/preset.schema.json`. VS Code and other YAML Language Server clients then offer key completion, hover descriptions, and inline errors for unknown keys such as `tfs.pat`. Every example already carries the hint.

Runnable examples:

| Approach | Manifest | Demonstrates |
| --- | --- | --- |
| 01 — Preset composition | [examples/01-presets-composition/manifest.yaml](examples/01-presets-composition/manifest.yaml) | Presets in separate files under [`presets/`](examples/01-presets-composition/presets); every item declares `presets`; no `defaults`. |
| 02 — All-in-one defaults | [examples/02-defaults-all-in-one/manifest.yaml](examples/02-defaults-all-in-one/manifest.yaml) | A single manifest with `tfs:` (on-prem NTLM) and a preset-shaped `defaults`; no preset files. |
| 03 — Presets + defaults | [examples/03-presets-and-defaults/manifest.yaml](examples/03-presets-and-defaults/manifest.yaml) | External multi-document presets combined with `defaults` overrides and per-item `presets`. |
| 04 — Inline presets | [examples/04-inline-presets-all-in-one/manifest.yaml](examples/04-inline-presets-all-in-one/manifest.yaml) | `inlinePresets` plus `defaults`, fully self-contained in one manifest. |

Each example validates and plans offline with the same commands as the [Quick start](#quick-start). The v0.8 manifest shape:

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

Markdown uses Markdig (`UseAdvancedExtensions()`): CommonMark plus GFM tables, task lists, fenced code, and blockquotes. `<style>`, `<script>`, `<iframe>`, `<object>`, and `<embed>` elements are stripped, as are `on*` attributes and `javascript:` URLs inside real tags; plain text and code blocks are left untouched. Local images stay links, not attachments.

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
