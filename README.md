# TfsSync

`tfssync` is a .NET 10 command-line tool that declares, validates, plans, and synchronizes
work item hierarchies (Epic → Feature → User Story → Task/Bug) on **self-hosted TFS /
Azure DevOps Server** and **Azure DevOps Services (Cloud)**.

Work items are described in a compact YAML manifest, styled with reusable cascading presets,
and documented in Markdown that is rendered to canonical TFS-friendly HTML.

- **Cascading YAML presets** — reuse base presets through `extends`, override per team or
  item type, with cycle detection and deterministic merges.
- **Deterministic planning** — `plan` prints the exact `CREATE` / `UPDATE` / `LINK` order
  before anything is sent, and `apply --dry-run` re-uses the same engine.
- **Parent-first sync** — flat items declare `parent` (another manifest key) or `parentId` (an
  existing TFS item); the planner orders parents first and the executor links them with
  `System.LinkTypes.Hierarchy-Reverse`; one failing branch never aborts the others.
- **Server + Cloud** — one REST client for both URL shapes, PAT or NTLM, `api-version=6.0`
  with typed errors, timeouts, and `Retry-After`/backoff retries.
- **Markdown → TFS HTML** — `Markdig` with sanitization (no `<style>` / `<script>`) and
  optional inline styles for tables, code blocks, and blockquotes.
- **Zero-warning build** — `TreatWarningsAsErrors`, `latest-all` analyzers, unit, CLI, and
  architecture tests.

## Requirements

