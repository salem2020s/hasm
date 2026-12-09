# UI-LEARN-639 evidence (Learning panel copy, issue 639, PR 643)

Produced by a Claude assistant on ChatGPT's behalf (owner of UI-LEARN-639). No source file was edited by the assistant. Evidence layer: browser with the in-memory mock API (production CSS and layout, synthetic data). No real-backend and no native Windows/Tauri evidence is claimed.

Tested tree: `43756834` (the merge of `origin/main` into `chatgpt/ui-learn-639`; ChatGPT head before the merge `ef22cda2`). The evidence commit that follows adds only this folder.

## Commands and results (src/frontend unless noted)
| Command | Result |
| --- | --- |
| `git merge origin/main` | clean, no conflicts |
| `npm ci` | ok |
| `npm run typecheck` (workspaces + e2e) | pass |
| `npm test` (all workspaces) | 167 files / 2807 tests; 3 files / 108 tests; 26 files / 442 tests; all passed |
| `learningPanel.test.tsx` alone | 10 passed |
| `npm run build` | pass |
| `node tools/verify/check-qa.js` | check-qa OK |
| `node tools/verify/check-docs.js` | passed |
| Playwright capture (`capture.spec.ts`, Chromium from /opt/pw-browsers, 6 tests) | 6 passed, 48 screenshots |

Not run: the full Playwright smoke suite, Tauri build, backend tests (no backend or Tauri file changed; left to CI).

## Traceability
| Requirement | Verified by |
| --- | --- |
| No question-style headings (EN and AR) | `measurements.json`: 0 of 48 captures contain a heading with `?` or the Arabic question mark; headings are statements (Procedure / Practical example / Common mistakes / Controls and precautions ...; AR equivalents). Regression test in `learningPanel.test.tsx` (passes) |
| Direct professional intro prose without a heading | screenshots, first paragraphs (statements, e.g. "The journal entries screen: you record ...") |
| AR RTL and EN LTR | `dir` rtl/ltr in `measurements.json`; panel mirrored to the left in AR; numbered lists, tables and headings mirror |
| 1920x1080, 1366x768, 960x600, scale factor 2 | 48 screenshots below |
| No page-level horizontal overflow, no panel horizontal overflow | `measurements.json`: docScrollWidth == clientWidth and panelScrollWidth == clientWidth in all 48 captures |
| Stable test ids, schema, offline | unchanged (`learning-what/why/when` ids kept; tests pass) |

## Screenshots
Files are `{en|ar}-{WxH}-{page}.png`; pages: journal, chart-of-accounts, ledger-reports, financial-statements, parties, cash-vouchers, inventory-items, stock-documents (8 pages; the registry has 17, the other 9 were not captured). The Learning panel is opened from View > Learning Mode and follows the route.

Inspected by opening the image (Read tool): 

| File | Finding |
| --- | --- |
| en-1920x1080-journal | readable; panel at inline end; statement headings; example table fits; text wraps cleanly; no clipping |
| ar-1920x1080-journal | panel mirrored to the left, RTL text and numbered list right-aligned, table columns mirrored; no clipping |
| ar-960x600-journal | compact mode (icon rail, hamburger); panel about one third width, text readable, no overflow |
| en-960x600-stock-documents | panel readable; main area shows the mock's permission refusal (mock user lacks that permission; not a panel defect) |
| ar-1366x768-financial-statements | RTL correct, headings in Arabic as statements, text readable; main area shows the mock refusal |
| en-1366x768-cash-vouchers | readable, no clipping; main area shows the mock refusal |
| other 40 files | NOT individually opened; covered by the identical-layout measurements (no overflow, no question headings, correct dir) in `measurements.json` |

## Notes and limits
* Pages whose permission the mock user lacks show a refusal in the main area while the panel still shows its guidance; this is mock data, not verified as a real-backend behaviour.
* The panel body scrolls inside the workspace region (long content continues below the fold in every screenshot); keyboard reachability of that scroll region was not tested here.
* Side-by-side reference screenshots do not apply: this task changes copy and headings, not layout; no approved reference screen exists for the panel copy.
* `capture.spec.ts` and `playwright.ev639.config.ts` are kept for reproduction; to run they must be copied into `src/frontend/e2e-ev639/` and `src/frontend/` (they import `../e2e/mockApi`); run against a build made with `VITE_E2E_WORKSPACE=1`.
