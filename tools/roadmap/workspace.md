## Workspace and contextual assistance (W1-W4)
Owner-approved direction of 2026-11-30 (register OWNER-2026-11-30-WORKSPACE-LEARNING, D-285; plan and slice list in `docs/WORKSPACE-AND-LEARNING-PLAN.md`). W1-W4 are organisational labels of a UI workstream that runs alongside the numbered phases; they are not phases, do not renumber anything, and neither block nor depend on 3.15-3.27 or 4.x. Prerequisite: UI-1 (merged). Slices are written `W<n>-S<m>`.

| Workstream | Title | Release 1 | Risk | Migration implications |
|---|---|---|---|---|
| W1 | Workspace and design-system foundation (layout regions, Focus Mode, View menu, compact filters, optional columns, per-user preferences, tokens) | In | Medium | system 0043 for the per-user preference store (W1-S6), only after owner item P1; all other W1 slices none |
| W2 | Workspace utilities (status bar, Information Panel, widgets, presets, favorites/recents, calculator, personal notes) | Progressive | Medium (permission leakage, figure integrity) | none, except personal notes (owner item P2) and a low-stock threshold (owner item P3) |
| W3 | Contextual Learning Mode (offline, versioned AR/EN content for implemented modules) | In | Low (content correctness reviewed) | none |
| W4 | Lightweight guided walkthroughs (never execute sensitive operations) | After W3 is stable | Low | none |

* **Rules:** values shown in panels and widgets come only from authorized services; presets are presentation only; Learning Mode is fully offline (no external AI or API); one shared frontend for Web and Tauri; the Definition of Done above applies to every slice.
* **Excluded permanently (no phase, task, table or route):** HASM Academy, courses, curricula, exams/quizzes, progress tracking, student/instructor management, certifications, Training Sandbox, training companies, simulations, separate educational databases, learning-management functionality. There are no W5/W6 workstreams.
* **Follow-up (D-286), done by W1-S2 (D-288):** the interim Learning Mode header toggle was moved into the View menu entry "Learning Mode" and the header button removed.
* **W1-S3 compact filters and optional columns (D-292):** done on the journal list, trial balance, general ledger and financial statements. Shared `CollapsibleFilters`, `useColumnVisibility` and `ColumnChooser` in `packages/ui`; required columns, totals rows and reconciliation lines can never be hidden; hiding is display only (queries and exports unchanged, exports now always carry every column); choices persist through the interim device-local `PreferenceStore` (owner decision P1 server store not built) and are cleared at sign-out. W1-S4 extends it to the other screens.
* **W2-S1 status bar (D-289):** done. View menu checkbox "Status bar"; connection readiness (focus/visibility/network error only, no polling), company, base currency, edition, fiscal period and API version, each permission-gated; no backend change. Frontend build version and branch are intentionally not shown.
