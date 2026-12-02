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

## Delta confirmation of c9e6059f

* **Head confirmed:** c9e6059fcfbf95ee1cfc303c38274db3882c57b2 (base origin/main 14598d06). Delta reviewed: 0554e29d..c9e6059f. The FULL diff origin/main...head was re-read (12 files).
* **Reviewer:** a separate reviewer agent (Claude, Opus model family), not the author's context. Read-only: scratch detached worktrees d378h, d378m and d378x (for mutations). Nothing was pushed or merged.
* **Checks run at head:**
  * `npm run typecheck`: exit 0.
  * `npm test`: 88+3+12 files, 1721+107+221 tests passed. This is the same count as review 1: the new assertions sit in existing tests. The stylesheet-contract tests pass.
  * `npm run build`: exit 0.
  * Full e2e (`playwright test` with a temporary config pinning the chromium executablePath): **161 passed**.
  * `mobile-auth`, `mobile-shell` and `mobile-forms` with wide fonts injected into index.html (DejaVu Sans plus 0.04em letter-spacing): **68 passed at head, 68 passed at main**. The injection was reverted afterwards.
  * No protected file is touched.
* **qa:screens (84 each), head vs main:** 68 byte-identical and 16 different. **All 16 pairs were opened:**
  * chart-of-accounts--error (×4): the ErrorState, as in review 1.
  * trial-balance--default (×4): the shared Tabs.
  * trial-balance--with-data (×4): the AR child rows are indented from the right, and the AR period has the from-date first. EN is unchanged apart from the tabs and a 1 px shift.
  * journal--empty (×4): 3 to 14 px of anti-aliasing noise in the top bar and tour banner, visually identical. The page is not touched by the diff; this is the same class as the coa--empty noise in review 1.
* **Fix verification:**
  * **Scope of the new rule:** `.report-table td.report-code` (specificity 0,2,1, placed after `td:not(.num)`, so it wins). The class is used ONLY on the TB code cell (LedgerReports.tsx:264).
  * **The M1 symptom is fixed.** Custom harness (d378spec/code.spec.ts) on the real bundle with MockApi, using a 7-row tree to level 6. It was run at 320, 360, 390 and 1366 px, ar and en, with native and wide fonts, at head AND main:
    * every code, including `110101` at level 3, renders on ONE line (`bdi.getClientRects().length == 1`);
    * computed `white-space: nowrap; overflow-wrap: normal`;
    * the document scrollWidth equals the viewport in every case: no page-level sideways scroll, and the table scrolls inside `.report-table-wrap` (overflow-x auto).
  * **The calc indent is correct in RTL and LTR at every depth.** The measured inline-start offset of the bdi from the td edge is 12 + 20 × level px (12, 32, 52, 72, 92, 112, 132) in BOTH ar (measured from the right edge) and en (from the left edge). It is identical with wide fonts.
  * **Focus after Retry:**
    * The test is meaningful. Three mutants were each killed by the new assertion: removing `h.focus()`, removing `setAttribute("tabindex","-1")`, and not setting the `retried` flag.
    * Re-adding `setLoadError(null)` to onRetry keeps the test green.
    * a11y: the h1 receives tabindex -1, and the global `:focus-visible` outline shows only after a keyboard activation, which is standard. The h1 still names the page.
  * **Docs:** F-032, F-033 and the D-333 "Review fixes / Follow-ups" text match the review-1 findings L2 and L4 and the code.
