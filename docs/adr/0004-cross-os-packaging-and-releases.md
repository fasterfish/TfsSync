# ADR-0004: Cross-OS Packaging, Container Images & Release Automation

- **Status**: Accepted (Autonomous - Pending Review)
- **Date**: 2026-12-04
- **Phase**: Phase 6

## Context
`tfssync` is a single console executable shipped as Windows (`.zip`) and Linux (`.tar.gz`) artifacts plus Linux and Windows container images hosted on GHCR, all produced by GitHub Actions. Windows cannot run Linux containers and vice versa, so builds must be native per OS, and Windows Nano Server images cannot be built from Linux. The tool has no native dependencies; its libraries (`Markdig`, `YamlDotNet`, `Spectre.Console`) are ordinary managed assemblies. We must choose a publish/container model that a solo maintainer can debug locally and that keeps CI minutes, image size, and release risk low.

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
- **Option A**: + standard base images (fast cached pulls, predictable OS patching), no trimming/AOT compatibility risk with `Spectre.Console`/`Markdig`/`YamlDotNet`, simplest multi-stage Dockerfiles, releases still need no installed runtime; - container needs a matching .NET runtime (bundled in the image, so invisible to users).
- **Option B**: + fully self-contained containers; - larger images, duplicated runtime per image, `runtime-deps` plus self-contained publish adds build knobs for no user-visible gain.
- **Option C**: + smallest/fastest binaries; - reflection-heavy libraries and `System.Text.Json` source-gen interplay are fragile under AOT/trimming, longer, harder-to-diagnose builds; violates "zero warnings, solo maintainable" pragmatism.

## Decision
Use **Option A**.

### Containers
- `Dockerfile.linux`: `mcr.microsoft.com/dotnet/sdk:10.0` build stage -> `mcr.microsoft.com/dotnet/runtime:10.0-noble-chiseled` runtime, framework-dependent publish (`UseAppHost=false`), `USER $APP_UID` (non-root), `ENTRYPOINT ["dotnet", "tfssync.dll"]`.
- `Dockerfile.windows`: `sdk:10.0-windowsservercore-ltsc2022` build stage -> `runtime:10.0-nanoserver-ltsc2022` runtime, framework-dependent publish, `ENTRYPOINT ["tfssync.exe"]`.
- Both copy `global.json`, `Directory.Build.props`, `Directory.Packages.props`, `.editorconfig`, and the two `src` `.csproj` files before `dotnet restore` to cache layers; `.dockerignore` excludes `bin/`, `obj/`, `tests/`, `docs/`, `.git/`, and secrets.
- Images are tagged `:<version>`/`:latest` (Linux) and `:<version>-windows`/`:latest-windows` (Windows) to avoid a colliding cross-OS manifest.

### CI & releases
- `ci.yml` runs a `ubuntu-latest`/`windows-latest` matrix: restore -> `dotnet format --verify-no-changes` -> Release build -> offline tests (`Category!=Integration`) -> native Docker image build. No pushes.
- `release.yml` triggers on tags `v*.*.*`, validates SemVer, gates on format/build/test, publishes self-contained single-file `win-x64` (`.zip`) and `linux-x64` (`.tar.gz`) with `-p:Version=<tag>`, `PublishTrimmed=false`, then pushes GHCR images and creates a GitHub Release with `SHA256SUMS.txt` and generated release notes.
- Windows container images are built on `windows-latest` (Nano Server cannot be built elsewhere); Linux images on `ubuntu-latest`.

## Consequences
- Positive: one Dockerfile per OS with no cross-OS tricks; reproducible release artifacts; users need no .NET runtime for release archives; GHCR tags are unambiguous per OS.
- Trade-offs / Risks: Windows image builds are slow (~GB base layers) and CI-only reproducible; Docker images depend on Microsoft's monthly runtime image patches, so images should be rebuilt on a schedule or per release.
