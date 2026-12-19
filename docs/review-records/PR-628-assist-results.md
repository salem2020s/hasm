# Issue 628 (3.8C S5 tracking UI): integration assist results (2026-12-09)

Scope: assist only; no source or test file edited; no PR opened. Branch `chatgpt/s5-tracking-ui` head `d51b1aff`, merged with `origin/main` `50ad24ce` in a throwaway worktree (merge commit `f06b9704`, local only, NOT pushed).

## Merge
`git merge origin/main`: clean, no conflicts (branch 18 ahead, ~300 behind).

## Results on the merged tree (src/frontend)
* npm ci: OK. `npm run typecheck` (web, api-client, ui, e2e): pass. `npm run build`: pass.
* `node tools/verify/check-qa.js`: OK. `node tools/verify/check-docs.js`: passed.
* vitest: web 2820 passed, 5 failed (4 files); api-client 114 passed; ui 442 passed.
* Tauri compilation check: NOT RUN. Playwright: no stock-document/stocktake smoke spec exists in `src/frontend/e2e`; browsers not installed here: NOT RUN.

## Failing tests (owned by S5 branch, not edited)
1. `stockBalances.test.tsx` "loads tracking only on opening the tab..." and "opens a lot trace...": `TypeError: api.getStockTrackingSettings is not a function` (StockTrackingBalances.tsx:167). The test `setup` mocks do not provide `getStockTrackingSettings`.
2. `workbookTabRegister.test.ts` "StockBalances: tab ids, order and gating": received extra tab `tracking`; the register in the test lacks it.
3. `messages.test.ts` "defines every literal translation key": literal prefix `stock.tracking_editor.` (StockTrackingEditor.tsx:70 builds keys with `"stock.tracking_editor." + name`) is not a defined key; use literal keys.
4. `numberPolicy.test.ts` private number formatting guard flags `./pages/StocktakeTrackingEditor.tsx` (`q.toFixed(10)`, line 24); use the central number module.

## Missing before a PR
* Fix the 5 failures above, then rerun the full suite.
* AR RTL and EN LTR screenshots at 1920x1080, 1366x768, 960x600 for StockBalances tracking tab, StockDocuments and Stocktakes tracking editors (not captured: screens fail tests and no browsers installed here).
* Design-fidelity evidence per docs/DESIGN-FIDELITY-DOD.md (traceability, reference vs production side by side).
* Merge `origin/main` into the branch (clean) and re-run gates on the final head; independent review record.