* **Findings:**
  * **M2 (Medium, introduced by the M1 fix): on phones the sticky code column can cover the whole table scroller.**
    * **Cause:** `app.css` (Mobile web slice 3, `@media (max-width:48rem)`) makes `.data-table td:first-child` `position: sticky`, and the TB code cell is that first child. With `nowrap` and an uncapped indent (1.25rem per level), the sticky column is as wide as max(indent + code) over ALL rows.
    * **Measured at head:**
      * A 29-character code (`ACC-REV-2026-DOMESTIC-SALES01`; codes allow 30) gives a column of 333 px against a scroller of 270 px (320 vw) and 340 px (390 vw), ar and en. The names and ALL amount columns are hidden under the sticky cell at every scroll position. The screenshot d378-long.png was opened: head shows only the code column, and the code itself is clipped ("…DOMESTIC-SA").
      * A level-6, 12-digit code gives a column of 257 of 270 px, leaving a 13 px window.
      * The realistic level-4 tree (8 digits) gives 181 of 270 px, leaving an 89 px window: usable but tight.
    * **Main and 0554e29d** kept the column at 98 to 158 px because codes could break. This trades "digits break" for "data unreachable" on phones.
    * **Suggested fix (scoped to the TB report, no global rule):**
      * Under 48rem, cap the indent, for example `min(calc(var(--space-3) + level*1.25rem), calc(var(--space-3) + 3rem))` or a smaller per-level step. Alternatively, pass the level as a CSS variable and compress it in the media query.
      * Cap the code cell, for example an inline-block bdi with `max-inline-size: min(9rem, 40vw)`. Keep nowrap for normal-length numeric codes, and let only codes longer than the cap wrap at the cap.
      * Add a mobile e2e that asserts the sticky code column is at most about 50% of the scroller, for a deep tree and a 30-character code, in ar and en.
  * **L5 (Low), ChartOfAccounts Retry no longer clears `loadError`:**
    * **Proved with a probe test:**
      * During the retry, the error state stays and Retry stays enabled. There is no busy state, and double activation sends duplicate requests.
      * A repeated failure renders the SAME alert node with the same text, so nothing visibly changes and nothing is re-announced: Retry appears to do nothing.
      * Focus stays on Retry, which is good.
    * With `setLoadError(null)` restored, a new alert is announced but focus falls to body, as in review 1.
    * **Suggested:** keep the error and focus, but make Retry busy (disabled plus `aria-busy`) while loading, and re-announce on a repeated failure (for example, key the Banner per attempt).
  * **Information:** `tabindex="-1"` stays on the h1 after use, which is harmless.
* **NOT VERIFIED:**
  * The Tauri build and the hosted CI on c9e6059f.
  * Real CI runner fonts (only emulated).
  * Screen-reader output (reasoned from the DOM).
* **Verdict: MERGE: no.** M2 (Medium) must be fixed first. No Critical or High was found. L5 can be fixed or recorded. Every item verified in review 1 still holds.

## Final confirmation of 90722239

* **Head confirmed:** 90722239e8e516e0328934fd45ae4dca8ccac58c (base origin/main 14598d06). The FULL diff origin/main...head was read (13 files); delta c9e6059f..90722239 checked line by line.
* **Reviewer:** a separate reviewer agent (Claude, Opus model family), not the author's context. Read-only: scratch detached worktrees d378h (head), d378m (main), d378x (mutations, restored). Nothing pushed or merged.
* **Checks at head:** typecheck exit 0; `npm test` 1722 + 107 + 221 passed (88/3/12 files; +1 test vs c9e6, nothing lowered); build exit 0; full e2e **173 passed**; `mobile-reports.spec.ts` with `--repeat-each=3`: 36/36 passed (not flaky). No protected file touched (no CLAUDE.md, .github, tools/verify).
* **Phone usability (harness f378spec/usab.spec.ts, real bundle + MockApi; 320/360/390/1366, ar/en, native and wide fonts DejaVu Sans + 0.04em; datasets: deep tree to level 6 with a 12-digit code, 29-char code at level 6, realistic level-4 8-digit tree; also run at main). Screenshots OPENED (deep-ar-320-wide, long-en-320-nat, real-ar-320-nat-end):**
  * Sticky code column / scroll area: deep 150/270 (55%) at 320, 157/310 (50%) at 360, 157/340 (46%) at 390; long 143-145 (52-53% / 46% / 42%); real 133-136 (49-50% / 42-43% / 39-40%). Main: 158 for deep/long, 118 for real. The width is nearly font-independent (rem indent cap + vw/rem bdi cap), so it is robust to CI-runner fonts.
  * No page-level sideways scroll anywhere. Names and every amount column are reachable by scrolling the table (end position shows the closing column fully; intermediate positions show the others).
  * The 29-char code wraps at its hyphens (`ACC-REV-|2026-|DOMESTIC-|SALES01`), legible and identifiable. Main broke it as `A|CC-REV-2026-|…`.
  * Codes up to 8 digits never break (realistic tree: zero breaks; main broke `110|101`, `1|1010101`). Codes of 10+ digits wrap at the cap at 320 px (`110101010|1`) and with wide fonts at all phone widths; 12 digits wrap at 360/390 (`1101010101|01`). Desktop 1366: nothing breaks.
  * Pre-existing, not from this PR (identical at main): on phones the NAME column shrinks to its min-content (`overflow-wrap:anywhere`), so names break mid-word ("Ass|ets", "الأ|صو|ل"). Not in UI-AUDIT-BACKLOG; suggest a new backlog item.
