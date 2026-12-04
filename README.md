# TfsSync

`tfssync` is a .NET 10 command-line tool that declares, validates, plans, and synchronizes
work item hierarchies (Epic → Feature → User Story → Task/Bug) on **self-hosted TFS /
Azure DevOps Server** and **Azure DevOps Services (Cloud)**. Work items live in a compact YAML
manifest, styled with reusable cascading presets, and documented in Markdown rendered to
canonical TFS-friendly HTML.

- **Cascading YAML presets** — inherit through `extends`, override per team or item type, with
  cycle detection and deterministic merges.
- **Deterministic, parent-first sync** — `plan` prints the exact `CREATE` / `UPDATE` / `LINK`
  order before anything is sent, and one failing branch never aborts the others.
- **Server + Cloud** — one REST client for both URL shapes, PAT or NTLM, with typed errors and
  `Retry-After`/backoff retries.

## Requirements

- [.NET 10 SDK](https://dotnet.microsoft.com/download) (`10.0.1xx`, pinned by `global.json`)
- A TFS / Azure DevOps collection URL and, unless NTLM on Windows is used, a PAT with
  **Work Items (Read, write, & manage)** scope.

## Quick start

```bash
git clone <repository-url> && cd TfsSync
dotnet build TfsSync.slnx -c Release

# Fully offline: validate, plan, and dry-run the bundled example
dotnet run --project src/TfsSync.Cli -- validate examples/manifest.yaml
dotnet run --project src/TfsSync.Cli -- plan examples/manifest.yaml
dotnet run --project src/TfsSync.Cli -- apply examples/manifest.yaml --dry-run
```

Standalone self-contained single-file binaries are the primary distribution: extract
`tfssync-v<version>-win-x64.zip` or `tfssync-v<version>-linux-x64.tar.gz` from GitHub Releases and
run the single executable; no Docker or preinstalled .NET runtime is required.

## TFS URL vs project

`TFS_URL` (or `--url`) is always the **collection/organization root** and never includes a
project name; the project is passed separately via `--project`, then `TFS_PROJECT`, then
`defaults.project`. Passing `https://dev.azure.com/org/project` is rejected with a clear error,
and any HTTP `404` repeats the reminder to point `--url` at the collection root.

```bash
# On-prem TFS / Azure DevOps Server — Windows identity (NTLM) or a PAT
export TFS_URL="https://tfs.local/tfs/DefaultCollection/"   # no project here
export TFS_PROJECT="MyProject"                               # project goes here
tfssync inspect 42 --auth ntlm                               # or: --auth pat + TFS_PAT=...

# Azure DevOps Services (Cloud) — PAT only
export TFS_URL="https://dev.azure.com/my-org/"               # organization only
export TFS_PAT="<token>"
tfssync inspect 42 --auth pat --project MyProject
```

PATs are never written to logs, URLs, or exception messages; both URL shapes normalize to a
trailing `/` and resolve to `{base}{project}/_apis/wit/workitems`.

## Configuration

| Variable | Purpose | Default |
| --- | --- | --- |
| `TFS_URL` | Collection/organization root (`--url` overrides) | required |
| `TFS_PROJECT` | Default project (`--project` overrides) | `defaults.project` |
| `TFS_PAT` | Personal Access Token for `pat` auth | — |
| `TFS_AUTH` | `none`, `pat`, or `ntlm` (`--auth` overrides) | `pat` when `TFS_PAT` is set, else `none` |
| `TFS_API_VERSION` | `api-version` query value (`--api-version` overrides) | `6.0` |

Flags always win over environment variables, which win over manifest defaults.

## CLI reference

| Command | Description |
| --- | --- |
| `validate <manifest>` | Loads the manifest, resolves presets, and reports issues without network access. |
| `render-html <path> [--profile <plain\|default\|inline-styled>]` | Renders a `.md` file or every manifest description to canonical TFS HTML. |
| `plan <manifest> [--project <name>]` | Prints the parent-first `CREATE`/`UPDATE`/`LINK` tree. |
| `apply <manifest> [--project <name>] [--dry-run]` | Executes the plan parent-first, mapping created keys to their new IDs and linking external `parentId` items. |
| `inspect <id>` | Fetches a work item and prints its fields and relations. |

Connection options (`inspect`, `apply`): `--url <URL>`, `--auth <none\|pat\|ntlm>`,
`--api-version <VERSION>`. Exit codes: `0` success, `1` runtime failure (TFS/HTTP error, failed
branch, cancellation), `2` invalid input, manifest, or configuration.

## Manifest & presets

Paths (`presetsPaths`, `descriptionFile`) are resolved relative to the manifest file's directory.
`items` is a flat list: declarations may appear in any order and the planner topologically sorts
parents before children, preserving YAML order as the tie-breaker.

```yaml
version: "1"                        # schema version; must be "1"
presetsPaths:                       # preset files or directories to load
  - ./presets                       # relative to this manifest's directory
defaults:                           # manifest-wide fallbacks
  project: MyProject                 # project; --project / TFS_PROJECT take precedence
  htmlProfile: inline-styled         # plain | default | inline-styled
fieldAliases:                       # optional readable names -> TFS field reference names
  priority: Microsoft.VSTS.Common.Priority
items:
  - key: feat-sync                   # unique logical key inside this manifest
    preset: base                     # optional preset name (see inheritance below)
    type: Feature                    # required on create unless the preset sets workItemType
    title: "Declarative work items"  # required on create
    descriptionMarkdown: |           # inline Markdown, rendered to TFS HTML
      ## Goal
      Sync work items from YAML.
    fields:                          # case-insensitive field overrides; win over the preset
      priority: 2                    # alias resolves to Microsoft.VSTS.Common.Priority
    tags: [automation]               # merged case-insensitively with preset tags
  - key: task-api
    parent: feat-sync                # parent = key of another item in this manifest
    preset: backend-task
    title: "Implement the REST client"
    descriptionFile: ./docs/api.md   # alternative to descriptionMarkdown; mutually exclusive
  - key: task-existing
    id: 1234                         # update this work item instead of creating one
    parentId: 5678                   # parentId = existing TFS id; mutually exclusive with parent
```

`key` is always required; `id` turns an item into an update and skips the create-only
`type`/`title` requirements. Declaring both description sources, both parent styles, or a
non-positive id is a validation error.

### Preset inheritance

Presets are ordinary YAML files inside `presetsPaths`. In the snippets below, `base` is a
user-defined preset `name:` — not a reserved keyword.

`presets/base.yaml`:

```yaml
name: base                       # how manifests and extends: refer to this preset
htmlProfile: inline-styled       # optional HTML profile for dependent items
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

The child overrides its parents, later parents override earlier ones, field names compare
case-insensitively (first-seen spelling wins), and tags dedupe case-insensitively keeping
first-seen casing. Item `type`, `fields`, and `tags` win over the merged preset.

`fieldAliases` maps short names to TFS field reference names. Aliases merge across `extends`
(later parents and the child win, case-insensitively), manifest-level aliases override preset
aliases, and alias keys in `fields` are resolved to their canonical names before merging, so
`priority` and `Microsoft.VSTS.Common.Priority` land in the same field. Aliases that target
`System.Title`, `System.Description`, or `System.Tags` are rejected, as is declaring both an
alias and its target in the same `fields` block.

### HTML profiles

| Profile | Behaviour |
| --- | --- |
| `plain` | Sanitized Markdown HTML with no wrapper or inline styles. |
| `default` | Sanitized HTML wrapped in a `<div class="tfs-description-content">` container. |
| `inline-styled` | Wrapped HTML plus compact inline styles for tables, code blocks, and blockquotes so formatting survives the TFS Web UI without admin CSS. |

All profiles always strip `<style>` and `<script>`.

### Validation codes

Codes are stable and machine-readable. `TFSSYNC1000–1010` cover YAML/schema, description,
preset, key, and required-value errors; `TFSSYNC1011–1014` cover parent-link errors (both parent
styles, non-positive id, unknown key, cycles); `TFSSYNC1015–1016` cover field alias errors (a
reserved target field, both an alias and its target in one `fields` block); `TFSSYNC2000–2002`
are warnings for an unsupported manifest version, a missing `defaults.project`, and an empty
manifest. Errors block `apply`.

## Development

```bash
dotnet format TfsSync.slnx --verify-no-changes
dotnet build TfsSync.slnx -c Release
dotnet test --solution TfsSync.slnx -c Release --filter "Category!=Integration"
```

Test tiers: **unit + architecture** (`TfsSync.Core.Tests`, `TfsSync.Architecture.Tests`, offline
with a mocked `HttpMessageHandler` and NetArchTest boundaries); **CLI contracts**
(`TfsSync.Cli.Tests`, commands/exit codes/rendering, offline); **live E2E**
(`TfsSync.Integration.Tests`, tagged `Category=Integration`, skipped unless
`TFS_INTEGRATION_URL`, `TFS_INTEGRATION_PROJECT`, and `TFS_INTEGRATION_PAT` are set).

## CI & releases

- `.github/workflows/ci.yml` runs on pushes to `main`, `auto/**`, `feat/**` and on pull requests
  with an `ubuntu-latest` + `windows-latest` matrix (restore, format, Release build, offline
  tests). A `publish-smoke` job publishes `linux-x64` and `win-x64`, asserts each output is
  exactly one file, then runs `--help` and `validate examples/manifest.yaml`.
- `.github/workflows/release.yml` runs on `v*.*.*` tags after validating SemVer: verifies
  format/build/tests on both OSes, publishes one self-contained single-file executable per RID
  (no sidecar DLL/XML files), and creates a GitHub Release with generated notes,
  `tfssync-v<version>-win-x64.zip`, `tfssync-v<version>-linux-x64.tar.gz`, and `SHA256SUMS.txt`.

Cut a release by merging to `main` and pushing a tag:

```bash
git tag v0.1.0
git push origin v0.1.0
```

Verify downloaded assets with `sha256sum -c SHA256SUMS.txt` (`Get-FileHash` on Windows).
Architecture decisions live in `docs/adr/`.

[MIT](LICENSE)
