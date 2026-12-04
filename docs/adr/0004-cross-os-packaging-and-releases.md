# ADR-0004: Cross-OS Packaging, Container Images & Release Automation

- **Status**: Accepted (Autonomous - Pending Review)
- **Date**: 2026-12-04
- **Phase**: Phase 6

## Context
`tfssync` is a single console executable shipped as Windows (`.zip`) and Linux (`.tar.gz`) artifacts plus Linux and Windows container images hosted on GHCR, all produced by GitHub Actions. Windows cannot run Linux containers and vice versa, so builds must be native per OS, and Windows Nano Server images cannot be built from Linux. The tool has no native dependencies; its libraries (`Markdig`, `YamlDotNet`, `Spectre.Console`) are ordinary managed assemblies. We must choose a publish/container model that a solo maintainer can debug locally and that keeps CI minutes, image size, and release risk low.

The **primary distribution** is the standalone, self-contained, single-file executable: one `tfssync.exe` (Windows) or `tfssync` (Linux) file that requires neither Docker nor a preinstalled .NET runtime. Container images are a secondary convenience for teams that already run containerized agents.

## Options Considered
1. **Option A — Framework-dependent container images + self-contained single-file release archives**: Docker images run on the official `dotnet/runtime` images (Linux chiseled, Windows Nano Server); GitHub Releases ship self-contained single-file binaries per RID.
2. **Option B — Self-contained container images**: publish `--self-contained` per RID into `runtime-deps` (Linux chiseled) / Nano Server images, so containers need no shared runtime.
3. **Option C — Native AOT everywhere**: publish Native AOT single binaries (`PublishAot=true`) for `win-x64`/`linux-x64` and use minimal `runtime-deps`/`nanoserver` images.

## Evaluation Matrix (1–5, criteria from docs/SPEC.md)
| Criterion | Option A | Option B | Option C |
| :--- | :---: | :---: | :---: |
| Simplicity & Solo Maintainability | 5 | 4 | 2 |
| Performance & Memory | 4 | 4 | 5 |
| Code Cleanliness | 5 | 4 | 3 |
| Ecosystem Maturity | 5 | 5 | 3 |
| Cross-OS & Server/Cloud Compatibility | 5 | 5 | 3 |
| Extensibility | 4 | 4 | 2 |
| **Total** | **28** | **26** | **18** |

## Pros & Cons
- **Option A**: + standard base images (fast cached pulls, predictable OS patching), no trimming/AOT compatibility risk with `Spectre.Console`/`Markdig`/`YamlDotNet`, simplest multi-stage Dockerfiles, and the release archives are one standalone executable that needs no installed runtime; - container needs a matching .NET runtime (bundled in the image, so invisible to users).
- **Option B**: + fully self-contained containers; - larger images, duplicated runtime per image, `runtime-deps` plus self-contained publish adds build knobs for no user-visible gain.
- **Option C**: + smallest/fastest binaries; - reflection-heavy libraries and `System.Text.Json` source-gen interplay are fragile under AOT/trimming, longer, harder-to-diagnose builds; violates "zero warnings, solo maintainable" pragmatism.

## Decision
Use **Option A**.

### Update 2026-12-04 — Containers Dropped
Container images were **dropped** in favor of the standalone self-contained single-file binaries
(`win-x64` `.zip`, `linux-x64` `.tar.gz`, plus `SHA256SUMS.txt`). `Dockerfile.linux`,
`Dockerfile.windows`, `.dockerignore`, the CI image build, and the `publish-docker` job (with its
`packages: write` permission) were removed: the binaries already require neither Docker nor a
preinstalled .NET runtime, and maintaining two OS-specific images cost CI minutes and duplicate
runtime patching for no user-visible gain. The CI matrix now runs on `ubuntu-latest` and
`windows-latest` without any container steps.

### Containers (historical)
- `Dockerfile.linux`: `mcr.microsoft.com/dotnet/sdk:10.0` build stage -> `mcr.microsoft.com/dotnet/runtime:10.0-noble-chiseled` runtime, framework-dependent publish (`UseAppHost=false`), `USER $APP_UID` (non-root), `ENTRYPOINT ["dotnet", "tfssync.dll"]`.
- `Dockerfile.windows`: `sdk:10.0-windowsservercore-ltsc2022` build stage -> `runtime:10.0-nanoserver-ltsc2022` runtime, framework-dependent publish (`UseAppHost=false`), `ENTRYPOINT ["dotnet", "tfssync.dll"]`.
- Both copy `global.json`, `Directory.Build.props`, `Directory.Packages.props`, `.editorconfig`, and the two `src` `.csproj` files before `dotnet restore` to cache layers; `.dockerignore` excludes `bin/`, `obj/`, `tests/`, `docs/`, `.git/`, and secrets.
- Images are tagged `:<version>`/`:latest` (Linux) and `:<version>-windows`/`:latest-windows` (Windows) to avoid a colliding cross-OS manifest.

### CI & releases
- `ci.yml` runs an `ubuntu-latest`/`windows-2022` matrix: restore -> `dotnet format --verify-no-changes` -> Release build -> offline tests (`Category!=Integration`) -> native Docker image build. No pushes.
- A separate `publish-smoke` job publishes the `linux-x64` and `win-x64` single-file executables with `IncludeNativeLibrariesForSelfExtract=true` and `PublishDocumentationFile=false`, asserts the output contains exactly one file, then runs `--help` and `validate examples/manifest.yaml` against the standalone binary.
- `release.yml` triggers on tags `v*.*.*`, validates SemVer, gates on format/build/test, publishes self-contained single-file `win-x64` (`.zip`) and `linux-x64` (`.tar.gz`) with `-p:Version=<tag>`, `IncludeNativeLibrariesForSelfExtract=true`, `PublishDocumentationFile=false`, and `PublishTrimmed=false`, then pushes GHCR images and creates a GitHub Release with `SHA256SUMS.txt` and generated release notes.
- Windows container images are built on `windows-2022` because `Dockerfile.windows` targets `ltsc2022`, while `windows-latest` is Windows Server 2025; Linux images on `ubuntu-latest`.

## Consequences
- Positive: one Dockerfile per OS with no cross-OS tricks; each release archive is a single standalone executable requiring neither Docker nor .NET; reproducible release artifacts; GHCR tags are unambiguous per OS.
- Trade-offs / Risks: Windows image builds are slow (~GB base layers) and CI-only reproducible; Docker images depend on Microsoft's monthly runtime image patches, so images should be rebuilt on a schedule or per release.
