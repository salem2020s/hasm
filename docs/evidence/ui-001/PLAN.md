# T-UI-001 plan: UI fidelity closure

Base `origin/main` e1da17897, branch `claude/ui-001`, worktree `/home/user/wt/ui`. Cloud-owned (Codex is not a dependency). Rule: items already satisfied on main are preserved, not redone; each is re-verified with a fresh run on this base. Verification is browser (mock API, production bundle) only; native Windows/Tauri and real-backend evidence are separate and NOT part of this task. Baselines and `known-gaps.json` are never changed here; pins need the owner label (recorded as requests).

Requirement sources opened: `docs/QA/design-fidelity-audit/REMEDIATION-ROADMAP.md` (RM-5, RM-8 rows), `RM-8-READY-2026-12-14.md`, `evidence/ui-f1-f6/README.md` (F-1..F-6), `evidence/rm-8-dec14/README.md`, R3 lab references (`docs/design-enhancement/...` per section 2 of the roadmap), `docs/DESIGN-FIDELITY-DOD.md`.

| # | Item | Approved requirement | Status on main (from the repository; re-verified in STATE.md) | Action |
|---|---|---|---|---|
| 1 | F-3 / RM-5-F3 Information Panel dynamic height, short heights | D-612 / ODR-2026-12-14-F-3: height from visible workspace, full content when it fits, keyboard-reachable end-of-content scrolling, Calculator reachable, remeasure on viewport/tool change | Implemented (`WorkspaceFrame`, `toolColumn.spec.ts` L3-CLIP and F-3 resize cases); independent review pending; short-height gaps "OPEN until verified" | Run toolColumn/calculator/workspace specs on this base, capture AR/EN x 3 sizes with Calculator + Info Panel, inspect, fix measured gaps |
| 2 | RM-8a-1 Stocktake, RM-8a-2 Stock documents, RM-8a-3 Commercial documents first paint | header, first complete row and action bar in S0..S2, 3 sizes, AR/EN | workbook specs on main; Wave 3 evidence | Re-run `workbookStocktake/Stock/Commercial`, record fresh numbers |
| 3 | RM-8a-4 Cash voucher editor | F-4 approved bilingual reference (`evidence/ui-f1-f6/cash-voucher-reference.html`, D-613); Q-UI-005 (standalone CV-REF artwork) OPEN | implemented against F-4 reference; production-only evidence otherwise | Re-run `workbookCash`; compare to the approved F-4 reference images; Q-UI-005 stays an owner question (not decided here) |
| 4 | RM-8b list first row at 960x600 | full first data row visible in S0 and S2, AR/EN | chart, parties, import history OK; stock balances and cheque register corrected per `evidence/rm-8-dec14` | Re-run `listFirstRow`, `chartFirstRow`; screenshots |
| 5 | RM-8d tab strip | active tab in view after resize/direction/text size, 3 sizes; tracked in the geometry gate (not `known-gaps.json`) | `tabStrip.spec.ts` (e2e-qa) and `check-tab-strip-run.cjs` exist | Re-run both |
| 6 | RM-8e R5-3b / R5-4a / R5-B6 | R5 tracker slices | merged per rm-8-dec14 | Re-run `quickAccessToolbar`, `pinnedCommands`, `paletteRefresh*`, `importFilters/Mapping`; R5-2b, R5-B3 reviewer queue, R5-B5 are API-blocked: recorded only |
| 7 | Scroll adoption (A11) | scroll regions keyboard reachable with accessible name (WCAG 2.2 AA) | All `<table>` in pages use `TableViewport`/`DataTable`; only InfoPanel/LearningPanel inline tables live inside a named scroll region | Run `axe.spec`, `workspaceScroll.spec`; add an audit if a gap is measured |
| 8 | SA-08 hosting header | hosting header applied by installer/Web host (T-SEC-003, 5.2 activation, AFTER WIN-006) | outside the frontend; needs real host | Recorded as NOT DONE here (belongs to T-SEC-003); no frontend change |

Order: 1, 7 (shared causes), 2, 4, 5, 3, 6; evidence under `docs/evidence/ui-001/`; owner requests listed in STATE.md.
