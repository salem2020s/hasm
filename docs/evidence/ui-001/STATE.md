# T-UI-001 state (branch claude/ui-001, base e1da17897)

Environment: Linux, Chromium 1243 via executablePath wrapper with --no-sandbox, `--trace off`; browser (mock API, production bundle) evidence only. Native Windows/Tauri and real-backend evidence: NOT VERIFIED (not part of this task).

## Fresh runs on this base (all executed here)
| Check | Result |
|---|---|
| `npm run typecheck` (frontend, incl. e2e) | pass |
| `npm test` (vitest, all workspaces) | 173 files / 2909 tests pass (+ 4 files / 118 tests in the second workspace) |
| `node tools/verify/check-qa.js` | OK |
| `qa:screens` toolColumn.spec (incl. L3-CLIP, F-3 resize, nav/tool widths) | 47 passed |
| QA batch: workbook Stocktake/Stock/Commercial/Cash, listFirstRow, chartFirstRow, tabStrip, workspaceScroll, axe, calculator, calculatorUnified, recordHeaderParity, quickAccessToolbar, pinnedCommands, shellHeight, workspace | 346 passed |
| QA batch for screenshots: workbook x4, tabStrip, listFirstRow, chartFirstRow | 162 passed |
| Geometry gate `test:geometry` + `check-run.cjs` | 24 passed, executed-run check OK |
| Tab-strip 12 cases + `check-tab-strip-run.cjs` | 12 passed, check OK |
| `known-gaps.test.js` | 18 pass |
| Whole Playwright smoke suite (`e2e/`) | 344 passed |

## Items
See PLAN.md. Status per item and evidence are appended below as completed.
| axe spec after making `scrollable-region-focusable` blocking by rule id (this change, `e2e-qa/axe.spec.ts`) | 104 passed, no violation, baseline still empty |

## Item status (verified this run; "re-verified" = existing implementation passes fresh runs, preserved, not redone)
| Item | Status | Evidence |
|---|---|---|
| 1 F-3 / RM-5-F3 Information Panel height | RE-VERIFIED: 20 F-3/L3-CLIP cases + 47 toolColumn cases pass (full panel when it fits, named keyboard scroll region with Home/End at short heights, remeasure on resize and tool close, panel heading hidden below 680 px height so empty-state text is never cut). Screenshots opened: `rm4-f3/f3-{journal,accounts}-{ar,en}-{1920x1080,1366x768,960x600}.png` + `f3-measurements.jsonl`. Remaining short-height behaviour: at 960x600 with Calculator docked the panel shows about 3 rows and scrolls (by design of F-3); calculator hint line is reached by column scroll. Independent design-fidelity review still pending (not claimed). | `rm4-f3/` |
| 2 RM-8a-1/2/3 | RE-VERIFIED in S2 (calculator + Learning + Info Panel) at 3 sizes AR/EN: header, first complete row and action bar visible (workbook specs pass). Screenshots opened (stocktake AR 960, commercial EN 960). Note: the stocktake AR 960 table header "الدفتري" is clipped at the inline-end edge: the table scrolls horizontally inside its named region (HorizontalScrollRail), not a defect of first paint. | `rm-8a-{1-stocktake,2-stock,3-commercial}/` |
| 3 RM-8a-4 cash voucher | RE-VERIFIED against the owner-approved F-4 reference (`evidence/ui-f1-f6/approved-voucher-*.jpg`, opened and compared: header, kind/account/date/reference, Lines/History tabs, sticky actions match). Q-UI-005 (standalone CV-REF artwork vs production-only evidence) stays an OWNER question: no visual-fidelity claim to non-existent artwork is made. | `rm-8a-4-cash/` |
| 4 RM-8b list first row | RE-VERIFIED (listFirstRow + chartFirstRow pass at 3 sizes) | specs |
| 5 RM-8d tab strip | RE-VERIFIED: 12 cases + executed-count check pass; already part of `ui-geometry.yml` on main; `known-gaps.json` untouched | geo logs |
| 6 RM-8e | R5-3b/R5-4a/R5-B4 re-verified by quickAccessToolbar, pinnedCommands, palette, import specs passing; R5-2b snapshot contract, R5-B3 reviewer queue, R5-B5 template are API-blocked (Claude backend), error-report cross-batch view lacks a verified API: recorded, not built | specs |
| 7 Scroll adoption (A11) | All data tables already use TableViewport/DataTable (static check: no unwrapped `<table>` outside the two Info/Learning panel tables, which sit inside the named panel scroll region). Gate strengthened: axe `scrollable-region-focusable` now blocks regardless of axe impact rating; 104 axe cases pass AR/EN at 1366x768 and 960x600. | axe.log |
| 8 SA-08 hosting header | NOT DONE: belongs to T-SEC-003 (AFTER T-WIN-006; installer/Web host, target validation); no frontend change possible | n/a |

## Owner requests / not done (never decided here)
- Q-UI-005 (CV-REF baseline): owner choice A (supply artwork) or B (production-only evidence).
- Protected geometry pins (`known-gaps.json`, DF-03 etc.) need the owner label; no pin or baseline was created or changed.
- Open Wave 3 follow-ups listed in `evidence/ui-f1-f6/README.md` (M2 cheque History columns at 1366, M3 Arabic notification preferences disclosure at 960x600, four Lows) are NOT in T-UI-001's list and untouched; they remain tracker rows there.
- NOT VERIFIED: native Windows/Tauri, real backend, independent design-fidelity review, hosted CI (no PR opened by instruction).
