# Independent review record

* **Pull request:** #378 (UI remediation slice 3: F-004, F-005, F-006, F-007; D-333)
* **Head SHA reviewed (full 40 characters):** 0554e29ddd1e828a1934752c63b7f0ec685f6d55 (base origin/main 14598d06b3c9afede640df4603a7217ec96fda4b)
* **Reviewer context:** separate reviewer agent (Claude, Opus model family). It is not the author's context. The lead's prompt asked for an independent adversarial review of the FULL diff `origin/main...origin/feature/ui-remediation-slice-3`, with real verification: before/after qa:screens, Tabs semantics, isolatedRange bidi, ErrorState a11y and text, td indent, CSS placement, mobile 320/360/390 en/ar with emulated wide fonts, F-009, D-333 and protected files. The work was read-only, in scratch worktrees; nothing was pushed or merged.
* **Scope read:** the full diff (9 files: DECISIONS.md D-333, app.css, components.tsx, messages.base.ts, ChartOfAccounts.tsx, FinancialStatements.tsx, LedgerReports.tsx, reportComponents.tsx, uiRemediationSlice3.test.tsx). Also: packages/ui Tabs.tsx, CollapsibleFilters (ViewPreferences.tsx), ReportTable/ReportHeader, Banner/PageHeader/errorText, reportDesign.css and the app.css table rules, the e2e tab selectors, and the F-004..F-007 entries of docs/QA/UI-AUDIT-BACKLOG.md.
* **Checks run (commands and results), at head unless stated:**
  * `npm run typecheck`: exit 0. `npm test`: 88+3+12 files, 1721+107+221 tests passed. The only test change is the new file, which adds 4 tests; no test was removed or weakened. `npm run build`: exit 0.
  * `playwright test` (full e2e, temporary config with chromium executablePath): **161 passed**.
  * `npm run qa:screens` at head and at origin/main: 84 screenshots each, 70 byte-identical and 14 different. **All 14 differing pairs were opened side by side:**
    * chart-of-accounts--error, ar/en at 1366 and 1920: the new ErrorState (title, load_failed text, translated message, Retry).
    * trial-balance--default, ar/en at 1366 and 1920: the shared Tabs, with a visible selected tab.
    * trial-balance--with-data, ar/en at 1366 and 1920: the AR period now has the from-date on the right, and the AR child rows are now indented.
    * chart-of-accounts--empty at 1920, ar and en: 3 and 15 px of anti-aliasing noise, visually identical.
  * 8 byte-identical screens were also opened in a montage (ar coa default/new-account dialog/dashboard/journal validation/sign-in error; en coa loading/company selection/journal many rows): no change.
  * A custom Playwright harness (real production bundle, MockApi, plus routed `/statements/*` and a 4-level trial balance) ran at head AND at main:
    * Mobile, 320/360/390 × ar/en × native fonts and emulated wide fonts (`DejaVu Sans` + 0.04em letter-spacing on every element), on the reports and financial statements pages: document scrollWidth equals the viewport in all 24 cases, and the tablist, period and main bounds are **identical between head and main**.
    * Desktop behaviour, ar and en:
      * A sort choice typed on TB survives TB→GL→TB (keyboard ArrowLeft in RTL or ArrowRight in LTR, then Home).
      * The collapsed filter flag survives the switch.
      * TB results are still shown after returning.
      * The statements comparison select (`previous_year`) survives a kind switch.
      * Request counts: tb=1, profit-and-loss=1, balance-sheet=1. Switching tabs never re-fetches and never re-runs a report.
      * 3 tabpanels, 2 hidden.
      * Period markup is `<bdi ltr>from</bdi> .. <bdi ltr>to</bdi>`. Comparative is the same plus `(FY2025)`. The balance-sheet as-of date is a single `<bdi>`.
    * Screenshots of the reports and statements pages at 320/360 ar/en (native and wide) were opened for head and main.
  * `e2e/mobile-auth`, `mobile-shell` and `mobile-forms` were run with the wide-font CSS injected into index.html, at head AND main: 68 passed on both (the injection was reverted afterwards).
  * Static checks:
    * `.error-state-text` sits BEFORE the "Mobile web slice 3" marker, as the stylesheet contract requires; the contract tests pass.
    * No `bdi dir=ltr` wraps a whole range in reportComponents, LedgerReports or FinancialStatements any more. ReportShell is used only by these two pages.
    * format.ts is untouched (F-009).
    * D-333 follows D-332.
    * No protected file is touched (no CLAUDE.md, `.github/**` or `tools/verify/**`).
