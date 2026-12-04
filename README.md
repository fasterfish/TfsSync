# TfsSync

`tfssync` is a command-line tool that declares, validates, plans, and pushes work items to **self-hosted TFS /
Azure DevOps Server** and **Azure DevOps Services (Cloud)**. Work items are defined in a flat
YAML manifest, styled with reusable cascading presets, and documented in Markdown rendered to
canonical TFS-friendly HTML.

- **Cascading YAML presets** — inherit through `extends`, override per team or item type, and
  define readable `fieldAliases`, with cycle detection and deterministic merges.
- **Deterministic, parent-first execution** — `plan` prints the exact `CREATE` / `UPDATE` /
  `LINK` order before anything is sent, and one failing branch never aborts sibling branches.
- **Server + Cloud** — one REST client for both URL shapes, PAT or NTLM, with typed errors and
  `Retry-After`/backoff retries.

## Quick start

Standalone self-contained single-file binaries are the primary distribution — no Docker or
preinstalled .NET runtime is required:

1. Download `tfssync-v<version>-win-x64.zip` or `tfssync-v<version>-linux-x64.tar.gz` from
   [GitHub Releases](https://github.com/fasterfish/TfsSync/releases) and extract the single
   executable (`tfssync.exe` or `tfssync`).
2. Validate and preview the bundled example completely offline:

```bash
tfssync validate examples/manifest.yaml
tfssync plan examples/manifest.yaml
```

*(To build from source instead, see [Development](#development).)*

## How it works (lifecycle & safety)

`tfssync` is **stateless**: it maintains no local state file and **never modifies your YAML
files**.

- **Items without `id` → `CREATE`**: Every `apply` creates a new work item in TFS. To update
  those items on later runs instead of creating duplicates, copy the IDs from the `apply`
  summary table into `id:` in your manifest.
- **Items with `id` → `UPDATE`**: Sends a JSON Patch (`add`/upsert) for the fields resolved
  from the manifest/preset. Omitted fields and an omitted description are left untouched on the
  server. **Tags caveat**: TFS stores `System.Tags` as a single string, so specifying `tags` on
  an `UPDATE` replaces the item's existing tags.
- **Parent links (`parent` / `parentId`)**: Attaches `System.LinkTypes.Hierarchy-Reverse` if
  not already linked to that parent; existing relations are never removed.
- **No deletions**: `tfssync` **never deletes** work items in TFS, even if removed from YAML.
- **`plan` vs `apply --dry-run`**: Both run offline against your local manifest and presets
  without querying TFS for live server diff; `apply --dry-run` runs the full `apply` command
  pipeline up to execution and prints the plan without sending HTTP requests.

### Typical workflow

1. **Author** a manifest and reusable presets, then run `tfssync validate manifest.yaml` and
   `tfssync render-html manifest.yaml` to verify schema and HTML output.
2. **Preview** the topological execution tree with `tfssync plan manifest.yaml`.
3. **Apply** with `tfssync apply manifest.yaml` and record any newly created IDs in `id:` if you
   plan to manage those items ongoing.

## Configuration

| Variable | Purpose | Default |
| --- | --- | --- |
| `TFS_URL` | Collection/organization root **without** project name (`--url` overrides) | required |
| `TFS_PROJECT` | Target project (`--project` overrides) | `defaults.project` |
| `TFS_PAT` | Personal Access Token for `pat` auth (needs *Work Items: Read, write, & manage*) | — |
| `TFS_AUTH` | `none`, `pat`, or `ntlm` (`--auth` overrides) | `pat` when `TFS_PAT` is set, else `none` |
| `TFS_API_VERSION` | `api-version` query value (`6.0` for Server 2020+/Cloud; `5.0`/`5.1` for TFS 2018/2019) | `6.0` |

Flags override environment variables, which override manifest defaults:

- **`TFS_URL` vs project**: Always point `TFS_URL` at the collection/organization root and pass
  the project separately via `--project`, `TFS_PROJECT`, or `defaults.project`.
- **Authentication**: When `TFS_PAT` is unset, `--auth` defaults to `none` (anonymous/local
  test endpoints). On Windows corporate TFS, pass `--auth ntlm` (or `TFS_AUTH=ntlm`) to use
  your current Windows domain credentials automatically (NTLM is Windows-only).

**PowerShell (On-prem TFS with Windows NTLM):**

```powershell
$env:TFS_URL = "[https://tfs.local/tfs/DefaultCollection/](https://tfs.local/tfs/DefaultCollection/)"
$env:TFS_PROJECT = "MyProject"
tfssync apply examples/manifest.yaml --auth ntlm
```

**Bash (Azure DevOps Services Cloud or On-prem TFS with PAT):**

```bash
export TFS_URL="[https://dev.azure.com/my-org/](https://dev.azure.com/my-org/)"
export TFS_PAT="<token>"
tfssync apply examples/manifest.yaml --project MyProject
```

PATs are never written to logs, URLs, or exception messages.

## CLI reference

| Command | Description |
| --- | --- |
| `validate <manifest>` | Loads the manifest, resolves presets, and reports issues offline. |
| `render-html <path> [--profile <plain\|default\|inline-styled>]` | Renders a `.md` file or every manifest description to canonical TFS HTML on `stdout`. |
| `plan <manifest> [--project <name>]` | Prints the parent-first `CREATE` / `UPDATE` / `LINK` tree offline. |
| `apply <manifest> [--project <name>] [--dry-run]` | Executes the plan parent-first, linking created parent keys and external `parentId` items. |
| `inspect <id>` | Fetches a work item by collection-wide ID and prints its fields and relations. |

Connection options (`inspect`, `apply`): `--url <URL>`, `--auth <none\|pat\|ntlm>`,
`--api-version <VERSION>`. Exit codes: `0` success, `1` runtime failure (TFS/HTTP error, failed
branch, cancellation), `2` invalid input, manifest, or configuration.

### Example `plan` & `apply` output

```text
$ tfssync plan examples/manifest.yaml
Sync plan
└── CREATE feat-yaml-sync YAML-based Work Item Sync
    ├── CREATE task-preset-engine Implement cascading YAML preset resolver LINK -> feat-yaml-sync
    └── CREATE task-tfs-client Implement Server/Cloud compatible REST client LINK -> feat-yaml-sync
3 create(s), 0 update(s), 2 parent link(s).
```

`apply` prints a summary table mapping each `key` to its outcome (`CREATED`, `UPDATED`,
`UNCHANGED`, `SKIPPED`, `FAILED`) and assigned TFS `Id`. If a parent fails, its descendants are
marked `SKIPPED` while independent branches continue.

## Manifest & presets

- **Relative paths** (`presetsPaths`, `descriptionFile`) resolve relative to the **manifest
  file's directory** (not the current working directory).
- **`items` is a flat list**: declarations may appear in any order; the planner topologically
  sorts parents before children, preserving YAML order as the tie-breaker.
- **Supported relations**: parent/child hierarchy only (`parent` for an item in the same
  manifest, or `parentId` for an existing TFS work item ID).

```yaml
version: "1"                        # expected schema version (other values emit warning TFSSYNC2000)
presetsPaths:                       # directories of preset files (non-recursive *.yaml / *.yml)
  - ./presets                       # relative to this manifest's directory
defaults:                           # manifest-wide fallbacks
  project: MyProject                 # overridden by --project or TFS_PROJECT
  htmlProfile: inline-styled         # plain | default | inline-styled (preset overrides defaults)
fieldAliases:                       # optional readable names -> TFS field reference names
  priority: Microsoft.VSTS.Common.Priority
  storyPoints: Microsoft.VSTS.Scheduling.StoryPoints
items:
  - key: feat-sync                   # required unique key inside this manifest
    preset: base                     # optional single preset name (use preset extends for composition)
    type: Feature                    # required on create unless set by preset
    title: "Declarative work items"  # required on create
    descriptionMarkdown: |           # inline Markdown, rendered to System.Description
      ## Goal
      Sync work items from YAML.
    fields:                          # scalar overrides (strings, numbers, booleans)
      priority: 2                    # resolves to Microsoft.VSTS.Common.Priority
      System.ValueArea: Business     # raw TFS field reference names also work as-is
    tags: [automation]               # merged case-insensitively with preset tags
  - key: task-api
    parent: feat-sync                # links to another item in this manifest by key
    preset: backend-task
    title: "Implement the REST client"
    descriptionFile: ./docs/api.md   # alternative to descriptionMarkdown; mutually exclusive
    fields:
      priority: 1                    # overrides priority: 2 from backend-task preset
      storyPoints: 5                 # resolves to Microsoft.VSTS.Scheduling.StoryPoints
  - key: task-existing
    id: 1234                         # update existing work item #1234 instead of creating one
    parentId: 5678                   # link to existing TFS item #5678; mutually exclusive with parent
```

Notes on fields & Markdown:

- `descriptionMarkdown` and `descriptionFile` always write to `System.Description`. For `Bug`
  templates that display `Microsoft.VSTS.TCM.ReproSteps`, set it explicitly under `fields`.
- Markdown is parsed with Markdig (`UseAdvancedExtensions()` — CommonMark + GFM tables, task
  lists, fenced code, blockquotes). `<style>`, `<script>`, and `on*` attributes are stripped;
  local image links are kept as-is and not uploaded as TFS attachments.
- User fields such as `System.AssignedTo` are passed as strings in whatever format your TFS
  server expects (display name, `DOMAIN\user`, or email).

### Field aliases

Instead of repeating long TFS reference names like `Microsoft.VSTS.Common.Priority` on every
work item, you can define `fieldAliases` in presets and/or at the top level of `manifest.yaml`
(`alias: Reference.Name`):

- **Where to define**: in any preset file (`fieldAliases:`) and/or at the root of
  `manifest.yaml` (`fieldAliases:`).
- **Inheritance & override**: aliases are inherited across preset `extends` chains
  case-insensitively (later parents and child presets override earlier ones), and manifest-level
  `fieldAliases` override aliases from presets.
- **Canonical merge**: alias keys inside `fields:` are expanded to their target TFS reference
  names *before* field layers are merged. For example, if a preset sets `priority: 2` and a
  manifest item sets `Microsoft.VSTS.Common.Priority: 1`, both target the same field and resolve
  to `1`. Any key not found in `fieldAliases` is passed through unchanged.
- **Restrictions**:
  - Aliases cannot target `System.Title`, `System.Description`, or `System.Tags` (use the
    dedicated top-level item properties `title`, `descriptionMarkdown`/`descriptionFile`, and
    `tags` instead).
  - Declaring both an alias and its target reference name in the same `fields:` block (for
    example, both `priority` and `Microsoft.VSTS.Common.Priority`) fails validation.

### Preset inheritance

Each directory in `presetsPaths` is scanned at its top level for `*.yaml` and `*.yml` files;
duplicate `name:` declarations across files fail validation. In the snippets below, `base` is
simply a user-defined preset `name:` — not a reserved keyword.

`presets/base.yaml`:

```yaml
name: base                       # how manifests and extends: refer to this preset
htmlProfile: inline-styled       # optional HTML profile (overrides defaults.htmlProfile)
fieldAliases:                    # optional readable names, inherited through extends
  area: System.AreaPath
  iteration: System.IterationPath
fields:                          # optional field defaults, merged left-to-right
  area: MyProject
  iteration: MyProject
tags: [tfssync]                  # optional tags, deduplicated case-insensitively
```

`presets/backend-task.yaml`:

```yaml
name: backend-task               # the preset a manifest item selects via preset:
extends: base                    # scalar or list; parents apply left-to-right
workItemType: Task               # optional default type for items using this preset
fieldAliases:
  priority: Microsoft.VSTS.Common.Priority
fields:
  priority: 2                    # resolves to the canonical reference name
tags: [backend, dotnet]
```

Merged result of `backend-task` (what items selecting it inherit):

```yaml
name: backend-task
workItemType: Task
htmlProfile: inline-styled
fieldAliases:
  area: System.AreaPath
  iteration: System.IterationPath
  priority: Microsoft.VSTS.Common.Priority
fields:
  System.AreaPath: MyProject
  System.IterationPath: MyProject
  Microsoft.VSTS.Common.Priority: 2
tags: [tfssync, backend, dotnet]
```

Merge precedence:

- **Scalars (`workItemType`, `htmlProfile`)**: child preset wins over parents; manifest item
  `type` wins over the preset.
- **`fields`**: matched case-insensitively after expanding `fieldAliases`; later parents and
  child presets override earlier ones, and item `fields` override the merged preset. Top-level
  fields (`System.Title`, `System.Description`, `System.Tags`) are controlled by item properties
  and ignored if placed in `fields`.
- **`tags`**: combined across parent presets, child preset, and manifest item, deduplicated
  case-insensitively while preserving first-seen casing.

### HTML profiles

| Profile | Behaviour |
| --- | --- |
| `plain` | Sanitized Markdown HTML with no wrapper or inline styles. |
| `default` | Sanitized HTML wrapped in a `<div class="tfs-description-content">` container. |
| `inline-styled` | Wrapped HTML plus compact inline styles for tables, code blocks, and blockquotes so formatting survives the TFS Web UI without admin CSS. |

### Validation

Validation produces stable machine-readable codes (`TFSSYNC1xxx` errors block `apply`;
`TFSSYNC2xxx` warnings do not). See [docs/validation-codes.md](docs/validation-codes.md) for the
full code reference.

## Development

Requires [.NET 10 SDK](https://dotnet.microsoft.com/download) (`10.0.1xx`, pinned by
`global.json`):

```bash
git clone [https://github.com/fasterfish/TfsSync.git](https://github.com/fasterfish/TfsSync.git) && cd TfsSync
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
