# Automated accessibility scan (axe-core) and its baseline

Decision D-379. Backlog item V-3 of `docs/VERIFICATION-BACKLOG.md` is **PARTIALLY AUTOMATED (axe scan); screen-reader testing NOT VERIFIED**. A clean axe run is not an accessibility approval.

## What runs
* `src/frontend/e2e-qa/axe.spec.ts`, part of `npm run qa:screens` (same build and mock API as the screenshots; produces no screenshots). IMPORTANT: no GitHub Actions workflow currently runs `npm run qa:screens` (frontend.yml runs `npx playwright test` with the default `./e2e` config only), so this scan is a LOCAL / release-QA gate and cannot fail CI; wiring it into CI is a separate scope decision.
* axe-core through `@axe-core/playwright` 4.11.3 (exact pin, frontend devDependency only). Tags: wcag2a, wcag2aa, wcag21a, wcag21aa, wcag22aa. Viewports 1366x768 and 960x600, Arabic RTL and English LTR.
* Screens and states: sign-in, company selection, dashboard, view menu open, journal list, journal new-entry form, the form with validation problems listed, commercial documents list, company settings form, learning panel, walkthrough overlay (step 1); since D-413 also chart of accounts (list, editor, editor with validation), trial balance (filters, with data), the File menu and the Go menu open.
* Viewports: 1366x768 and (since D-413) 960x600.
* Serious and critical violations fail the test. Moderate and minor ones are recorded as test annotations and are not failed.
* Run: `cd src/frontend && E2E_CHANNEL=chrome QA_CHROMIUM_PATH=<chrome> npx playwright test -c playwright.qa.config.ts axe.spec.ts`.

## Baseline (`src/frontend/e2e-qa/axe-baseline.json`)
Entries are narrow: `rule`, `screen`, `locale` (`ar`, `en` or `*`), `reason`, `finding`. No blanket disable exists. An entry that no longer matches a finding fails the run, so the file can only shrink. Adding an entry needs a reviewed reason here.

Current entries: **none**.

## Findings of the first run (2026-12-03)
| Rule | Impact | Where | Result |
|---|---|---|---|
| `target-size` (WCAG 2.5.8) | serious | learning panel, English, the two related-page links (the Arabic labels were wide enough) | FIXED: `.learning-section li > a` is `inline-block` with a 1.5rem minimum block size (`app.css`, logical properties). Re-run: no violations in both locales. |

No other violation (any impact) was reported on the scanned screens in either locale.

## Findings of the extension run (D-413)
| Rule | Impact | Where | Result |
|---|---|---|---|
| `scrollable-region-focusable` (WCAG 2.1.1) | serious | the View menu list at 960x600 (the list scrolls: `max-block-size` is the window height), Arabic and English | FIXED: the menu element has `tabindex="0"` (`packages/ui/src/ViewMenu.tsx`), so a scrolling list can be reached and scrolled by keyboard; Tab from inside still closes the menu (`ViewMenu.test.tsx`). Re-run: no violations. |

All other newly scanned screens and states had no violation at either size. Still no CI workflow runs `qa:screens`; the extension was run locally (command above).

## Coverage extension (branch `ui/axe-scope-extension`, 2026-12-10)
Added to `axe.spec.ts` (each in Arabic and English at 1366x768 and 960x600, synthetic mock data only):
* S5 tracking UI: stock documents list; the stock document editor with its tracking panel open (lot line with expiry); stocktakes list; the stocktake editor with its tracking panel open; stock balances (balances tab); the tracking balances tab (with the expiry-window settings); the lot trace view.
* Screens opened with the DEFAULT mock (`<screen>-default`): ledger reports, report center, financial statements, statement mapping, imports, fiscal closing, attachment retention, notes, history, cash movement, cash vouchers, cash transfers, cash accounts, negative stock. LIMITATION: the mock does not implement most of their endpoints, so these were scanned in their loading/empty/error state, NOT with data, dialogs, filters applied or results shown. Their data states, the commercial document editor (reserved by an open PR) and the import mapping/decision panels remain NOT covered.
* New check: axe `heading-order` is a best-practice rule outside the WCAG tag set, so each scan now also runs it in a separate pass (`withRules(["heading-order"])`); any finding FAILS the test (no baseline entry exists for it). The failure message of the serious/critical check now also names the first node and axe's explanation.

| Rule | Impact | Where | Result |
|---|---|---|---|
| `heading-order` (best practice) | moderate | tracking panel heading of the stock document editor (`#sd-tracking-heading`) and the stocktake editor (`#stk-tracking-heading`): an `h3` directly after the page `h1` (found in the PR 682 review) | FIXED: the panel heading is an `h2` (the editor inside keeps its `h3`), same visual size through `.tracking-panel > h2` (`app.css`). Regression: `stocktakes.test.tsx` and `stockDocuments.test.tsx` assert the heading levels H2 then H3; the axe pass fails on any recurrence. |
| `target-size` (WCAG 2.5.8) | serious | stocktake tracking panel, English, 1366x768, first scan position only: the "Add" button was reported "partially obscured" (81.8 x 14.4 px visible) by the sticky action bar until scrolled | RECORDED, no code change: after `scrollIntoView` of the button (the scan now does this) no violation remains in both locales, so the content is reachable and not permanently hidden. Tracked as V-16 in `docs/VERIFICATION-BACKLOG.md`. Residual risk: at that scroll position the last control of the panel can sit partly under the sticky Save/Cancel bar; whether the page needs bottom scroll padding is a design-fidelity question for the shell owner, to be confirmed in the keyboard walkthrough (WCAG 2.4.11). |

Result of the extended run (command above, `E2E_CHANNEL=chrome`): 104 tests passed (26 per locale and size; run in two parts after a port collision), every scan with no violations and heading order ok; the earlier 18 screens/states are unchanged and clean. No baseline entry was added; no rule was excluded or relaxed.

## Not covered (still open under V-3)
* Native Windows/Tauri (WebView2) rendering, a manual keyboard walkthrough of the new screens, and screen readers (NVDA, JAWS, VoiceOver, Narrator): NOT VERIFIED.
* Data states of the RM-7c screens (results, dialogs, filters, error banners with data), the commercial document editor, import mapping and decision panels, cash voucher/transfer editors, 1920x1080, the dark theme.
* Screens and states not listed above (every other module, dialogs not opened by the scan, error states, 1920x1080, hover and focus states, the calculator, pagination bars on other lists).
* axe finds only machine-detectable problems; focus order, reading order, announcements of live regions and the meaning of labels need manual testing.
* Colour contrast of the light theme only (the scan runs with `colorScheme: light`).
* Desktop (Tauri) is not scanned separately; it serves the same bundle.
