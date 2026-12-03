# HASM UI design implementation roadmap

Status: plan only (2026-12-02, D-362). Implements `docs/UI-UX-DESIGN-SPECIFICATION-v1.0.md` in bounded slices. It is a UI workstream that runs alongside the numbered phases like W1-W4: it does not renumber anything, does not change the accounting critical path (S4d and successors keep their order and priority), and no slice redesigns the whole application in one PR. Every slice: independent full-diff review, Web and Tauri build, Visual/Localization QA of touched screens at 1920x1080, 1366x768, 960x600 in AR and EN, exact-head CI, record in `docs/review-records/`.

## Verified starting state (main dbfa4ed0)
- Merged: W1-S1..S6 (regions, Focus Mode, View menu, compact filters, optional columns, text size/density, server-backed `PreferenceStore`, PR 328), W2-S1/S2/S4/S5/S6 (status bar, Information Panel, favorites, calculator, bottom region and widgets), W3 learning content, W4-S1 tour engine and offer, UI remediation slices up to D-361 (chart of accounts Editor View).
- Preferences: registry in `UserPreferenceRegistry` (system migration 0043 exists); no table change needed for new keys. Next free **system** migration number: **0045** (0044 = `personal_note`; no open PR holds 0045). Company migrations: not needed by this workstream except optional sort-key indexes (slice 4b).
- Open Audit 001 queue and PRs 401/406 (S4d accounting) are independent; UI slices must not touch posting code.
- Pagination assessment is PR 410 (open, docs). PAGINATION-1 starts from it.

## Slices

| # | Slice | Depends on | Size | Review / QA | Migration | Ready now |
|---|---|---|---|---|---|---|
| 1a | Design-system baseline: compare package tokens with UI-1 tokens, edit existing tokens only where approved, document table/heading no-wrap rule | UI-1 | S | UI review, contrast check, VQA | none | yes |
| 1b | Journal terminology alignment (spec section 14: catalogs, tour/lesson text, glossary; stable target ids) | owner item O-4 only for `fyc.*` (rest ready) | S | independent bilingual accounting reviewer, language QA, check-qa | none | yes |
| 2 | Adaptive Workspace hardening: width-driven folding of regions, simultaneous tools, state-preservation tests (unsaved input, filters, focus), wide panel | W1/W2 merged | M | VQA at 3 sizes with combined tool states, a11y | none | yes (after 1a) |
| 3 | Shared table, form and editor components in `packages/ui` (journal Option A as first consumer, Editor View) | 1a, 2 | M-L (split per component) | shared component tests, VQA | none | after 1a/2 |
| 4a | PAGINATION-1 backend: `Paged<T>`, unified `ListParameters`, tiebreaker tests, scoped totals for journal/cash lists, TryParse endpoints | PR 410 merged, owner item O-3 for sizes | M | accounting/security review (permission-scoped counts), real DB tests on 5433 | none | after PR 410 |
| 4b | Sort-key indexes / GL running-balance efficiency | 4a | M | DB-safety process, query-plan tests | company migration only with owner/DB-safety approval | no |
| 4c | Shared Pagination component + hook; page-size per-user preference (registry key); pilot screens: parties and stock documents (existing paging), then journal list | 3 (tokens), 4a for totals, O-3 | M | VQA RTL arrows, keyboard, export-semantics tests | none (registry entry only) | after 4a |
| 5 | Calculator redesign (compact, floating/docked, history, explicit insertion into the focused editable numeric field, validation untouched). Existing W2-S5 calculator stays until this ships | 2, 3 (field contract) | M | figure-integrity tests, keyboard/Numpad, VQA, a11y | none | after 2 |
| 6a | Four learning preferences: registry keys, migration of existing `workspace.panels.learning` and `workspace.tours`, View/preferences UI, all 16 combinations tested | W1-S6 (PR 328), owner items O-1, O-2 | M | security review, preference conflict/restart/offline tests | **no table migration** (registry entries); only if the implementer proves otherwise, system 0045 | implemented in the slice 6a PR (D-368): default OFF for new users APPROVED (owner directive); existing no-choice OFF, the explicit-true migration and O-2 decided under D-048, revertable, owner may override (see `docs/UI-SLICE-6A-LEARNING-PREFERENCES.md`); NOT MERGED |
| 6b | Educational content: bilingual lesson/field-help/validation entries with metadata (versions, sources, review record) for journal first | 1b, 6a | M per module | independent accounting AND editorial review per content version | none | after 1b |
| 7a | Assistant infrastructure: typed event bus, context snapshot, procedure engine, safe placement, pause/resume/skip/restart/dismiss; no mutation client imports (lint rule); lazy, no resources when off | 6a, W4-S1 | L (split engine / events / UI) | adversarial review, security review, perf tests | none | after 6a |
| 7b | Journal pilot (events from journal form controller, procedure, error explanations) | 7a, 6b, 3 | M | accounting-reviewed example, denied/read-only users on real authorization, revision-conflict tests | none | after 7a |
| 8 | Incremental module adoption (accounts, invoices, stock receipts, trial balance, then others from the package coverage matrix), one module per PR | 3, 4c, 7b as applicable | S-M each | per-module review and VQA | none | no |
| 9 | Independent production Visual QA and acceptance: full 16-combination matrix, tool combinations, Web + Tauri, AR/EN, accessibility, performance | all above (per milestone) | M | independent QA agent (audit-only), owner visual review | none | no |

## Order and adaptation
The owner order 1 to 9 is kept. Adaptations: 1 splits into 1a and 1b (independent, run in parallel); 4 splits into backend 4a, optional indexes 4b and frontend 4c because the backend contract must precede the visual control that shows "of n"; 6a precedes 7a (the assistant needs the settings); 6b content can start after 1b without the assistant. Slices 1a, 1b and 2 are dependency-ready now. Nothing here is scheduled ahead of S4d accounting work; UI slices use the UI agent capacity only.

## Gates repeated for every slice
No Critical/High finding; real backend tests where behavior touches the API; unsaved-state preservation test; no platform-specific gap between Web and Tauri; no change to accounting, posting, authorization or validation; exclusions of spec section 18 respected.
