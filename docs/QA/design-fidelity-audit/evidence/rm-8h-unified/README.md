# RM-8h unified calculator evidence (issue 631, D-497)

Source: browser evidence only (Chromium on Linux, mock API, DSF 2). NOT real-backend, NOT native Windows/Tauri.

- `after/`: this branch (`e2e-qa/calculatorUnified.spec.ts`, 8/8 passed): AR and EN at 1920x1080, 1366x768, 960x600, states s0 none, s1 side dock, s2 side dock + Learning + Information Panel, s3 floating default; plus 390x844 phone drawer.
- `before/production/`: `main` (ed5a872) journal editor with Learning + Info + calculator (old bottom dock at 1920/1366, tool bay at 960), from `e2e-qa/toolColumn.spec.ts` with RM4_OUT.
- `measurements.json`: getBoundingClientRect measurements of every `after` sample.

Checklist (D-497)
| Requirement | Evidence | Result |
|---|---|---|
| Desktop has only side dock (default) and floating window; no bottom dock | s1/s2 screenshots, `workspace-bottom` count 0, menu has no bottom entry | pass (spec) |
| Side dock sits at the inline end (AR left, EN right), inside the tool bay | spec geometry asserts | pass |
| Combined with Learning + Information Panel, essential controls visible, no page h-scroll | s2, `essentialVisible` | pass |
| Floating default does not cover Branch/Debit/Credit/Save (RM-8h-M2) | s3, spec | pass |
| State kept across switches, exact 0.1+0.2 | vitest + e2e | pass |
| Phone keeps the drawer | 390x844 | pass |

Inspected by the author: en-1366x768 s2 vs before combined; ar-960x600 s2 and s3. Observation: at ar-960x600 s3 the automatic floating default (at minimum size) partly covers the Description input (not an M2 essential field); Save, Branch, date and debit/credit stay clear. Independent design-fidelity review NOT done.
