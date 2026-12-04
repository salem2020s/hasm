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

## Not covered (still open under V-3)
* Real screen readers (NVDA, JAWS, VoiceOver, Narrator with Tauri WebView2): NOT VERIFIED.
* Screens and states not listed above (every other module, dialogs not opened by the scan, error states, 1920x1080, hover and focus states, the calculator, pagination bars on other lists).
* axe finds only machine-detectable problems; focus order, reading order, announcements of live regions and the meaning of labels need manual testing.
* Colour contrast of the light theme only (the scan runs with `colorScheme: light`).
* Desktop (Tauri) is not scanned separately; it serves the same bundle.