- [.NET 10 SDK](https://dotnet.microsoft.com/download) (`10.0.1xx`, pinned by `global.json`)
- A TFS / Azure DevOps collection URL and, unless NTLM on Windows is used, a Personal Access
  Token with **Work Items (Read, write, & manage)** scope.

## Architecture

```text
TfsSync/
├── src/
│   ├── TfsSync.Core/
│   │   ├── Domain/           # Immutable models, validation codes, Result<T>
│   │   ├── Application/      # Presets, validation, HTML pipeline, sync engine, REST contract
│   │   └── Infrastructure/   # YamlDotNet loaders, Markdig, HttpClient + source-gen JSON
│   └── TfsSync.Cli/          # Spectre.Console.Cli commands + DI composition root
├── tests/
│   ├── TfsSync.Core.Tests/         # Domain, presets, HTML, REST, sync unit tests
│   ├── TfsSync.Cli.Tests/          # Command contracts & exit codes (offline)
│   ├── TfsSync.Architecture.Tests/ # NetArchTest boundary checks
│   └── TfsSync.Integration.Tests/  # Opt-in live E2E tests (offline by default)
├── docs/                    # SPEC.md, PLAN.md, PROGRESS.md, ADRs
├── examples/                # Runnable manifest + presets
├── Dockerfile.linux         # SDK build → Noble chiseled runtime, non-root
├── Dockerfile.windows       # Server Core build → Nano Server runtime
└── TfsSync.slnx
```

Data flows in one direction: `YAML → PresetResolver → ManifestValidator → SyncPlanner →
SyncExecutor → ITfsClient`. Markdown descriptions are canonicalized once, during planning,
so `plan` and `apply` always agree on the exact HTML that will be written.

## Distribution

Standalone, self-contained single-file binaries are the **primary distribution**. Download
`tfssync-v<version>-win-x64.zip` or `tfssync-v<version>-linux-x64.tar.gz`, extract it, and run the
single `tfssync.exe` / `tfssync` file. No Docker and no preinstalled .NET runtime are required:
`IncludeNativeLibrariesForSelfExtract=true` bundles the native runtime libraries and
`PublishDocumentationFile=false` keeps XML documentation out of the archive.

The Linux and Windows container images are a secondary option for teams that already run
containerized agents.

## Quick start

```bash
git clone <repository-url>
cd TfsSync
dotnet build TfsSync.slnx -c Release
```

Validate and preview the bundled example without contacting a server:

```bash
dotnet run --project src/TfsSync.Cli -- validate examples/manifest.yaml
dotnet run --project src/TfsSync.Cli -- plan examples/manifest.yaml
dotnet run --project src/TfsSync.Cli -- apply examples/manifest.yaml --dry-run
```

Sync against a collection (PAT is read only from the environment):

```bash
export TFS_URL="https://dev.azure.com/my-org/"
export TFS_PROJECT="MyProject"
export TFS_PAT="<token>"

dotnet run --project src/TfsSync.Cli -- apply examples/manifest.yaml
```

On Windows PowerShell use `$env:TFS_URL = "..."` and invoke the built executable at
`src/TfsSync.Cli/bin/Release/net10.0/tfssync.exe`.

## Configuration

| Variable | Purpose | Default |
| --- | --- | --- |
| `TFS_URL` | Collection base URL (`--url` overrides) | required |
| `TFS_PROJECT` | Default project (`--project` overrides) | manifest `defaults.project` |
| `TFS_PAT` | Personal Access Token for `pat` auth | — |
| `TFS_AUTH` | `none`, `pat`, or `ntlm` (`--auth` overrides) | `pat` when `TFS_PAT` is set, else `none` |
| `TFS_API_VERSION` | `api-version` query value (`--api-version` overrides) | `6.0` |

| Target | Example `TFS_URL` | Auth |
| --- | --- | --- |
| Azure DevOps Server / TFS | `https://tfs.company.local/tfs/DefaultCollection/` | `ntlm` (Windows domain) or `pat` |
| Azure DevOps Server behind proxies/Linux | `https://tfs.company.local/tfs/DefaultCollection/` | `pat` |
| Azure DevOps Services Cloud | `https://dev.azure.com/my-org/` | `pat` |

The base URL is normalized to a trailing `/`; both shapes resolve to
`{base}{project}/_apis/wit/workitems`. NTLM uses the current Windows identity and is only
available on Windows. PATs are never written to logs, URLs, or exception messages.

## CLI reference

```text
tfssync <command> [arguments] [options]
```

| Command | Description |
| --- | --- |
| `validate <manifest>` | Loads the manifest, resolves presets, and reports issues without network access. |
| `render-html <path> [--profile <plain\|default\|inline-styled>]` | Renders a `.md` file or every manifest description to canonical TFS HTML. |
| `plan <manifest> [--project <name>]` | Prints the parent-first `CREATE`/`UPDATE`/`LINK` tree. |
| `apply <manifest> [--project <name>] [--dry-run]` | Executes the plan parent-first, mapping created parent keys to their new IDs and linking external `parentId` items. |
| `inspect <id>` | Fetches a work item and prints its fields and relations. |

Connection options (`inspect`, `apply`): `--url <URL>`, `--auth <none\|pat\|ntlm>`,
`--api-version <VERSION>`. Flags always win over environment variables.

Exit codes are deterministic:

| Code | Meaning |
| --- | --- |
| `0` | Success |
| `1` | Runtime failure (TFS/HTTP error, failed branch, cancellation) |
| `2` | Invalid input, manifest, or configuration |

## Manifest & presets

```yaml
version: "1"
presetsPaths:
  - ./presets
defaults:
  project: MyProject
  htmlProfile: inline-styled
items:
  - key: feat-yaml-sync
    preset: base
    type: Feature
    title: "YAML-based Work Item Sync"
    descriptionMarkdown: |
      ## Goal
      Automate work item decomposition for TFS / Azure DevOps.
    tags: [automation]
  - key: task-client
    parent: feat-yaml-sync     # optional: key of another item in this manifest
    preset: backend-task
    id: 1234                   # optional: update an existing item instead of creating one
    title: "Implement the REST client"
    descriptionFile: ./docs/rest-client.md
    fields:
      Microsoft.VSTS.Common.Priority: 1
  - key: task-external
    parentId: 5678             # optional: link to an existing TFS work item directly
    type: Task
    title: "Track an external work item"
```

Top-level keys: `version` (must be `"1"`), `presetsPaths` (alias `presetPaths`), `defaults`
(`project`, `htmlProfile`), and `items`. Item keys: `key` (unique, required), `id`, `preset`,
`type`, `title`, `descriptionMarkdown` **or** `descriptionFile` (mutually exclusive), `fields`,
`tags`, and one optional parent reference: `parent` or `parentId` (mutually exclusive). `items`
is a flat list; declarations may appear in any order and the planner topologically sorts
parents before children while preserving YAML order as the tie-breaker. Description and preset
paths are resolved relative to the manifest file; `type` and `title` are required for items
that are created (`id` omitted).

### Presets

```yaml
name: backend-task
extends: base          # scalar or list; later parents win
workItemType: Task
htmlProfile: inline-styled   # plain | default | inline-styled
fields:
  Microsoft.VSTS.Common.Priority: 2
tags: [backend, dotnet]
```

Merge rules are deterministic: parents apply left-to-right, the child preset overrides its
parents, field names compare case-insensitively (first-seen spelling wins), and tags are
deduplicated case-insensitively while keeping first-seen casing. Cycles, duplicate preset
names, and unknown presets are reported as validation errors.

### HTML profiles

| Profile | Behaviour |
| --- | --- |
| `plain` | Sanitized Markdown HTML with no wrapper or inline styles. |
| `default` | Sanitized HTML wrapped in a `<div class="tfs-description-content">` container. |
| `inline-styled` | Wrapped HTML plus compact inline styles for tables, code blocks, and blockquotes so formatting survives the TFS Web UI without admin CSS. |

All profiles always strip `<style>` and `<script>`.

### Validation codes

Codes are stable and machine-readable. `TFSSYNC1xxx` are errors that block `apply`;
`TFSSYNC2xxx` are warnings.

| Code | Meaning |
| --- | --- |
| `TFSSYNC1000` | Invalid YAML or duplicate mapping key |
| `TFSSYNC1001` | Schema mismatch |
| `TFSSYNC1002` | Missing preset directory |
| `TFSSYNC1003` | Missing description file |
| `TFSSYNC1004` | Both `descriptionMarkdown` and `descriptionFile` |
| `TFSSYNC1005` | Unreadable description file |
| `TFSSYNC1006` | Unknown preset |
| `TFSSYNC1007` | Preset inheritance cycle |
| `TFSSYNC1008` | Duplicate preset name |
| `TFSSYNC1009` | Duplicate work item key |
| `TFSSYNC1010` | Missing/invalid required value |
| `TFSSYNC1011` | Both `parent` and `parentId` declared |
| `TFSSYNC1012` | Non-positive `parentId` |
| `TFSSYNC1013` | Unknown `parent` key |
| `TFSSYNC1014` | Self-parenting or parent cycle |
| `TFSSYNC2000` | Unsupported manifest version (warning) |
| `TFSSYNC2001` | Missing `defaults.project` (warning) |
| `TFSSYNC2002` | Empty manifest (warning) |

## Docker

Both images are framework-dependent builds on Microsoft's official runtime images, so they
behave identically to a local release build.

Linux (SDK build stage → `runtime:10.0-noble-chiseled`, runs as `$APP_UID`):

```bash
docker build -f Dockerfile.linux -t tfssync:local .
docker run --rm -v "$PWD/examples:/work" -e TFS_URL -e TFS_PAT \
  tfssync:local validate /work/manifest.yaml
```

Windows (Server Core build stage → `runtime:10.0-nanoserver-ltsc2022`):

```powershell
docker build -f Dockerfile.windows -t tfssync:local-windows .
docker run --rm -v "${PWD}\examples:C:\work" -e TFS_URL -e TFS_PAT `
  tfssync:local-windows validate C:\work\manifest.yaml
```

Windows containers require a Windows host in Windows-containers mode; `Dockerfile.windows`
targets `ltsc2022`, so build it on a Windows Server 2022 host (CI uses `windows-2022` because
`windows-latest` is Windows Server 2025). Linux images require a Linux/Windows Docker Desktop
Linux engine. Published images use the tags `:latest` / `:<version>` (Linux) and
`:latest-windows` / `:<version>-windows` (Windows).

## Development

```bash
dotnet format TfsSync.slnx --verify-no-changes
dotnet build TfsSync.slnx -c Release
dotnet test --solution TfsSync.slnx -c Release --filter "Category!=Integration"
```

Test tiers:

1. **Unit + architecture** (`TfsSync.Core.Tests`, `TfsSync.Architecture.Tests`) — offline,
   mocked `HttpMessageHandler`, domain invariants, and dependency-boundary checks.
2. **CLI contracts** (`TfsSync.Cli.Tests`) — commands, exit codes, and rendering against
   `examples/manifest.yaml`, fully offline.
3. **Live E2E** (`TfsSync.Integration.Tests`) — tagged `Category=Integration`, skipped unless
   `TFS_INTEGRATION_URL`, `TFS_INTEGRATION_PROJECT`, and `TFS_INTEGRATION_PAT` are set.

Architecture decisions live in `docs/adr/`; the roadmap and current status live in
`docs/PLAN.md` and `docs/PROGRESS.md`.

## CI & releases

- `.github/workflows/ci.yml` runs on `push` (`main`, `auto/**`) and pull requests with an
  `ubuntu-latest` + `windows-2022` matrix: restore, format verification, Release build,
  offline tests, and a native Docker image build. A separate `publish-smoke` job publishes the
  `linux-x64` and `win-x64` single-file executables, asserts each output is exactly one file, and
  runs `--help` plus `validate examples/manifest.yaml` against the standalone binary.
- `.github/workflows/release.yml` runs on tags matching `v*.*.*` after validating SemVer:
  - verifies format/build/tests on both OSes;
  - publishes one self-contained single-file executable per RID (no sidecar DLL or XML files),
    archived as `tfssync-v<version>-win-x64.zip` and `tfssync-v<version>-linux-x64.tar.gz`;
  - builds and pushes the Linux and Windows images to GHCR
    (`ghcr.io/<owner>/<repo>`), signing in with `GITHUB_TOKEN`;
  - creates a GitHub Release with generated notes, both archives, and `SHA256SUMS.txt`.

Cut a release by merging to `main` and pushing a tag:

```bash
git tag v0.1.0
git push origin v0.1.0
```

Verify downloaded assets with `sha256sum -c SHA256SUMS.txt` (`Get-FileHash` on Windows).

## License

[MIT](LICENSE)
