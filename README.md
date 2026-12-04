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
| `plan <manifest> [--project <name>]` | Prints the parent-first
