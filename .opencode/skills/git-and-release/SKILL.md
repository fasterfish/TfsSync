---
name: git-and-release
description: Git branching, Conventional Commits, secret scanning hygiene, and SemVer release tagging.
---

# Git & Release Hygiene

- **Commits**: Conventional Commits (`feat(core): ...`, `chore(tooling): ...`, `docs(adr): ...`, `ci(release): ...`).
- **Branch Protection**: Overnight autonomous runs operate on `auto/*` branches, never directly on `main`.
- **Pre-Commit Safety**: Never stage `.env`, `*.log`, `bin/`, `obj/`, or credentials.
- **Versioning**: Semantic Versioning (`v0.1.0`, `v1.0.0`). Pushing a `v*.*.*` tag triggers `.github/workflows/release.yml` automatically.
