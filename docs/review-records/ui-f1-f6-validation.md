# Validation record: codex/ui-f1-f6 (F-1 to F-6, V-56)

Executor: Claude validation executor (read-only on Codex work). Date 2026-12-13. Tested SHA: `ba9d949a1d74edf3dfef60acab849b856e6f9e9f` (remote head of `codex/ui-f1-f6`, confirmed by fetch). Detached worktree, `npm ci` from lockfile. Browser: pre-installed Chromium 1243 via a private browsers dir (symlink 1194 -> 1243, `--trace off`). Base for comparison: `origin/main` d17bdfe1 (merge-base eb84fec0; main differs from merge-base only in `errorCodes.test.ts`). This is a functional/source/browser (mock) validation only: no design-fidelity inspection, no real-backend, no native evidence.

## Codex evidence recovered
`docs/QA/design-fidelity-audit/evidence/ui-f1-f6/`: README, screenshots (AR/EN x 3 sizes) for navigation, information panel, cash voucher; measurements JSON/JSONL. It records NO test-gate results. Nothing is reused; every gate below was run fresh on the exact SHA.

## Gates
| # | Gate | Result |
|---|---|---|
| 1 | typecheck (web, api-client, ui, e2e) | PASS |
| 2a | unit packages/api-client | PASS 118/118 |
| 2b | unit packages/ui | FAIL 440 pass / 4 fail (444) |
| 2c | unit apps/web | FAIL 2900 pass / 4 fail (2904) |
| 3 | production build | PASS |
| 4 | check-qa.js / check-docs.js | PASS / PASS. Roadmap consistency check: NOT RUN (no such script found in tools/verify, scripts or workflows) |
| 5 | geometry (`playwright.geometry.config.ts`) | FAIL 18 pass / 6 fail (24) |
| 6 | default Playwright smoke | PASS 344/344 |
| 7 | QA suite (`playwright.qa.config.ts`, 921 tests incl. import, workbook, axe, tool-column, record-header, F-2/F-3 specs) | FAIL 900 pass / 21 fail (reproduced on rerun) |
| 8 | Tauri `cargo check --locked` (src/desktop/src-tauri) | PASS. Full bundle/installer build NOT RUN. No desktop files changed by the branch |

## Defects (all absent on origin/main: the same unit file and 5 QA spec files pass there, 27+21 unit and 126 QA tests; so branch regressions, not infrastructure)
1. DF-03 geometry pin (6 tests: journal/accounts/commercial, ar+en, 1920x1080): `content.w pinned at 1680, measured 1738`. Cause: F-1 nav 240 -> 182 gives +58 px. Codex states pins were left intact; the pin needs an owner/lead decision (protected geometry) or the implementation must hold the cap.
2. Same +58 px in stale expectations: `e2e-qa/calculator.spec.ts:55` (4 tests, journal docked calculator; expects workspace-main 1354/800/578, now 1412/858/578), `e2e-qa/fieldSizing.spec.ts:78` (2 tests, ar+en 1366x768 journal header, description width: expected <=2 diff, got 58), `e2e-qa/journalEditor.spec.ts` (3 tests: ar/en 1366x768 line overflow measure; en 960x600 resize `journal fits at 1280x720` grid wrap overflows `.jrn-grid-wrap`, line 159).
3. `packages/ui/src/WorkspaceAdaptive.test.tsx:205` (2 tests) and drawer-order test (2 tests): at width 780 expects navMode compact, gets full (182 + 560 fits); `drawer-toggle` testid absent. Test constants not updated for navFull 182.
4. `apps/web/src/workbookTabRegister.test.ts:66` (4 tests: CommercialDocuments, StockDocuments, Stocktakes, CashVouchers): F-2 adds a `history` tab; register rows in the test not updated (received `[lines, links]`, expected `[lines, links, history]`; the register guard exists to force an explicit register change).
5. `e2e-qa/fileMenu.spec.ts:54` (8 tests, ar/en x 4 sizes): after File > Import data, `getByLabel('Data type')` not visible within 5 s although URL assertion is after it; the page snapshot shows the shell without the import screen. Probable cause: navigation/tab-persistence (F-1/F-6) interaction with the import route; root cause not isolated.
6. `e2e-qa/partyInventoryFieldGeometry.spec.ts:110` (4 tests, party and negative-stock, ar+en 960x600): field `pty-name`/`neg-note` width below the minimum (>=255 expected); caused by the changed 960x600 editor/tool geometry (likely F-3/F-1 interplay).

Items 2-4 are stale tests/expectations following the intended F-1/F-2 changes (Codex to update tests, with the register and pin decisions recorded); items 1, 5 and 6 need an implementation or approved-baseline decision. No test was weakened or skipped by the executor.

## NOT VERIFIED
Roadmap consistency check (no tool found); Tauri installer/bundle build and native Windows; real-backend/fullstack (`e2e-fullstack`); design fidelity against approved references (screenshots not inspected here); hosted CI on this SHA. The new F-2/F-3 specs were part of the QA run: those not listed above passed.
