# Independent review record (delta)

* **Pull request:** #442 (UI slice 8b, stock documents list, D-378); delta review of the Medium fix from review 1 (docs/review-records/PR-442-review-1.md, kept).
* **Head SHA reviewed (full 40 characters):** 8ce3b98b70068205859f707ff8b41720cb2cb330
* **Reviewer context:** same reviewer agent as review 1 (separate from the author's context; model family Claude Sonnet 5.5). Prompt: verify on the exact head that Status and View are visible at 960x600 without horizontal scroll, pinned-cell backgrounds, focus, RTL, hover, 1366x768 unchanged, tests not weakened.
* **Scope read:** `git diff 75099db2..8ce3b98b` for src (app.css +7 lines, StockDocuments.tsx class names only, stockDocuments.test.tsx +6 lines); the rest of the delta is docs from main. Shared DataTable untouched.
* **Checks run (commands and results):**
  * `npm ci`; `vitest run src/stockDocuments.test.tsx src/paginationRaces.test.tsx`: 56 passed; `tsc --noEmit` (apps/web): clean.
  * `playwright test -c playwright.qa.config.ts pagination -g stock-documents` (E2E_CHANNEL=chrome): 6 passed. Opened first-page screenshots at 960x600 AR and EN and 1366x768 EN (1366x768 AR not reopened; 1920x1080 not opened).
  * A throwaway Playwright script (deleted, not committed) at 960x600 scrolled the table region horizontally to the middle (EN scrollLeft 76 of 805 wide, AR -38 of 730), focused the View button, screenshotted the region and a hovered row, AR and EN.
* **Observations:**
  * 960x600 EN: Status and View visible with no scroll; Reference and Lines are in the scroll area (reached by scrolling). 960x600 AR: Status and View visible at the start edge (mirrored by `inset-inline-end`); Warehouse wraps to two lines. 1366x768 EN: all columns, unchanged layout.
  * Scrolled state: pinned cells are opaque (white body, grey header); scrolled columns pass beneath without text showing through or overlapping (in AR the "Lines" header is cut under the pinned Status header, which is the expected sticky behaviour). View button not clipped, tap target intact.
  * Keyboard: the pinned button is always inside the viewport, so reaching it needs no scroll; focus ring visibility was not confirmed in my capture (programmatic focus, no visible ring in the screenshot), so the ring is NOT VERIFIED.
  * Hover: the tr hover background (`.data-table tbody tr:hover`) does not reach the pinned cells, which keep the white card background, so a hovered row shows a grey stripe that stops before Status and View.
* **Findings:**
  * Low, app.css `.sd-pin-actions, .sd-pin-status`: hover background not applied to pinned cells (visible stripe gap). Fix: add `.data-table tbody tr:hover .sd-pin-status, ... .sd-pin-actions { background: var(--color-surface); }`. Cosmetic.
  * Low, app.css: pinned widths are fixed (4.5rem for actions, status offset 4.5rem); a longer localized status chip or action label could overlap on narrow widths. Current AR and EN labels fit.
  * Low: page-scoped CSS duplicates a sticky-column pattern also present in the shared mobile rule; acceptable now, candidate for a shared DataTable `pinEnd` option later.
  * Medium from review 1: resolved (Status and View visible at 960x600 in both locales).
  * Tests: not weakened; one test extended (hidden actions header name, named View button, pinned classes). The test asserts classes, not computed stickiness; layout verified only through the screenshots above.
* **Blocker or High findings open:** none.
* **NOT VERIFIED:** hosted CI on this head, Tauri build, full vitest suite, focus ring appearance on the pinned button, dark theme, selected-row styling (the list has no selected state), 1366x768 AR re-inspection.
* **Verdict:** approve.
