# S5 tracking UI evidence (issue 628, branch chatgpt/s5-tracking-ui)

Produced by a Claude assistant on ChatGPT's behalf. No source or test file was edited. Layer: browser with the in-memory mock API (`e2e/mockApi.ts` plus the stock and tracking routes in `capture.spec.ts`; production bundle and CSS; synthetic data). No real-backend and no native Windows/Tauri evidence is claimed.

Tested tree: ChatGPT head `c6d8bc6083f4803831659c9b1bb8ff826b2f7d21` (`fix(s5): address tracking visual review feedback`; contains `origin/main` `c9cfdc37` and the earlier evidence commits). The evidence commit adds only this folder (replacing round 1, captured at `09fea2cd`).

## Commands and results (src/frontend unless noted), on exactly c6d8bc60
| Command | Result |
| --- | --- |
| `npm ci` | ok |
| `npm run typecheck` (workspaces + e2e) | pass (exit 0) |
| `npm test` (all workspaces) | web 169 files / 2826 tests; api-client 3 / 114; ui 26 / 442; all passed |
| `npm run build` | pass |
| `node tools/verify/check-qa.js` | check-qa OK |
| `node tools/verify/check-docs.js` | passed |
| Playwright capture (`capture.spec.ts`, Chromium 1243, 12 tests: locale x size x gate, each in a FRESH browser context) | 12 passed, 48 screenshots, DSF 2 |

Harness fix (D7 of round 1): a new browser context per locale, size and gate state; every capture asserts `html lang` and `html dir` (`measurements.json` fields `htmlLang`, `htmlDir`: only `en/ltr` and `ar/rtl` occur). Not run: whole Playwright smoke suite, Tauri build, backend tests (CI).

## Design references
No approved reference screen for the tracking UI exists (no Revision 3/4/5 screen for lot/serial/expiry tracking was found). Requirements come from `docs/PHASE-3.8C-IMPLEMENTATION-PLAN.md` section S5 and `docs/COORDINATION.md` (i). Design fidelity to an approved reference is therefore NOT claimable; the design gate stays open for the independent reviewer.

## Traceability (S5)
| Requirement | Evidence |
| --- | --- |
| Tracking editor on stock document lines (lots with quantities, serial list, paste as plain text) | stock-document-editor-gate-on, -serial-gate-on |
| Stocktake tracking editor | stocktake-editor-gate-on |
| Balance breakdown with expiry state; trace view, Pagination/DataTable | balances-tracking-gate-on, balances-trace-gate-on |
| Tracking settings (expiring-soon window), permission-gated tab, no new tab beyond it | balances-tracking-gate-on; tab absent in balances-gate-off |
| Gate OFF: tracked items not offered, no tracking controls | *-gate-off (modelled by the mock returning untracked items and withholding the tracking permission; the UI has no gate flag) |
| AR RTL / EN LTR; 1920x1080, 1366x768, 960x600 | all 48 files; `measurements.json` |
| No reservation column or badge (CT24) | none visible |
| Completeness indicator, submit blocked while incomplete | unit tests only (not in screenshots) |

## Round 1 defects re-checked at c6d8bc60
| Defect | Result |
| --- | --- |
| D1 editor layout / oversized buttons | FIXED: labels above inputs, compact Add/Remove row buttons (1920, 1366, 960; AR and EN) |
| D2 stocktake unit select clipped | FIXED at 1366 and 1920 (shows PCS) |
| D3 item picker input blank for loaded lines | STILL PRESENT in every document editor (item name shown above an empty input); probably existing picker behaviour on main, not verified against main |
| D4 stale "tracked items not supported" hint | FIXED (new text: "Enter the required tracking details for tracked items when available. Services are not supported."; AR equivalent) |
| D5 mid-code breaks (PHONE-X) | STILL PRESENT at 1366 and 960 in the tracking balances table (EN and AR); Low |
| 960 Note-column cut | Not a clipping defect: the Lines table is a scrolling region with `tabindex=0` and an accessible name ("Lines" / "السطور") plus a named "Horizontal scroll" rail (`measurements.json` `hscroll-regions`), i.e. keyboard reachable by construction; no Playwright Tab test was run |