* **qa:screens (84 each) head vs main:** 69 identical, 15 different; **all 15 pairs opened:** chart-of-accounts--error ×4 (ErrorState with heading and Retry), trial-balance--default ×4 (shared Tabs), trial-balance--with-data ×4 (AR indent from the right and from-date-first period; EN 1 px shift only), journal--empty ×2 and walkthrough--step-1 ×1 (3-14 px anti-aliasing noise, visually identical). Desktop otherwise unchanged.
* **E2E meaningfulness (mutations of reportDesign.css, d378x):** removing the phone @media block → 12/12 fail; indent cap 2rem→6rem → 12/12 fail; bdi cap to min(12rem,50vw) → 4/12 fail (320 px only, column 169 > 162); bdi `white-space:nowrap` inside the cap (code spills over the name cell) → **12/12 pass (survived)**.
* **Retry (L5):** the busy guard, the remount key, the aria attributes, `setAttempt` and `setRetrying(true)` were each mutated away: each kills the "F-004 (L5)" test. Focus stays on Retry on failure (button identity stable), moves to the h1 on success (earlier test). A11y: role=alert implies aria-live=assertive + aria-atomic=true; inserting a fresh `<p>` is a node addition, which Chrome reports as a live-region change and NVDA/JAWS/VoiceOver normally announce (the whole alert, including the Retry label). A common, reasonable pattern; not verified with a real screen reader. `aria-disabled` (not `disabled`) correctly keeps focus.
* **D-333 text:** accurate (M2 capped indent and code width on phones; L5 busy and re-announce). The author response says "normal codes never break": true for codes up to 8 digits, not for 10-12-digit codes on phones (see L6).
* **Findings (all Low):**
  * **L6:** on phones, numeric codes of 10+ digits (320 px, or wide fonts) and 12 digits (360/390) wrap at the cap mid-number. A documented trade-off and still strictly better than main; suggest stating the limit in D-333 or widening the cap slightly at 360+.
  * **L7:** mobile-reports.spec asserts one line only for the four shortest codes and does not detect a code overflowing its cap (the nowrap mutant survives); add an `bdi.scrollWidth <= bdi.clientWidth` check and an 8-digit no-break assertion.
  * **L8:** the busy Retry has no visual cue (no CSS for `button[aria-disabled="true"]`), and a repeated identical failure changes nothing visible; sighted users get no feedback. Suggest a dimmed/progress style.
  * **Info:** pre-existing name-column mid-word breaking on phones (main too); suggest a backlog entry.
* **NOT VERIFIED:** hosted CI on 90722239; Tauri build; real screen-reader output; real CI-runner fonts (emulated, and the column width is shown to be font-independent).
* **Verdict: MERGE: yes** (no Critical, High or Medium; L6-L8 to be recorded as follow-ups), subject to the exact-head CI gate.

## Author response

* **M1 fixed:** the trial-balance code `td` has class `report-code` (`white-space: nowrap; overflow-wrap: normal`, in `reportDesign.css`, scoped to that cell, no global rule). Verified with a temporary Playwright spec (4 levels incl. `110101`), 320/360/390 x en/ar x native and emulated wide fonts (DejaVu Sans, 0.04em): 12 passed, each code on one line, no page scroll; with the rule removed the same spec fails (6 lines). Opened: ar 320 wide and en 360 native renders (codes intact; the name column wraps, as on main).
* **L1 fixed:** `paddingInlineStart: calc(var(--space-3) + level*1.25rem)`; the test asserts it.
* **L3 fixed:** Retry no longer unmounts the button before the result; on success focus moves to the page heading (`#page-title`, tabindex -1); test added.
* **L2, L4:** recorded as F-032 and F-033 in `docs/QA/UI-AUDIT-BACKLOG.md` and as D-333 follow-ups; not fixed here.

## Delta confirmation of c9e6059f

