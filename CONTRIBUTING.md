# Contributing to TfsSync

Thanks for contributing. This project is solo-maintained; small, focused pull requests are easiest
to review.

## Prerequisites

- .NET 10 SDK (`10.0.1xx`), pinned by [`global.json`](global.json).
- No TFS server is required for development, tests, or `validate` / `apply --dry-run`.

## Read the engineering contract first

[`AGENTS.md`](AGENTS.md) is binding: layering (`Domain` → `Application` → `Infrastructure` → `Cli`),
secrets hygiene, write-back, diffing, HTML, and the stage-by-stage lifecycle. Changes that affect the
manifest schema, CLI behavior, architecture, or dependencies need an ADR in [`docs/adr/`](docs/adr/).

## Verify locally

Run the full gate before opening a pull request:

```bash
dotnet format TfsSync.slnx --verify-no-changes
dotnet build TfsSync.slnx -c Release
dotnet test --solution TfsSync.slnx -c Release --filter "Category!=Integration"
```

Live tests use `Category=Integration` and auto-skip unless `TFS_INTEGRATION_*` is set.

## Commits and pull requests

- Use [Conventional Commits](https://www.conventionalcommits.org/) (`feat(core): ...`,
  `fix(cli): ...`, `docs(adr): ...`, `ci(release): ...`).
- Keep changes minimal and consistent with surrounding code; no warnings are acceptable.
- Update `README.md`, `examples/`, schemas, and `docs/` when user-facing behavior changes.
- Never commit `.env`, PATs, credentials, `bin/`, `obj/`, or logs.

## Dependencies

New or replaced NuGet packages require an approved ADR. Approved libraries are listed in
[`AGENTS.md`](AGENTS.md).