## Round 3 update (single-writer fix round on the reviewed head 9774b0a9)
Screenshots re-captured after the fixes (12 capture tests passed; production bundle; Chromium via `QA_CHROMIUM_PATH=/usr/bin/google-chrome`, temporary config not committed). Two new files per locale and size, `*-stocktake-panel-gate-on.png`, show the stocktake tracking panel scrolled into view; the capture asserts the panel box lies inside the viewport (`measurements.json` name `stocktake-panel-box`: x 256/width 1648, 256/1094, 256/688 in EN; x 16 with the same widths in AR). Opened and inspected personally: en and ar 960x600 stocktake panel, ar 960x600 serial stock-document editor, en 960x600 stock-document editor.

| Defect | Status |
| --- | --- |
| D8 stock-document tracking panel inside the scrolling table | FIXED (panel below the table, full width) |
| D8 stocktake tracking panel inside the table (`colSpan` row, cut at the inline start at 960) | FIXED (panel `stk-tracking-panel` below the table, same pattern; line identity, toggle and unsaved input preserved; unit test) |
| D9 Reason and Note inputs collapsed at 960 | FIXED (readable width through shared `.cell-m` class) |
| D3 selected item invisible in picker input | FIXED (placeholder shows the item) |
| D5 identifier splits | FIXED for the checked tables |
| Per-screen inline styles | REPLACED by shared classes `.cell-xs`, `.cell-s`, `.cell-m`, `.cell-unit`, `.tracking-panel` in app.css (field-size tokens only) |

Still open (Low, accepted): the sticky action bar covers the lower part of long editors at 960x600 until the page scrolls; date inputs show the browser locale in both languages (harness locale). The Remaining-defects and screenshot tables below record the round 2 state (c6d8bc60) and are historical for D8 and D9.

## Round 2 remaining defects (historical, see Round 3 above)
- D8 (Medium): at 960x600 the tracking editor panel of a stock-document line sits inside the horizontally scrolling Lines table, so its first card is cut at the inline start until the user scrolls sideways (en/ar-960x600-stock-document-editor-gate-on and -serial-gate-on); the card grid should wrap within the viewport width.
- D9 (Low/Medium, probably existing): at 960x600 the Reason and Note inputs shrink to a few pixels (ar-960x600-stocktake-editor-gate-off shows a single letter "e"; en-960x600 note input cut at the edge).
- D3 and D5 above (Low).
- Date inputs show browser-locale text (mm/dd/yyyy, Chromium en-US) in both languages: a harness locale, not an app defect claim. Header and subtitle dates use ISO with Latin digits in both locales.
- At 960x600 the sticky action bar covers the lower part of long editors (page scrolls; Save and Cancel always visible); the informational banner is partly hidden behind it until scrolled.

## Screenshot inspection (all 48 opened with the Read tool)
Common finding for every gate-on balances file: tab "Tracking balances"/"أرصدة التتبع", settings, filters, balance rows with Lot/Serial, expiry state (Expiring soon / Valid / Expired), corrected-expiry note, Trace button, Pagination; no placeholder text; Latin digits; no page-level overflow. Every editor file: Save/Cancel/Submit/Cancel-document bar visible.