* **Head confirmed:** c9e6059fcfbf95ee1cfc303c38274db3882c57b2 (base origin/main 14598d06). Delta reviewed: 0554e29d..c9e6059f. The FULL diff origin/main...head was re-read (12 files).
* **Reviewer:** a separate reviewer agent (Claude, Opus model family), not the author's context. Read-only: scratch detached worktrees d378h, d378m and d378x (for mutations). Nothing was pushed or merged.
* **Checks run at head:**
  * `npm run typecheck`: exit 0.
  * `npm test`: 88+3+12 files, 1721+107+221 tests passed. This is the same count as review 1: the new assertions sit in existing tests. The stylesheet-contract tests pass.
  * `npm run build`: exit 0.
  * Full e2e (`playwright test` with a temporary config pinning the chromium executablePath): **161 passed**.
  * `mobile-auth`, `mobile-shell` and `mobile-forms` with wide fonts injected into index.html (DejaVu Sans plus 0.04em letter-spacing): **68 passed at head, 68 passed at main**. The injection was reverted afterwards.
  * No protected file is touched.
* **qa:screens (84 each), head vs main:** 68 byte-identical and 16 different. **All 16 pairs were opened:**
  * chart-of-accounts--error (×4): the ErrorState, as in review 1.
  * trial-balance--default (×4): the shared Tabs.
  * trial-balance--with-data (×4): the AR child rows are indented from the right, and the AR period has the from-date first. EN is unchanged apart from the tabs and a 1 px shift.
  * journal--empty (×4): 3 to 14 px of anti-aliasing noise in the top bar and tour banner, visually identical. The page is not touched by the diff; this is the same class as the coa--empty noise in review 1.
* **Fix verification:**
  * **Scope of the new rule:** `.report-table td.report-code` (specificity 0,2,1, placed after `td:not(.num)`, so it wins). The class is used ONLY on the TB code cell (LedgerReports.tsx:264).
  * **The M1 symptom is fixed.** Custom harness (d378spec/code.spec.ts) on the real bundle with MockApi, using a 7-row tree to level 6. It was run at 320, 360, 390 and 1366 px, ar and en, with native and wide fonts, at head AND main:
    * every code, including `110101` at level 3, renders on ONE line (`bdi.getClientRects().length == 1`);
    * computed `white-space: nowrap; overflow-wrap: normal`;
    * the document scrollWidth equals the viewport in every case: no page-level sideways scroll, and the table scrolls inside `.report-table-wrap` (overflow-x auto).
  * **The calc indent is correct in RTL and LTR at every depth.** The measured inline-start offset of the bdi from the td edge is 12 + 20 × level px (12, 32, 52, 72, 92, 112, 132) in BOTH ar (measured from the right edge) and en (from the left edge). It is identical with wide fonts.
  * **Focus after Retry:**
    * The test is meaningful. Three mutants were each killed by the new assertion: removing `h.focus()`, removing `setAttribute("tabindex","-1")`, and not setting the `retried` flag.
    * Re-adding `setLoadError(null)` to onRetry keeps the test green.
    * a11y: the h1 receives tabindex -1, and the global `:focus-visible` outline shows only after a keyboard activation, which is standard. The h1 still names the page.
  * **Docs:** F-032, F-033 and the D-333 "Review fixes / Follow-ups" text match the review-1 findings L2 and L4 and the code.
