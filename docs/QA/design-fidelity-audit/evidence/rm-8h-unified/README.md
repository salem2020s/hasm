# RM-8h unified calculator evidence (issue 631, D-497, D-498)

Source: browser evidence only (Chromium on Linux, mock API, DSF 2). NOT real-backend, NOT native Windows/Tauri.

- `after/` (32 images): this branch, `e2e-qa/calculatorUnified.spec.ts` (8/8): AR and EN at 1920x1080, 1366x768, 960x600; states s0 none, s1 side dock, s2 side dock + Learning/Information Panel, s3 floating window chosen EXPLICITLY (user choice, may overlap), s4 AUTOMATIC floating default after reload (D-498: floating at 1920/1366, side-dock fallback at 960x600); plus the 390x844 phone drawer.
- `before/production/` (6 images): `main` (ed5a872) journal editor combined state (old bottom dock at 1920/1366, tool bay at 960), from `e2e-qa/toolColumn.spec.ts` with RM4_OUT.
- `measurements.json`: getBoundingClientRect measurements of every `after` sample.

Checklist
| Requirement | Evidence | Result |
|---|---|---|
| Desktop has only side dock (default) and floating window; no bottom dock (D-497) | s1/s2, `workspace-bottom` count 0, menu has no bottom entry | pass (spec) |
| Side dock at the inline end (AR left, EN right) inside the tool bay | geometry asserts | pass |
| Combined with Learning + Information Panel, essentials visible, no page h-scroll | s2 | pass |
| Automatic floating default clears Description, Branch, Debit/Credit, Save at 1920 and 1366 (ungated asserts) | s4-automatic-floating | pass |
| Automatic default that cannot clear them opens the side dock (960x600, D-498) | s4-automatic-docked-fallback | pass |
| Explicit floating choice may overlap (user responsibility) | s3 at 960 | as designed |
| State kept across switches, exact 0.1+0.2 | vitest + e2e | pass |
| Phone keeps the drawer | 390x844 | pass |

All 32 `after` and 6 `before` images were opened and inspected by the author. Observations (not blocking, recorded):
- Floating window at its smallest size (EN/AR 1366 and 1920 s3/s4) clips the "History and precision" summary at the bottom edge (Low; the History control is secondary).
- Explicit floating at 960x600 (s3) covers Description and, in EN, the page title and the Back button: allowed as a user choice; the automatic default never does this.
- The automatic floating window at 1366 covers the Account and Line-description cells of the lines table (not in the essential set).
- Information Panel in the combined state at 1920/1366/960 shows only part of its table because the column scrolls (as before).
Independent design-fidelity review NOT done by this author.
