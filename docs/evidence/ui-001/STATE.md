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
