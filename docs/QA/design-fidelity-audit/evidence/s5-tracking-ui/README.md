# S5 tracking UI evidence (issue 628, branch chatgpt/s5-tracking-ui)

Produced by a Claude assistant on ChatGPT's behalf. No source or test file was edited. Layer: browser with the in-memory mock API (`e2e/mockApi.ts` plus the stock and tracking routes in `capture.spec.ts`; production bundle and CSS; synthetic data). No real-backend and no native Windows/Tauri evidence is claimed.

Tested tree: ChatGPT head `09fea2cdeffb97d7da4fbecff80ee6e069a1fd65` merged with `origin/main` (`50ad24ce`, PR 681) as a clean merge commit `18aaac4f` (no conflicts). The evidence commit adds only this folder.

## Commands and results (src/frontend unless noted)
| Command | Result |
| --- | --- |
| `npm ci` | ok |
| `npm run typecheck` (workspaces + e2e) | pass, no errors |
| `npm test` (all workspaces) | web 169 files / 2826 tests; api-client 3 files / 114 tests; ui 26 files / 442 tests; all passed |
| `npm run build` | pass |
| `node tools/verify/check-qa.js` | check-qa OK |
| `node tools/verify/check-docs.js` | passed |
| Playwright capture (`capture.spec.ts`, Chromium 1243 from /opt/pw-browsers, 6 tests) | 6 passed, 48 screenshots, deviceScaleFactor 2 |

Not run: whole Playwright smoke suite, Tauri build, backend tests (left to CI).

## Design references
No approved reference screen for the tracking UI exists (no Revision 3/4/5 screen for lot/serial/expiry tracking was found); the requirements come from `docs/PHASE-3.8C-IMPLEMENTATION-PLAN.md` section S5 and `docs/COORDINATION.md` (i). Fidelity to a reference is therefore NOT claimable; the design gate stays open for the independent reviewer.

## Traceability (PHASE-3.8C-IMPLEMENTATION-PLAN S5)
| Requirement | Evidence |
| --- | --- |
| Tracking dialog/editor on stock document lines: lots with quantities, serials list, paste as plain text | stock-document-editor-gate-on, -serial-gate-on (lot and serial rows, paste box seen) |
| Stocktake tracking editor pattern | stocktake-editor-gate-on (lot rows with counted, book, variance) |
| Balance breakdown with expiry state; trace view | balances-tracking-gate-on, balances-trace-gate-on (valid / expiring soon / expired, corrected expiry, Pagination, DataTable) |
| Tracking settings (expiring-soon window), no new tab beyond the permission-gated tab | balances-tracking-gate-on (settings block, Save disabled until changed) |
| Gate OFF: tracked items not offered, no tracking controls | *-gate-off screenshots (the mock returns untracked items only; the tab is hidden without `company.stocktracking.view`) |
| Completeness indicator, submit blocked while incomplete | unit tests only (not in screenshots) |
| AR RTL / EN LTR, 3 sizes | 48 screenshots; `measurements.json` |
| No reservation column or badge (CT24) | none visible |

Gate OFF here is modelled by the server behaviour only (pickers list untracked items, the user lacks the tracking permission); the UI has no gate flag of its own.

## Screenshots
Files `{en|ar}-{WxH}-{screen}.png`; screens: balances-tracking-gate-on, balances-trace-gate-on, balances-gate-off, stock-document-editor-gate-on, stock-document-editor-serial-gate-on, stock-document-editor-gate-off, stocktake-editor-gate-on, stocktake-editor-gate-off.

HONEST COVERAGE: of the 48 files I opened and inspected 12 (listed below). The other 36 were NOT individually opened; they come from the same deterministic script, and `measurements.json` was checked programmatically (see D6). The independent reviewer must open all of them.

| File (opened) | Finding |
| --- | --- |
| en-1366x768-balances-tracking-gate-on | readable table, 3 expiry states, corrected-expiry note, settings and filters fit; Latin digits; no clipping |
| en-1366x768-balances-trace-gate-on | subject details, 3 movements, Pagination fine; no clipping |
| en-1366x768-stock-document-editor-gate-on | Save/Cancel visible (sticky bar); tracking editor layout poor, see D1 |
| en-1366x768-stock-document-editor-serial-gate-on | serial rows and paste box fine; D1 again |
| en-1366x768-stocktake-editor-gate-on | unit select clipped (D2); D1 |
| ar-1366x768-balances-tracking-gate-on | mirrored correctly, Latin digits, table readable; "PHONE-X" breaks mid-code (D5) |
| ar-1366x768-stock-document-editor-gate-on | mirrored, actions bar visible; D1 |
| en-960x600-balances-tracking-gate-on | filters wrap to 2 rows, readable; table below the fold (page scrolls vertically) |
| ar-960x600-stocktake-editor-gate-on | editor collapsed state, bar visible; item cell wraps; tracking panel not open in this capture |
| en-960x600-stock-document-editor-gate-off | file name says en but the page is rendered in ARABIC (harness language bug, D7); this file is therefore not valid EN evidence; note column clipped at inline end |
| en-1920x1080-stock-document-editor-gate-on | whole editor visible; D1 (oversized Remove row/Add row buttons) |

## Defects (reported, not fixed)
- D1 (Medium, ChatGPT source: StockTrackingEditor / StocktakeTrackingEditor): the editor grid is unstyled: labels glued to inputs with no spacing, rows use native fieldset, and the "Add row", "Remove row" (stocktake: "Remove row N") buttons stretch to fill grid cells (very large empty buttons at 1366 and 1920, AR and EN). Should use shared field/button classes and compact sizing.
- D2 (Medium): stocktake editor at 1366x768 EN: the Unit select is clipped to one letter ("P"). May pre-exist the S5 change (column width), to be checked against origin/main.
- D3 (Low): item picker input of loaded lines is blank (name shown as text above); likely pre-existing picker behaviour.
- D4 (Medium): the static hint "Items tracked by lot, serial number or expiry ... are not supported at this stage" remains on the stock document editor while the tracking editor is available (contradicting copy; visible in the 1920 gate-on capture).
- D5 (Low): item codes such as PHONE-X break mid-code in narrow table cells (AR and EN).
- D6: `measurements.json`: 4 captures report elements outside the viewport (960 wide: balances-tracking-gate-on EN/AR 33/16 elements, stock-document-editor-gate-off 12; document scrollWidth equals clientWidth in all captures, i.e. inner scroll regions, no page-level horizontal scroll). The note column at 960 gate-off is cut at the inline end (inner table scroll); keyboard reachability of that region was not verified.
- D7 (harness defect, mine): the gate-OFF iteration re-uses the browser profile; at least en-960x600-stock-document-editor-gate-off is rendered in Arabic although named en (and possibly others). The gate-off files are NOT reliable language evidence until re-captured; gate-on files showed the expected language in all 11 inspected.
- Date inputs show browser-locale text (mm/dd/yyyy, Chromium en-US) in both languages; this is the harness locale, not an app defect claim.

## Limits
Mock API only; fixtures are mine (synthetic), not server responses; tracking tab permissions granted through the mock; no keyboard/axe run; screenshots of states with validation errors and the read-only (non-draft) editors were not captured.
