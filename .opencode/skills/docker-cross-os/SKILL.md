---
name: docker-cross-os
description: Linux and Windows Dockerfiles, dual-OS GitHub Actions CI, and automated GitHub Releases + GHCR publishing.
---

# Cross-OS Docker, CI & Release Standards

## Dockerfiles
- Include `.dockerignore` excluding `bin/`, `obj/`, `.git/`, `.vs/`, `.idea/`, `logs/`, `tests/`, `docs/`, `.env*`.
- Copy `global.json`, `Directory.Build.props`, `Directory.Packages.props`, `TfsSync.slnx`, and `*.csproj` FIRST to cache `dotnet restore`.
- **`Dockerfile.linux`**:
  - Build: `mcr.microsoft.com/dotnet/sdk:10.0`
  - Runtime: `mcr.microsoft.com/dotnet/runtime:10.0-noble-chiseled` (or `runtime-deps:10.0-noble-chiseled` for self-contained), non-root `USER $APP_UID`.
- **`Dockerfile.windows`**:
  - Build: `mcr.microsoft.com/dotnet/sdk:10.0-windowsservercore-ltsc2022`
  - Runtime: `mcr.microsoft.com/dotnet/runtime:10.0-nanoserver-ltsc2022`.

## CI Workflow (`.github/workflows/ci.yml`)
- Trigger: `push` to `main` and `auto/**`, plus `pull_request`.
- Matrix: `ubuntu-latest` (`Dockerfile.linux`) and `windows-latest` (`Dockerfile.windows`).
- Steps: Checkout -> Setup .NET (`global.json`) -> `dotnet restore` -> `dotnet format --verify-no-changes` -> `dotnet build -c Release --no-restore` -> `dotnet test -c Release --no-build --filter "Category!=Integration"` -> `docker build`.

## Release Workflow (`.github/workflows/release.yml`)
- Trigger: `push` tags matching `v*.*.*` (e.g., `v0.1.0`).
- Permissions: `contents: write`, `packages: write`.
- Jobs:
  1. `publish-binaries` (matrix: `win-x64` on `windows-latest` -> `.zip`; `linux-x64` on `ubuntu-latest` -> `.tar.gz`): `dotnet publish src/TfsSync.Cli/TfsSync.Cli.csproj -c Release -r <rid> --self-contained true -p:PublishSingleFile=true -p:Version=<tag_without_v>`, upload artifacts.
  2. `publish-docker` (matrix: Linux + Windows): build & push tagged images (`<version>` + `latest`) to `ghcr.io/${{ github.repository }}` using `GITHUB_TOKEN`.
  3. `create-release`: download binaries, generate `SHA256SUMS.txt`, publish GitHub Release with `softprops/action-gh-release@v2` (`generate_release_notes: true`).
