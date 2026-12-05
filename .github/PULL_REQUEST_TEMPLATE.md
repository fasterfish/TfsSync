## Summary

<!-- What changes, and why? Link related issues. -->

## Checklist

- [ ] `dotnet format TfsSync.slnx --verify-no-changes` passes.
- [ ] `dotnet build TfsSync.slnx -c Release` passes with zero warnings.
- [ ] `dotnet test --solution TfsSync.slnx -c Release --filter "Category!=Integration"` passes.
- [ ] `TfsSync.Architecture.Tests` pass (layering unchanged).
- [ ] `README.md`, `examples/`, `docs/`, and JSON schemas updated when user-facing behavior changed.
- [ ] No secrets, PATs, `.env` files, `bin/`, `obj/`, or logs included.
- [ ] New NuGet packages (if any) are covered by an approved ADR in `docs/adr/`.
