---
name: design-adr
description: Workflow for designing complex features and writing compact ADRs scored against SPEC criteria before coding.
---

# Design-First & ADR Workflow

1. Read `docs/SPEC.md` (Section 5) and `docs/adr/0000-template.md`.
2. Identify the core technical decision for the current phase.
3. Evaluate 2–3 realistic options using only mainstream, mature .NET libraries/patterns.
4. Score each option (1–5) against all 6 criteria in `docs/SPEC.md`.
5. Keep each ADR concise (<= 75 lines). Concrete trade-offs only, zero filler.
6. Save as `docs/adr/NNNN-kebab-title.md`.
7. **Mode Check**:
   - **Interactive Mode**: Set `Status: Proposed`, output a 5-line summary, and STOP for user approval.
   - **Autonomous Mode (`[MODE: AUTONOMOUS]`)**: Select the best-scoring option, set `Status: Accepted (Autonomous - Pending Review)`, and immediately implement the phase strictly following the ADR.