* **Findings:**
  * **M2 (Medium, introduced by the M1 fix): on phones the sticky code column can cover the whole table scroller.**
    * **Cause:** `app.css` (Mobile web slice 3, `@media (max-width:48rem)`) makes `.data-table td:first-child` `position: sticky`, and the TB code cell is that first child. With `nowrap` and an uncapped indent (1.25rem per level), the sticky column is as wide as max(indent + code) over ALL rows.
    * **Measured at head:**
      * A 29-character code (`ACC-REV-2026-DOMESTIC-SALES01`; codes allow 30) gives a column of 333 px against a scroller of 270 px (320 vw) and 340 px (390 vw), ar and en. The names and ALL amount columns are hidden under the sticky cell at every scroll position. The screenshot d378-long.png was opened: head shows only the code column, and the code itself is clipped ("…DOMESTIC-SA").
      * A level-6, 12-digit code gives a column of 257 of 270 px, leaving a 13 px window.
      * The realistic level-4 tree (8 digits) gives 181 of 270 px, leaving an 89 px window: usable but tight.
    * **Main and 0554e29d** kept the column at 98 to 158 px because codes could break. This trades "digits break" for "data unreachable" on phones.
    * **Suggested fix (scoped to the TB report, no global rule):**
      * Under 48rem, cap the indent, for example `min(calc(var(--space-3) + level*1.25rem), calc(var(--space-3) + 3rem))` or a smaller per-level step. Alternatively, pass the level as a CSS variable and compress it in the media query.
      * Cap the code cell, for example an inline-block bdi with `max-inline-size: min(9rem, 40vw)`. Keep nowrap for normal-length numeric codes, and let only codes longer than the cap wrap at the cap.
      * Add a mobile e2e that asserts the sticky code column is at most about 50% of the scroller, for a deep tree and a 30-character code, in ar and en.
  * **L5 (Low), ChartOfAccounts Retry no longer clears `loadError`:**
    * **Proved with a probe test:**
      * During the retry, the error state stays and Retry stays enabled. There is no busy state, and double activation sends duplicate requests.
      * A repeated failure renders the SAME alert node with the same text, so nothing visibly changes and nothing is re-announced: Retry appears to do nothing.
      * Focus stays on Retry, which is good.
    * With `setLoadError(null)` restored, a new alert is announced but focus falls to body, as in review 1.
    * **Suggested:** keep the error and focus, but make Retry busy (disabled plus `aria-busy`) while loading, and re-announce on a repeated failure (for example, key the Banner per attempt).
  * **Information:** `tabindex="-1"` stays on the h1 after use, which is harmless.
* **NOT VERIFIED:**
  * The Tauri build and the hosted CI on c9e6059f.
  * Real CI runner fonts (only emulated).
  * Screen-reader output (reasoned from the DOM).
* **Verdict: MERGE: no.** M2 (Medium) must be fixed first. No Critical or High was found. L5 can be fixed or recorded. Every item verified in review 1 still holds.

## Author response 2

* **M2 fixed (trial-balance report only):**
  * The indent is now `--lvl` on the cell and `padding-inline-start: calc(var(--space-3) + var(--lvl) * 1.25rem)` in `reportDesign.css`. Below 48rem it is capped at `var(--space-3) + 2rem`.
  * Below 48rem the code `bdi` is an inline-block capped at `min(6rem, 28vw)` with `overflow-wrap: break-word` (not `anywhere`, which would shrink the column's min-content and break normal codes). Normal codes never break; only a code longer than the cap wraps inside it. Desktop is unchanged.
  * New real e2e `e2e/mobile-reports.spec.ts` (12 cases: en/ar x 320/360/390 x native/wide fonts; a tree down to level 6, a 12-digit code and the 29-character code): the sticky first column is at most 60% of the scroll area, codes 1, 11, 1101 and 110101 stay on one line, and there is no page scroll. Mutation: removing the phone rules fails the test (column 413 px).
  * Opened: wide-font renders of the report, en 320 and ar 390 (names and amounts are reachable, the 29-character code wraps inside its cap).
* **L5 fixed:**
  * `ErrorState` takes `busy` and `attempt`. While a retry runs the button is `aria-busy` and `aria-disabled` (it keeps focus; extra clicks are ignored). After each finished retry the message paragraph is re-created (key), so a repeated failure is announced again by the alert; the button element is stable, so focus stays on Retry on failure and moves to the page heading on success.
  * Test "F-004 (L5)" fails if the busy guard is removed (a third request), if the error state is unmounted during Retry (the button identity and focus assertions), or if the message is not re-created.


## Final author response (lead)
Approved (MERGE: yes) at 90722239 after three review rounds (no open Critical/High/Medium; hosted checks green on the exact head). Lows recorded as follow-ups (see docs/QA/UI-AUDIT-BACKLOG.md F-034..F-036): L6 on phones numeric codes of 10+ digits (12 digits at 360/390 px) wrap mid-number at the cap (a trade-off, better than main; "normal codes never break" holds up to 8 digits); L7 the mobile e2e asserts one line only for the four shortest codes and cannot detect a code overflowing its cap (add a fit-in-box check and an 8-digit one-line check); L8 the busy Retry button has no visual cue (no style for aria-disabled). Info (also on main, not caused by this PR): on phones the name column shrinks to its narrowest width and names break mid-word (F-037).