* **Findings:**
  * **M1 (Medium), LedgerReports.tsx, trial-balance code `td`:**
    * **Problem:** the indent is now applied to the cell (correct, and RTL now indents). At phone widths the code column is squeezed, and `.report-table td:not(.num) { overflow-wrap: anywhere }` breaks account codes digit by digit. At 320/360, a level-3 code `110101` renders one digit per line in both locales, and `1101` at level 2 breaks as `110/1`. On main the same code broke once (`1 / 10101`). Codes are identifiers and must not break.
    * **Suggested fix:** keep the code on one line with a targeted `white-space: nowrap` on the code `bdi` or `td` (NOT a global rule; the table already scrolls inside `report-table-wrap`). Alternatively, reduce the per-level step below 48rem. Then re-run the mobile e2e with wide fonts.
  * **L1 (Low):** the base padding `0.75rem` in `paddingInlineStart: ${level*1.25 + 0.75}rem` duplicates `--space-3` from `.data-table td`. Use `calc(var(--space-3) + ${level*1.25}rem)` so that a token change cannot misalign level-0 codes with the header.
  * **L2 (Low, shared Tabs behaviour):** the financial statements screen has three tabs. At 320 px (en, wide fonts) the third tab (trading account) is completely off-screen in the scrolling tablist, and in ar 360 it is cut ("حساب ال"). Main wrapped all three as visible buttons. This is consistent with the shared Tabs standard ("tablist scrolls horizontally"). Follow-up: an overflow cue or fade in the shared component.
  * **L3 (Low), ErrorState:** after Retry the button unmounts and focus falls to `body`. If the retry fails again, the new `role=alert` is announced, but keyboard users must navigate back. Consider moving focus to the page heading or the Retry button. Otherwise the a11y is right: `role=alert` comes from Banner, the h1 keeps the page identity, and the button is a real button.
    * The message shown is `errorText(...)`, which is always a translated client text (never raw server text), consistent with existing banners.
    * AR/EN parity of `error.load_failed` is good. The wording ("Nothing in your data has changed") is accurate for a GET.
  * **L4 (Low, pre-existing, not introduced):**
    * FinancialStatements has no stale-response guard. If a Show is in flight and the user switches kind, the old kind's statement appears under the new tab (the title comes from `data.kind`). The same was true on main.
    * The Journal and StockDocuments filter summaries print `from .. to` without isolates (out of this slice's scope).
  * **Information:**
    * `body` is mounted inside a different tabpanel per tab, so it remounts on switch. It was verified that this loses nothing:
      * every input, result and toggle lives in the page state;
      * the CollapsibleFilters flag is persisted;
      * ColumnChooser choices come from `useColumnVisibility` in the page;
      * no fetch runs on mount.
    * The F-006 result (AR visual order `to .. from`, read RTL from-date first) matches the backlog's intent and the natural bidi of the existing fiscal-year `<option>` ranges.
    * Open-ended or empty dates give an empty isolate plus ` .. `, which is harmless. A single date gives one isolate.
* **Blocker or High findings open:** none. One Medium (M1) is open; under the Per-task rule it is to be fixed before merge.
* **NOT VERIFIED:**
  * The Tauri build and the hosted CI on the head SHA (not run by this reviewer).
  * The real CI runner fonts (only emulated).
  * The financial statements screen against a real API (only a mocked StatementResponse in the harness).
  * Screen-reader output (reasoned from the markup).
* **Verdict:** approve after M1 is fixed (no Critical or High). The Lows may be recorded as follow-ups.

## Author response

* **M1 fixed:** the trial-balance code `td` has class `report-code` (`white-space: nowrap; overflow-wrap: normal`, in `reportDesign.css`, scoped to that cell, no global rule). Verified with a temporary Playwright spec (4 levels incl. `110101`), 320/360/390 x en/ar x native and emulated wide fonts (DejaVu Sans, 0.04em): 12 passed, each code on one line, no page scroll; with the rule removed the same spec fails (6 lines). Opened: ar 320 wide and en 360 native renders (codes intact; the name column wraps, as on main).
* **L1 fixed:** `paddingInlineStart: calc(var(--space-3) + level*1.25rem)`; the test asserts it.
* **L3 fixed:** Retry no longer unmounts the button before the result; on success focus moves to the page heading (`#page-title`, tabindex -1); test added.
* **L2, L4:** recorded as F-032 and F-033 in `docs/QA/UI-AUDIT-BACKLOG.md` and as D-333 follow-ups; not fixed here.

