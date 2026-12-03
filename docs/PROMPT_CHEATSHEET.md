# OpenCode Prompt Cheatsheet (Interactive & Overnight)

## Interactive Mode (Manual Phase-by-Phase)
Always start a fresh session (`/new`) for each phase to keep token usage minimal.

- **Phase 0**:
  `Read docs/PROGRESS.md, docs/PLAN.md (Phase 0 only), and skill dotnet10-standards. Execute Phase 0, verify format/build/tests, update docs/PLAN.md and docs/PROGRESS.md.`
- **Phase 1**:
  `Read docs/PROGRESS.md, docs/PLAN.md (Phase 1 only), and skill testing-and-arch. Execute Phase 1, verify format/build/tests, update docs/PLAN.md and docs/PROGRESS.md.`
- **Phase 2 / 3 / 4 / 6 — Step A (Design Gate)**:
  `Read docs/PROGRESS.md, docs/SPEC.md, docs/PLAN.md (Phase N only), and skill design-adr (+ relevant domain skill). Write the ADR and STOP for approval.`
- **Phase 2 / 3 / 4 / 6 — Step B (Implement)**:
  `ADR-000X is approved. Mark it Accepted, implement Phase N strictly per the ADR, add tests, run format/build/tests, update docs/PLAN.md and docs/PROGRESS.md.`
- **Phase 5 / 7**:
  `Read docs/PROGRESS.md, docs/PLAN.md (Phase N only), and relevant skills. Execute Phase N, verify format/build/tests, update docs/PLAN.md and docs/PROGRESS.md.`

## Overnight Autonomous Mode
Run from repo root in PowerShell:
```powershell
./scripts/run-overnight.ps1 -Model "deepseek/deepseek-chat" -Branch "auto/overnight-mvp" -Push
```
Check `logs/overnight-*.log` and `git log --oneline` in the morning.