| File | Finding |
| --- | --- |
| en-1920x1080-balances-tracking-gate-on | all columns fit one line, readable; OK |
| en-1920x1080-balances-trace-gate-on | subject dates, 3 movements, paging; OK |
| en-1920x1080-balances-gate-off | no tracking tab; standard balances; OK |
| en-1920x1080-stock-document-editor-gate-on | lot cards with stacked fields and compact buttons (D1 fixed); D3 |
| en-1920x1080-stock-document-editor-serial-gate-on | 3 serial cards, paste box with plain-text hint, Add serial numbers; OK; D3 |
| en-1920x1080-stock-document-editor-gate-off | single untracked line, new hint text (D4 fixed); D3 |
| en-1920x1080-stocktake-editor-gate-on | lot rows: counted, book, variance, Remove row N; OK |
| en-1920x1080-stocktake-editor-gate-off | untracked line with variance -1 and reason; OK |
| en-1366x768-balances-tracking-gate-on | action buttons wrap to two lines; PHONE-X splits (D5); OK otherwise |
| en-1366x768-balances-trace-gate-on | OK |
| en-1366x768-balances-gate-off | OK |
| en-1366x768-stock-document-editor-gate-on | fields stacked, lower part behind the bar; D3 |
| en-1366x768-stock-document-editor-serial-gate-on | OK; D3 |
| en-1366x768-stock-document-editor-gate-off | hint wraps to two lines; OK |
| en-1366x768-stocktake-editor-gate-on | unit select shows PCS (D2 fixed); tracking row 1 visible |
| en-1366x768-stocktake-editor-gate-off | OK |
| en-960x600-balances-tracking-gate-on | filters wrap to 2 rows; table below the fold; OK |
| en-960x600-balances-trace-gate-on | movement numbers wrap to two lines; OK |
| en-960x600-balances-gate-off | OK |
| en-960x600-stock-document-editor-gate-on | tracking panel partly scrolled out of view (D8); item column scrolled out |
| en-960x600-stock-document-editor-serial-gate-on | serial card 1 cut at the inline start (D8) |
| en-960x600-stock-document-editor-gate-off | note input cut at the edge (scroll region) |
| en-960x600-stocktake-editor-gate-on | table scrolled so the unit select is cut; tracking details button visible; panel not in view |
| en-960x600-stocktake-editor-gate-off | variance column cut at the edge (scroll region, tabindex 0); D9 |
| ar-1920x1080-balances-tracking-gate-on | mirrored, columns right-to-left, Latin digits; OK |
| ar-1920x1080-balances-trace-gate-on | OK |
| ar-1920x1080-balances-gate-off | OK |
| ar-1920x1080-stock-document-editor-gate-on | lot cards mirrored, compact buttons; D3 |
| ar-1920x1080-stock-document-editor-serial-gate-on | paste box on the inline-end side (left in RTL); OK |
| ar-1920x1080-stock-document-editor-gate-off | new Arabic hint; OK |
| ar-1920x1080-stocktake-editor-gate-on | mirrored; variance sign placement correct |
| ar-1920x1080-stocktake-editor-gate-off | OK |
| ar-1366x768-balances-tracking-gate-on | mirrored; PHONE-X splits (D5); OK |
| ar-1366x768-balances-trace-gate-on | OK |
| ar-1366x768-balances-gate-off | OK |
| ar-1366x768-stock-document-editor-gate-on | OK; D3 |
| ar-1366x768-stock-document-editor-serial-gate-on | OK; D3 |
| ar-1366x768-stock-document-editor-gate-off | OK |
| ar-1366x768-stocktake-editor-gate-on | OK; unit select readable |
| ar-1366x768-stocktake-editor-gate-off | OK |
| ar-960x600-balances-tracking-gate-on | filters wrap; OK |
| ar-960x600-balances-trace-gate-on | OK |
| ar-960x600-balances-gate-off | OK |
| ar-960x600-stock-document-editor-gate-on | tracking panel mostly scrolled out (D8) |
| ar-960x600-stock-document-editor-serial-gate-on | card 1 cut at the left edge (D8) |
| ar-960x600-stock-document-editor-gate-off | note column cut (scroll region) |
| ar-960x600-stocktake-editor-gate-on | table scrolled; tracking button visible; panel not in view |
| ar-960x600-stocktake-editor-gate-off | reason input collapsed to one letter (D9) |

## Limits
Mock API only; synthetic fixtures; permissions granted through the mock; no axe run and no Tab-key Playwright test (scroll regions verified by attributes only); validation-error and read-only editor states not captured.
