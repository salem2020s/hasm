# UI audit backlog (task UI-A1)

One-time audit of the existing UI with the mock-based Visual QA layer. Format: `docs/QA/FINDING-FORMAT.md`. Companion: `docs/QA/DESIGN-SYSTEM-AUDIT.md`.

Reconciliation of the external Visual QA Audit 001 (F-101..F-123) against current `main`: `docs/QA/AUDIT-001-RECONCILIATION.md`.

## Run header
* Tested commit SHA: `ca63a867fff5d4576169b925a8b00046ccc21a27` (origin/main at audit time; this branch only adds documentation).
* Agent and model: Claude Sonnet 5.5 (subagent, Claude Code), 2026-12-02.
* Command: `cd src/frontend && npm ci && npm run qa:screens` with `QA_CHROMIUM_PATH=/opt/pw-browsers/chromium-1243/chrome-linux64/chrome`. Result: 32 passed, 84 screenshots.
* Environment: Linux container, Node v22.23.5, Google Chrome for Testing 158.0.8127.36 (`/opt/pw-browsers/chromium-1243`). Fonts: Linux sans fallback (Segoe UI is not installed), so glyph shapes and metrics differ from the Windows app. Judge layout, wording and states here, typography on Windows.
* **Layer reviewed: mock-based Visual QA only.** Synthetic data only (user "amal", "Amal Co", canned trial balance). No claim is made about the real backend or the Windows (Tauri) shell. NOT COVERED (not passed): 1280x800, narrow and 960x600 viewports, and every screen the mock cannot serve (inventory, parties, cash, commercial documents, fiscal years, reports other than the trial balance, settings, security).
* **Screenshots were opened and visually inspected: 84 of 84** (21 per locale and viewport; ar and en; 1920x1080 and 1366x768). Tall full-page captures were opened downscaled; detail claims on them were cross-checked against the viewport captures of the same screen.
* No baseline is approved by this report. Screenshots are not committed; they live under `src/frontend/qa-artifacts/` and are regenerated at the SHA above. Reproduction for every finding is the `qa:screens` capture of the named state (spec `e2e-qa/screens.spec.ts`).
* Language checks on all 84: the product name is «حسم» in Arabic and HASM in English on every screen (logo lockup, sidebar, page text): no branding finding. No Arabic spelling error was found in the visible strings (checked among others: دليل الحسابات، قيود اليومية، ميزان المراجعة، تقارير الأستاذ العام، الصناديق والحسابات البنكية، مسودة). Terms that match the glossary: debit, credit, trial balance, chart of accounts, journal entries. Terms in the glossary "Open terms" list (for example «حساب رئيسي (مجموعة)») are owner questions, not defects. The native date input shows `mm/dd/yyyy` in both languages because of the browser locale used by the capture (SETUP.md), not an application defect.
* Capture artefact (not a defect): in full-page captures the sidebar ends after one viewport height (for example `en/1920x1080/journal--long-text-many-rows.png`).

## Summary
| Severity | Count |
|---|---|
| Critical | 0 |
| High | 6 |
| Medium | 13 |
| Low | 12 |
| Total | 31 |

| Id | Severity | Category | Screen | Title |
|---|---|---|---|---|
| F-001 | Medium | spacing | all shell screens (e.g. chart-of-accounts, dashboard, journal) | Content column is start-aligned and capped, leaving about one third of the window empty at 1920 |
| F-002 | High | clipping-overflow | journal | Journal list: dates wrap onto two lines (2026-03- / 10) |
| F-003 | High | rtl-alignment | journal-new-entry; chart-of-accounts-new-account; company-settings | Select/combobox arrow overlaps the placeholder in RTL |
| F-004 | High | state (empty/loading/error) | chart-of-accounts | Server error shows a bare banner on an empty page (no title, no retry, no page header) |
| F-005 | High | rtl-alignment | trial-balance | Trial balance in Arabic has no hierarchy indentation (English indents) |
| F-006 | High | rtl-alignment | trial-balance | Trial balance period is shown end-to-start in Arabic (2026-03-31 .. 2026-01-01) |
| F-007 | High | component-inconsistency | trial-balance | Report tab strip (trial balance / general ledger) has no visible selected tab and does not use the shared Tabs |
| F-008 | Medium | clipping-overflow | dashboard; every shell screen | Sidebar group label truncated: «Company Managem...» |
| F-009 | Medium | other | journal; journal-new-entry; trial-balance | Amount decimals differ: 4 in the journal, 3 in the trial balance |
| F-010 | Medium | spacing | journal | Journal list columns are cramped: number column shows an em dash, type and status read as one phrase |
| F-011 | Medium | clipping-overflow | journal-new-entry | Journal line grid hides its last columns (Branch, Distribution) behind horizontal scroll at 1366 |
| F-012 | Medium | clipping-overflow | chart-of-accounts | Chart of accounts many rows: kind badge and type wrap to two lines while the name column is over-wide |
| F-013 | Medium | spacing | chart-of-accounts-new-account | New-account form: field order and grid gaps are uneven (names, code, parent) |
| F-014 | Medium | state (empty/loading/error) | chart-of-accounts | Loading state is bare text |
| F-015 | Medium | component-inconsistency | dashboard; all shell screens | Top bar mixes unrelated treatments: non-interactive grey user name, links, bordered language button, text glyphs |
| F-016 | Medium | component-inconsistency | chart-of-accounts; journal; trial-balance | Filter panels use three different layouts |
| F-017 | Medium | navigation | chart-of-accounts-new-account | "New account" form opens inline below the page, out of view |
| F-018 | Medium | component-inconsistency | chart-of-accounts; journal | Row action is a button in one list and a text link in another ("View" vs "Open") |
| F-019 | Low | arabic-spelling | chart-of-accounts | Level tag «م1» is cryptic in Arabic (L1 in English) |
| F-020 | Low | other | chart-of-accounts-new-account | Identical validation message repeated under both name fields |
| F-021 | Low | spacing | shell-view-menu | View menu: last item wraps to two lines |
| F-022 | Low | typography | learning-panel | Learning panel: text-glyph controls in Arabic |
| F-023 | Low | accounting-terminology | learning-panel | Learning example uses SYP / «ل.س» while the company currency is JOD |
| F-024 | Low | other | walkthrough | Walkthrough popover covers the data it explains and sits far from its target |
| F-025 | Low | component-inconsistency | dashboard | Dashboard: Quick access leaves an empty grid cell; icons repeat across unrelated cards |
| F-026 | Low | accessibility | journal-new-entry | Disabled Save draft gives its reason only in small grey text |
| F-027 | Low | other | chart-of-accounts; journal | First-visit tour banner pushes every page down by about 70 px |
| F-028 | Medium | component-inconsistency | journal | Journal list table has no header band, unlike the chart-of-accounts table |
| F-029 | Low | component-inconsistency | journal-new-entry | Journal line grid: the BRANCH column has no control in its cells |
| F-030 | Low | typography | sidebar; View menu; general ledger reports; company selection | English capitalization is inconsistent (Title Case vs sentence case, "POSTED" in capitals) |
| F-031 | Low | accounting-terminology | sidebar; general ledger reports | Possible owner terminology questions: «سياسة طريقة المسار» and «تقارير الأستاذ العام» |
| F-032 | Low | component-inconsistency | financial-statements; trial-balance | Shared Tabs strip scrolls sideways on narrow screens: the third statements tab is off-screen at 320 px (en, wide fonts) with no overflow cue (found in the PR 378 review) |
| F-033 | Low | state (empty/loading/error) | financial-statements; journal; stock-documents | Switching the statements tab while a report loads shows the previous kind's result under the new tab (pre-existing, no stale-response guard); the Journal and StockDocuments filter summaries print `from .. to` without per-date direction isolation (found in the PR 378 review) |

Review follow-up: F-001 was reclassified from High to Medium after review (nothing is clipped or broken). Every finding now carries an owner-visible effect (VISUAL-LOCALIZATION-QA section 4).

Known defects reported earlier and verified here with screenshots: Arabic journal dates wrapping (F-002), dropdown arrow over the placeholder in RTL (F-003), bare 500 state (F-004), truncated sidebar label (F-008), Arabic trial balance without indentation (F-005), 4 versus 3 decimals (F-009).

## Quick wins (small CSS or one-line changes, no behaviour change)
1. F-001: remove the overriding `margin-inline: 0` (or the first `.content` rule) so the content width rule is single and intentional.
2. F-002: `.ltr-value` plus `white-space: nowrap` on the journal date and amount cells.
3. F-005 and F-006: move the indentation to the cell and isolate each period date separately (the whole-range isolate is the cause).
4. F-012: `white-space: nowrap` on chips and the type cell.
5. F-003: remove the direction mismatch of the combobox input (`dir="auto"`) or pad both sides.
6. F-021 and F-020: menu `min-width` and a single group-level validation message.
7. F-008: tooltip or two-line wrap for the sidebar label while the wording is decided.

Larger items (need a shared component, in the order of DESIGN-SYSTEM-AUDIT.md): F-004 and F-014 (error and loading states), F-007 (Tabs), F-015 and F-016 (top bar, filter panel), F-018 (row action), F-009 (amount formatter, owner decision on precision).

## Findings (ordered by severity then breadth; F-028 to F-031 were added after the independent review of PR 373 and are listed last)

### F-001 Content column is start-aligned and capped, leaving about one third of the window empty at 1920
- Commit SHA: ca63a867fff5d4576169b925a8b00046ccc21a27
- Severity: Medium
- Category: spacing
- Screen: all shell screens (e.g. chart-of-accounts, dashboard, journal)
- Language: ar and en
- Viewport: 1920x1080
- State: default
- Screenshot: qa-artifacts/ar/1920x1080/dashboard--default.png; qa-artifacts/en/1920x1080/dashboard--default.png; qa-artifacts/en/1920x1080/chart-of-accounts--default.png
- Reproduction steps: 1. `cd src/frontend && npm ci && npm run qa:screens` (set QA_CHROMIUM_PATH if needed). 2. Open the files listed above; states used: default (spec `e2e-qa/screens.spec.ts`; the file name is `<screen>--<state>.png`).
- Observation: Content stops at about 1120 px next to the sidebar; 540 px of empty background remains (left side in ar, right side in en) while the top bar spans the full width. At 1366 the content fills the window, so the layout differs by size. Severity Medium (reclassified after review): nothing is clipped or broken; it is a layout inconsistency that affects every screen at wide windows and looks unfinished next to a full-width top bar. It stays first in the list because of its breadth.
- Owner-visible effect: Wide-screen users see the app pushed to one side with an empty third of the window; the app looks unfinished.
- Expected: Either centred content with symmetric margins or content that uses the available width, one rule for all screens (UI-1 shell).
- Recommended correction: Remove the conflicting rule: `.content` is set to `margin-inline: auto` at `app.css:20` and then overridden by `margin-inline: 0; max-width: var(--content-max)` at `app.css:250`. Decide centred versus fluid and record it; no redesign.
- Confidence: high

### F-002 Journal list: dates wrap onto two lines (2026-03- / 10)
- Note (slice 2, D-332): fixed in the journal list (nowrap + LTR date and base total); screenshots compared before and after in ar and en, 1366x768 and 1920x1080.
- Note (PR 374, D-330): the journal list now uses `data-table`, which adds cell padding, so the Arabic base total (`125.5000 JOD`) also wraps. The planned F-002 correction (`.ltr-value` plus `white-space: nowrap` on date and amount cells) covers it.
- Commit SHA: ca63a867fff5d4576169b925a8b00046ccc21a27
- Severity: High
- Category: clipping-overflow
- Screen: journal
- Language: ar and en
- Viewport: 1366x768 and 1920x1080
- State: long-text-many-rows
- Screenshot: qa-artifacts/ar/1366x768/journal--long-text-many-rows.png; qa-artifacts/ar/1920x1080/journal--long-text-many-rows.png; qa-artifacts/en/1366x768/journal--long-text-many-rows.png; qa-artifacts/en/1920x1080/journal--long-text-many-rows.png
- Reproduction steps: 1. `cd src/frontend && npm ci && npm run qa:screens` (set QA_CHROMIUM_PATH if needed). 2. Open the files listed above; states used: long-text-many-rows (spec `e2e-qa/screens.spec.ts`; the file name is `<screen>--<state>.png`).
- Observation: Every date breaks after the second hyphen, so a date reads as two fragments and every row doubles in height. Happens at both viewports and in both languages (known defect verified). Amount cells also wrap: `125.5000` then `JOD` on a second line (en and ar at 1366).
- Owner-visible effect: Users cannot scan journal dates; rows double in height and the list is harder to read.
- Expected: A date stays on one line; amounts stay on one line.
- Recommended correction: Date cell (`pages/Journal.tsx:398`) and amount cell: add the existing `.ltr-value` plus `white-space: nowrap`; give the date and total columns a minimum width.
- Confidence: high

### F-003 Select/combobox arrow overlaps the placeholder in RTL
- Commit SHA: ca63a867fff5d4576169b925a8b00046ccc21a27
- Severity: High
- Category: rtl-alignment
- Screen: journal-new-entry; chart-of-accounts-new-account; company-settings
- Language: ar (RTL)
- Viewport: 1366x768 and 1920x1080
- State: dialog (journal-new-entry) / validation (chart-of-accounts-new-account) / default (company-settings)
- Screenshot: qa-artifacts/ar/1366x768/journal-new-entry--dialog.png (account picker, placeholder «اختر الحساب» cut by the arrow); qa-artifacts/ar/1366x768/chart-of-accounts-new-account--validation.png (parent account placeholder); qa-artifacts/ar/1366x768/company-settings--default.png (time zone placeholder); same files at 1920x1080
- Reproduction steps: 1. `cd src/frontend && npm ci && npm run qa:screens` (set QA_CHROMIUM_PATH if needed). 2. Open the files listed above; states used: dialog (journal-new-entry); validation (chart-of-accounts-new-account); default (company-settings) (spec `e2e-qa/screens.spec.ts`; the file name is `<screen>--<state>.png`).
- Observation: The arrow is drawn on top of the Arabic placeholder, cutting letters (known defect verified). In English (en/1366x768/journal-new-entry--dialog.png) the arrow sits at the end and the text is clean.
- Owner-visible effect: Arabic users see a cut-off placeholder in account pickers, so it is unclear what to choose.
- Expected: Arrow in the inline-end area with reserved padding in both directions.
- Recommended correction: Root cause (corrected after review): the caret already sits at `inset-inline-end` and the input padding is logical (`app.css:322,325`), but the input has `dir="auto"` (`packages/ui/src/Combobox.tsx:209`). An empty input (placeholder) or one with Latin text resolves to LTR, so its `padding-inline-end` is on the physical right while the caret is at the inline-end of the RTL container (left): the placeholder runs under the caret. Fix: reserve the caret space on the container side regardless of the input direction (for example padding on both sides of the input, or let the input inherit the page direction and isolate only the typed value).
- Confidence: high

### F-004 Server error shows a bare banner on an empty page (no title, no retry, no page header)
- Commit SHA: ca63a867fff5d4576169b925a8b00046ccc21a27
- Severity: High
- Category: state (empty/loading/error)
- Screen: chart-of-accounts
- Language: ar and en
- Viewport: 1366x768 and 1920x1080
- State: error
- Screenshot: qa-artifacts/ar/1366x768/chart-of-accounts--error.png; qa-artifacts/en/1366x768/chart-of-accounts--error.png; qa-artifacts/ar/1920x1080/chart-of-accounts--error.png; qa-artifacts/en/1920x1080/chart-of-accounts--error.png
- Reproduction steps: 1. `cd src/frontend && npm ci && npm run qa:screens` (set QA_CHROMIUM_PATH if needed). 2. Open the files listed above; states used: error (spec `e2e-qa/screens.spec.ts`; the file name is `<screen>--<state>.png`).
- Observation: HTTP 500 gives one red line «تعذر تنفيذ الطلب. حاول مرة أخرى.» / "The request could not be completed. Please try again." and an otherwise blank page: no page title, no explanation of what failed, no Retry button (known defect verified).
- Owner-visible effect: A failed load looks like a broken application: the user does not know what failed or how to continue.
- Expected: A shared error state: page header kept, plain-language cause, Retry action.
- Recommended correction: Add one shared `ErrorState` component (title, message, Retry) for page-load failures; see DESIGN-SYSTEM-AUDIT.md step 3.
- Status: shared `ErrorState` (page header, cause, Retry) exists and is used by the chart of accounts, journal and the list pages of slice 4 (D-345 era; `uiRemediationSlice4.test.tsx`); its busy Retry cue was added by slice 6 (F-036). Verified in code and by the slice 6 QA state `chart-of-accounts--error`.
- Confidence: high

### F-005 Trial balance in Arabic has no hierarchy indentation (English indents)
- Commit SHA: ca63a867fff5d4576169b925a8b00046ccc21a27
- Severity: High
- Category: rtl-alignment
- Screen: trial-balance
- Language: ar (RTL)
- Viewport: 1366x768 and 1920x1080
- State: with-data
- Screenshot: qa-artifacts/ar/1366x768/trial-balance--with-data.png vs en/1366x768/trial-balance--with-data.png; qa-artifacts/ar/1920x1080/trial-balance--with-data.png
- Reproduction steps: 1. `cd src/frontend && npm ci && npm run qa:screens` (set QA_CHROMIUM_PATH if needed). 2. Open the files listed above; states used: with-data (spec `e2e-qa/screens.spec.ts`; the file name is `<screen>--<state>.png`).
- Observation: Parent rows (1, 4) and child rows (1101, 4101) have their codes flush at the same edge in Arabic; in English the child codes are indented. The tree levels cannot be read in Arabic (known defect verified).
- Owner-visible effect: Arabic users cannot see which accounts are parents or children in the trial balance.
- Expected: Same visible indentation in both directions.
- Recommended correction: Indentation is a `padding-inline-start` on an inline `<bdi dir="ltr">` (`pages/LedgerReports.tsx:269`), which does not move text (the padding lands on the inline-end side of a start-aligned cell; padding on the `td` does). Apply the logical padding to the `td` (an element in the cell's own direction); making the bdi `display: inline-block` would not help because `dir="ltr"` keeps its start padding on the physical left.
- Confidence: high

### F-006 Trial balance period is shown end-to-start in Arabic (2026-03-31 .. 2026-01-01)
- Commit SHA: ca63a867fff5d4576169b925a8b00046ccc21a27
- Severity: High
- Category: rtl-alignment
- Screen: trial-balance
- Language: ar (RTL)
- Viewport: 1366x768 and 1920x1080
- State: with-data
- Screenshot: qa-artifacts/ar/1366x768/trial-balance--with-data.png; qa-artifacts/ar/1920x1080/trial-balance--with-data.png; compare en/1366x768/trial-balance--with-data.png (2026-01-01 .. 2026-03-31)
- Reproduction steps: 1. `cd src/frontend && npm ci && npm run qa:screens` (set QA_CHROMIUM_PATH if needed). 2. Open the files listed above; states used: with-data (spec `e2e-qa/screens.spec.ts`; the file name is `<screen>--<state>.png`).
- Observation: In the Arabic report header the period reads `2026-03-31 .. 2026-01-01`: the report header already wraps the whole period in one `<bdi dir="ltr">` (`reportComponents.tsx:54`; the filter summary does the same at `LedgerReports.tsx:163`), and inside an RTL line that isolate is placed so the to-date lands next to the Arabic label. A reader sees an inverted period on a financial report. Escalation candidate to Critical if the owner treats period wording as financial wording.
- Owner-visible effect: Arabic users read the reporting period backwards on a financial report, which can mislead.
- Expected: Period always reads from-date then to-date.
- Recommended correction: The existing whole-range LTR isolate is the cause, so do not add another one. Isolate EACH date separately (`<bdi dir="ltr">` per date) so the range follows the paragraph direction (from-date first in reading order); any localized separator wording is left to the owner.
- Confidence: high

### F-007 Report tab strip (trial balance / general ledger) has no visible selected tab and does not use the shared Tabs
- Commit SHA: ca63a867fff5d4576169b925a8b00046ccc21a27
- Severity: High
- Category: component-inconsistency
- Screen: trial-balance
- Language: ar and en
- Viewport: 1366x768 and 1920x1080
- State: default
- Screenshot: qa-artifacts/ar/1366x768/trial-balance--default.png; qa-artifacts/en/1366x768/trial-balance--default.png; compare en/1366x768/company-settings--default.png (shared Tabs, underline and mint fill)
- Reproduction steps: 1. `cd src/frontend && npm ci && npm run qa:screens` (set QA_CHROMIUM_PATH if needed). 2. Open the files listed above; states used: default (spec `e2e-qa/screens.spec.ts`; the file name is `<screen>--<state>.png`).
- Observation: Two identical boxed buttons; nothing shows which report is active. The company-settings tabs show an underline and fill. Violates the permanent Tabs standard (PHASE-UI-1).
- Owner-visible effect: Users cannot tell which report is shown and the tabs behave differently from the rest of the app.
- Expected: Shared `Tabs` with selected state, keyboard behaviour and indicators.
- Recommended correction: Replace the hand-rolled tablist (`pages/LedgerReports.tsx:177`, `pages/FinancialStatements.tsx:124`) with `Tabs` from `packages/ui`.
- Confidence: high

### F-008 Sidebar group label truncated: «Company Managem...»
- Commit SHA: ca63a867fff5d4576169b925a8b00046ccc21a27
- Severity: Medium
- Category: clipping-overflow
- Screen: dashboard; every shell screen
- Language: en (LTR)
- Viewport: 1366x768 and 1920x1080
- State: default
- Screenshot: qa-artifacts/en/1366x768/dashboard--default.png; qa-artifacts/en/1366x768/chart-of-accounts--default.png; qa-artifacts/en/1920x1080/dashboard--default.png
- Reproduction steps: 1. `cd src/frontend && npm ci && npm run qa:screens` (set QA_CHROMIUM_PATH if needed). 2. Open the files listed above; states used: default (spec `e2e-qa/screens.spec.ts`; the file name is `<screen>--<state>.png`).
- Observation: The primary navigation group shows `Company Managem...` with an ellipsis (known defect verified). Arabic «إدارة الشركة» fits.
- Owner-visible effect: Users cannot read the full name of a main menu group in English.
- Expected: Full label readable (sidebar labels are `white-space: nowrap` with ellipsis, `app.css:257`).
- Recommended correction: Allow two-line labels in the sidebar or shorten the English label after an owner decision on wording; add a title tooltip meanwhile.
- Confidence: high

### F-009 Amount decimals differ: 4 in the journal, 3 in the trial balance
- Commit SHA: ca63a867fff5d4576169b925a8b00046ccc21a27
- Severity: Medium
- Category: other
- Screen: journal; journal-new-entry; trial-balance
- Language: ar and en
- Viewport: 1366x768 and 1920x1080
- State: long-text-many-rows (journal) / validation (journal-new-entry) / with-data (trial-balance)
- Screenshot: qa-artifacts/en/1366x768/journal--long-text-many-rows.png (125.5000 JOD); qa-artifacts/en/1366x768/journal-new-entry--validation.png (125.5000, 100.0000); qa-artifacts/en/1366x768/trial-balance--with-data.png (1,500.000)
- Reproduction steps: 1. `cd src/frontend && npm ci && npm run qa:screens` (set QA_CHROMIUM_PATH if needed). 2. Open the files listed above; states used: long-text-many-rows (journal); validation (journal-new-entry); with-data (trial-balance) (spec `e2e-qa/screens.spec.ts`; the file name is `<screen>--<state>.png`).
- Observation: Journal totals show 4 decimals without grouping; the trial balance shows 3 decimals with grouping (known defect verified). The mock supplies the journal strings, so the real backend must be checked before concluding which side is wrong.
- Owner-visible effect: Users may see different precision for the same currency on different screens and doubt the numbers.
- Expected: One display rule per currency (JOD has 3 minor units) across screens; the rule is a policy decision, not an agent decision.
- Recommended correction: Route all amounts through one formatter driven by currency decimals (DESIGN-SYSTEM-AUDIT.md 2.2, step 6). Owner decision needed on the displayed precision.
- Confidence: medium (journal strings come from the mock, trial balance from canned data)
- Status (number-formatting slice 1, D-340): the journal, ledger report, statement, fiscal-closing and approval endpoints send 4-decimal strings (`ToString("0.0000")`) while cash, inventory and commercial endpoints send JSON numbers, so the mock was faithful for the journal; the journal list, entry totals and information panel now show the currency decimals like the trial balance. Remaining screens: `docs/NUMBER-FORMATTING-POLICY.md` section 4.

### F-010 Journal list columns are cramped: number column shows an em dash, type and status read as one phrase
- Status: FIXED by UI remediation slice 5 (D-345): the status is a shared `.chip` in its own cell, the type cell has end padding, and a missing number is a quiet dash that is read out as "(no number yet)".
- Commit SHA: ca63a867fff5d4576169b925a8b00046ccc21a27
- Severity: Medium
- Category: spacing
- Screen: journal
- Language: ar and en
- Viewport: 1366x768 and 1920x1080
- State: long-text-many-rows
- Screenshot: qa-artifacts/ar/1366x768/journal--long-text-many-rows.png; qa-artifacts/en/1366x768/journal--long-text-many-rows.png
- Reproduction steps: 1. `cd src/frontend && npm ci && npm run qa:screens` (set QA_CHROMIUM_PATH if needed). 2. Open the files listed above; states used: long-text-many-rows (spec `e2e-qa/screens.spec.ts`; the file name is `<screen>--<state>.png`).
- Observation: Type and status sit with no gap («عادي مسودة», "Normal Draft") and read like one label; the Number column is `—` for every draft; the description column takes most of the width.
- Owner-visible effect: Journal list status and type are hard to distinguish; scanning drafts is slow.
- Expected: Clear column separation; draft shown as a status badge like the chart of accounts.
- Recommended correction: Use the shared badge for status, set column widths and cell padding for `.data-table` in this screen.
- Confidence: high

### F-011 Journal line grid hides its last columns (Branch, Distribution) behind horizontal scroll at 1366
- Status: FIXED by UI remediation slice 5 (D-345): minimum widths lowered so all eight columns fit a 1366 card (en and ar; e2e `mobile-slice5.spec.ts`), CSS scroll shadows and the existing focusable region on narrower cards; phones scroll inside the card with the last column reachable.
- Commit SHA: ca63a867fff5d4576169b925a8b00046ccc21a27
- Severity: Medium
- Category: clipping-overflow
- Screen: journal-new-entry
- Language: ar and en
- Viewport: 1366x768
- State: dialog / validation
- Screenshot: qa-artifacts/en/1366x768/journal-new-entry--dialog.png (BRANCH header cut at the card edge); qa-artifacts/ar/1366x768/journal-new-entry--dialog.png (last two headers squeezed)
- Reproduction steps: 1. `cd src/frontend && npm ci && npm run qa:screens` (set QA_CHROMIUM_PATH if needed). 2. Open the files listed above; states used: dialog; validation (spec `e2e-qa/screens.spec.ts`; the file name is `<screen>--<state>.png`).
- Observation: Header `BRANCH` is cut off at the right edge in English; in Arabic the last two headers are cramped at the far left. The grid has `min-width: 64rem` (`app.css:354`) inside a card narrower than that. At 1920 all columns fit.
- Owner-visible effect: Users may not reach the Branch and Distribution columns on small screens.
- Expected: All columns reachable and visibly scrollable, or hidden columns offered through the Columns menu.
- Recommended correction: Reduce the grid minimum width or collapse optional columns by default; show a scroll shadow.
- Confidence: medium (scroll behaviour not exercised)

### F-012 Chart of accounts many rows: kind badge and type wrap to two lines while the name column is over-wide
- Note (slice 2, D-332): fixed by `white-space: nowrap` on the shared `.chip` and the type cell.
- Commit SHA: ca63a867fff5d4576169b925a8b00046ccc21a27
- Severity: Medium
- Category: clipping-overflow
- Screen: chart-of-accounts
- Language: ar and en
- Viewport: 1366x768 and 1920x1080
- State: long-text-many-rows
- Screenshot: qa-artifacts/ar/1366x768/chart-of-accounts--long-text-many-rows.png; qa-artifacts/en/1366x768/chart-of-accounts--long-text-many-rows.png; qa-artifacts/ar/1920x1080/chart-of-accounts--long-text-many-rows.png
- Reproduction steps: 1. `cd src/frontend && npm ci && npm run qa:screens` (set QA_CHROMIUM_PATH if needed). 2. Open the files listed above; states used: long-text-many-rows (spec `e2e-qa/screens.spec.ts`; the file name is `<screen>--<state>.png`).
- Observation: «فرعي (قابل للترحيل)» and «مصروفات · مدين» break onto two lines in every row, raising row height and breaking vertical rhythm; long names take the width the other columns need. Worse in Arabic than in English.
- Owner-visible effect: Account lists are taller and less tidy than needed; badges look broken.
- Expected: Badge on one line; columns sized by content.
- Recommended correction: `white-space: nowrap` on `.chip` and the type cell; give the name column a max width.
- Confidence: high

### F-013 New-account form: field order and grid gaps are uneven (names, code, parent)
- Commit SHA: ca63a867fff5d4576169b925a8b00046ccc21a27
- Severity: Medium
- Category: spacing
- Screen: chart-of-accounts-new-account
- Language: ar and en
- Viewport: 1366x768 and 1920x1080
- State: validation
- Screenshot: qa-artifacts/ar/1366x768/chart-of-accounts-new-account--validation.png; qa-artifacts/en/1366x768/chart-of-accounts-new-account--validation.png; qa-artifacts/en/1920x1080/chart-of-accounts-new-account--validation.png
- Reproduction steps: 1. `cd src/frontend && npm ci && npm run qa:screens` (set QA_CHROMIUM_PATH if needed). 2. Open the files listed above; states used: validation (spec `e2e-qa/screens.spec.ts`; the file name is `<screen>--<state>.png`).
- Observation: The first group places the auto-code checkbox, the "Automatic" badge, Code and Arabic name on one row and English name and Parent on the next with unequal heights and empty cells; in Arabic the English name sits at the start edge and the Arabic name at the far end. Helper text lengths misalign the rows.
- Owner-visible effect: The create-account form feels disordered; the Arabic and English name fields are not where users expect them.
- Expected: A regular grid in reading order (code, parent, names) with consistent row alignment.
- Recommended correction: Fix the field order and give the grid explicit rows; align the checkbox with the code field.
- Confidence: medium

### F-014 Loading state is bare text
- Commit SHA: ca63a867fff5d4576169b925a8b00046ccc21a27
- Severity: Medium
- Category: state (empty/loading/error)
- Screen: chart-of-accounts
- Language: ar and en
- Viewport: 1366x768 and 1920x1080
- State: loading
- Screenshot: qa-artifacts/ar/1366x768/chart-of-accounts--loading.png; qa-artifacts/en/1366x768/chart-of-accounts--loading.png; qa-artifacts/en/1920x1080/chart-of-accounts--loading.png
- Reproduction steps: 1. `cd src/frontend && npm ci && npm run qa:screens` (set QA_CHROMIUM_PATH if needed). 2. Open the files listed above; states used: loading (spec `e2e-qa/screens.spec.ts`; the file name is `<screen>--<state>.png`).
- Observation: Only «جارٍ التحميل...» / "Loading..." at the top of an empty page: no page title, no skeleton or spinner, text flush at the content edge.
- Owner-visible effect: Users see an empty page while loading and cannot tell whether the screen works.
- Expected: Page header remains; shared loading indicator.
- Recommended correction: Shared `Loading` with a spinner or skeleton and the page header (DESIGN-SYSTEM-AUDIT.md step 3).
- Status: FIXED by UI remediation slice 6 (D-349): the shared `Loading` has a spinner (static under reduced motion) and, with a `title`, keeps the page header (chart of accounts and journal adopt it; the other 55 uses get the spinner). QA state `journal--loading` added.
- Confidence: high

### F-015 Top bar mixes unrelated treatments: non-interactive grey user name, links, bordered language button, text glyphs
- Commit SHA: ca63a867fff5d4576169b925a8b00046ccc21a27
- Severity: Medium
- Category: component-inconsistency
- Screen: dashboard; all shell screens
- Language: ar and en
- Viewport: 1366x768 and 1920x1080
- State: default
- Screenshot: qa-artifacts/ar/1366x768/dashboard--default.png; qa-artifacts/en/1366x768/dashboard--default.png
- Reproduction steps: 1. `cd src/frontend && npm ci && npm run qa:screens` (set QA_CHROMIUM_PATH if needed). 2. Open the files listed above; states used: default (spec `e2e-qa/screens.spec.ts`; the file name is `<screen>--<state>.png`).
- Observation: Company name (bold), `Amal` (grey, not a link, Latin in the Arabic UI), teal links, `☆` and `▾` as text glyphs, the language switch as an outlined button, Sign out as a link. Spacing between items is irregular (wide gaps around Security and the star).
- Owner-visible effect: The top bar looks improvised; users cannot tell which items are clickable.
- Expected: One item style per role; icons from the SVG set; account items grouped.
- Recommended correction: Shared top-bar item variants and SVG caret/star icons; grouping of user, notes, security and sign out needs a UX decision.
- Confidence: high

### F-016 Filter panels use three different layouts
- Commit SHA: ca63a867fff5d4576169b925a8b00046ccc21a27
- Severity: Medium
- Category: component-inconsistency
- Screen: chart-of-accounts; journal; trial-balance
- Language: ar and en
- Viewport: 1366x768 and 1920x1080
- State: default (chart-of-accounts) / empty (journal) / default (trial-balance)
- Screenshot: qa-artifacts/en/1366x768/chart-of-accounts--default.png (three columns); qa-artifacts/en/1366x768/journal--empty.png (stacked, full width); qa-artifacts/en/1920x1080/trial-balance--default.png (stacked, very wide date inputs)
- Reproduction steps: 1. `cd src/frontend && npm ci && npm run qa:screens` (set QA_CHROMIUM_PATH if needed). 2. Open the files listed above; states used: default (chart-of-accounts); empty (journal); default (trial-balance) (spec `e2e-qa/screens.spec.ts`; the file name is `<screen>--<state>.png`).
- Observation: The chart of accounts lays filters out in a three-column row; the journal and the reports stack every filter full width, so a date field is about 1000 px wide at 1920 and the apply button sits far below.
- Owner-visible effect: Filters look different on each screen; users must re-learn the layout.
- Expected: One filter-panel layout (responsive grid) for all list and report screens.
- Recommended correction: Shared `FilterPanel` grid used by the three screens.
- Status: FIXED by UI remediation slice 6 (D-349): the shared `CollapsibleFilters` body is one responsive grid on every screen that uses it (chart of accounts, journal, reports, stock, inventory items, commercial documents, classification); the per-page toolbar wrappers were removed.
- Confidence: high

### F-017 "New account" form opens inline below the page, out of view
- Commit SHA: ca63a867fff5d4576169b925a8b00046ccc21a27
- Severity: Medium
- Category: navigation
- Screen: chart-of-accounts-new-account
- Language: ar and en
- Viewport: 1366x768 and 1920x1080
- State: dialog
- Screenshot: qa-artifacts/ar/1366x768/chart-of-accounts-new-account--dialog.png; qa-artifacts/en/1920x1080/chart-of-accounts-new-account--dialog.png
- Reproduction steps: 1. `cd src/frontend && npm ci && npm run qa:screens` (set QA_CHROMIUM_PATH if needed). 2. Open the files listed above; states used: dialog (spec `e2e-qa/screens.spec.ts`; the file name is `<screen>--<state>.png`).
- Observation: After pressing New account, the capture still shows the top of the page; the form is a card appended below the numbering card (needs scrolling). The state is named dialog but no dialog is shown.
- Owner-visible effect: Users who click New account may not notice that a form appeared below the fold.
- Expected: Form visible after the action (dialog, panel, or scroll to form with focus).
- Recommended correction: Scroll and focus the form on open, or use the shared Dialog (DESIGN-SYSTEM-AUDIT.md step 4).
- Status: FIXED by UI remediation slice 8 (D-361; Audit 001 F-101): New/Edit account is an Editor View like the journal entry (own page header with Back, heading focused, window at the top, list state and scroll restored on return); the screen state is now named `editor`, asserted inside the first viewport (`e2e-qa/screens.spec.ts`, `uiRemediationSlice8.test.tsx`). Also fixes F-020 / Audit 001 F-114 (one shared name message, group `Account name`, aria-describedby on both inputs) and the residual of F-003 / Audit 001 F-107 (the parent combobox takes the full row, so the placeholder is not ellipsized; asserted by scrollWidth). The Arabic «حسابات التسوية» wording is untouched (separate reviewed slice).
- Confidence: medium (scroll after click may happen outside the capture)

### F-018 Row action is a button in one list and a text link in another ("View" vs "Open")
- Commit SHA: ca63a867fff5d4576169b925a8b00046ccc21a27
- Severity: Medium
- Category: component-inconsistency
- Screen: chart-of-accounts; journal
- Language: ar and en
- Viewport: 1366x768
- State: default (chart-of-accounts) / long-text-many-rows (journal)
- Screenshot: qa-artifacts/en/1366x768/chart-of-accounts--default.png; qa-artifacts/en/1366x768/journal--long-text-many-rows.png; qa-artifacts/ar/1366x768/journal--long-text-many-rows.png
- Reproduction steps: 1. `cd src/frontend && npm ci && npm run qa:screens` (set QA_CHROMIUM_PATH if needed). 2. Open the files listed above; states used: default (chart-of-accounts); long-text-many-rows (journal) (spec `e2e-qa/screens.spec.ts`; the file name is `<screen>--<state>.png`).
- Observation: Outlined `View` button in the chart; small teal `Open` / «فتح» link in the journal list with a very small hit area.
- Owner-visible effect: Users learn two ways to open a record, and the small link is harder to hit.
- Expected: One row-action pattern.
- Recommended correction: Use the same row-action component in both tables.
- Status: FIXED by UI remediation slice 6 (D-349): one shared `RowAction` (plain outlined button); the journal list no longer uses the ghost button, and the chart, commercial documents, stock documents, parties, stocktakes and classification view buttons use it. The remaining view/open buttons (cash vouchers, cash transfers, imports, stock balances, party approvals) moved to `RowAction` in UI remediation slice 7 (markup swap, same behaviour).
- Confidence: high

### F-019 Level tag «م1» is cryptic in Arabic (L1 in English)
- Commit SHA: ca63a867fff5d4576169b925a8b00046ccc21a27
- Severity: Low
- Category: arabic-spelling
- Screen: chart-of-accounts
- Language: ar (RTL)
- Viewport: 1366x768 and 1920x1080
- State: default
- Screenshot: qa-artifacts/ar/1366x768/chart-of-accounts--default.png; qa-artifacts/ar/1920x1080/chart-of-accounts--default.png
- Reproduction steps: 1. `cd src/frontend && npm ci && npm run qa:screens` (set QA_CHROMIUM_PATH if needed). 2. Open the files listed above; states used: default (spec `e2e-qa/screens.spec.ts`; the file name is `<screen>--<state>.png`).
- Observation: A small grey `م1` follows each code with no visible explanation (the full text is only a tooltip).
- Owner-visible effect: Arabic users may not understand the small level tag.
- Expected: Wording from the glossary; none exists for level: an owner question, not an agent decision.
- Recommended correction: Show «المستوى 1» or hide the tag; record the term in the glossary after owner confirmation.
- Confidence: medium

### F-020 Identical validation message repeated under both name fields
- Commit SHA: ca63a867fff5d4576169b925a8b00046ccc21a27
- Severity: Low
- Category: other
- Screen: chart-of-accounts-new-account
- Language: ar and en
- Viewport: 1366x768 and 1920x1080
- State: validation
- Screenshot: qa-artifacts/ar/1920x1080/chart-of-accounts-new-account--validation.png; qa-artifacts/en/1920x1080/chart-of-accounts-new-account--validation.png
- Reproduction steps: 1. `cd src/frontend && npm ci && npm run qa:screens` (set QA_CHROMIUM_PATH if needed). 2. Open the files listed above; states used: validation (spec `e2e-qa/screens.spec.ts`; the file name is `<screen>--<state>.png`).
- Observation: "Enter the account name in Arabic or English (at least one)" appears twice, plus a top banner "Fix the errors shown". The rule is one-of-two, so two red fields suggest both are required.
- Owner-visible effect: Users see the same error twice and may think both names are mandatory.
- Expected: One group-level message; fields marked as an either-or pair.
- Recommended correction: Show the message once at group level.
- Confidence: high

### F-021 View menu: last item wraps to two lines
- Commit SHA: ca63a867fff5d4576169b925a8b00046ccc21a27
- Severity: Low
- Category: spacing
- Screen: shell-view-menu
- Language: ar and en
- Viewport: 1366x768 and 1920x1080
- State: menu-open
- Screenshot: qa-artifacts/ar/1366x768/shell-view-menu--menu-open.png; qa-artifacts/en/1366x768/shell-view-menu--menu-open.png
- Reproduction steps: 1. `cd src/frontend && npm ci && npm run qa:screens` (set QA_CHROMIUM_PATH if needed). 2. Open the files listed above; states used: menu-open (spec `e2e-qa/screens.spec.ts`; the file name is `<screen>--<state>.png`).
- Observation: "Reset Workspace Layout" / «إعادة ضبط تخطيط مساحة العمل» wraps; the menu width is set by the longest short item. Radio dots are fine in both directions.
- Owner-visible effect: The last View menu item is split over two lines; minor polish.
- Expected: Single-line items or a wider menu.
- Recommended correction: Set a `min-width` for `.view-menu-list` in `app.css`.
- Confidence: high

### F-022 Learning panel: text-glyph controls in Arabic
- Commit SHA: ca63a867fff5d4576169b925a8b00046ccc21a27
- Severity: Low
- Category: typography
- Screen: learning-panel
- Language: ar (RTL)
- Viewport: 1366x768 and 1920x1080
- State: default
- Screenshot: qa-artifacts/ar/1366x768/learning-panel--default.png; qa-artifacts/ar/1920x1080/learning-panel--default.png
- Reproduction steps: 1. `cd src/frontend && npm ci && npm run qa:screens` (set QA_CHROMIUM_PATH if needed). 2. Open the files listed above; states used: default (spec `e2e-qa/screens.spec.ts`; the file name is `<screen>--<state>.png`).
- Observation: Collapse `▸` and close `×` are text glyphs and the arrow is not mirrored in RTL. Numeral shape (Latin versus Arabic-Indic) follows the company numeral setting and is not reported.
- Owner-visible effect: Arabic users see an unmirrored arrow; minor polish.
- Expected: SVG icons that mirror in RTL.
- Recommended correction: Use the SVG icon set for the panel header.
- Confidence: medium

### F-023 Learning example uses SYP / «ل.س» while the company currency is JOD
- Commit SHA: ca63a867fff5d4576169b925a8b00046ccc21a27
- Severity: Low
- Category: accounting-terminology
- Screen: learning-panel
- Language: ar and en
- Viewport: 1366x768 and 1920x1080
- State: default
- Screenshot: qa-artifacts/ar/1920x1080/learning-panel--default.png; qa-artifacts/en/1920x1080/learning-panel--default.png
- Reproduction steps: 1. `cd src/frontend && npm ci && npm run qa:screens` (set QA_CHROMIUM_PATH if needed). 2. Open the files listed above; states used: default (spec `e2e-qa/screens.spec.ts`; the file name is `<screen>--<state>.png`).
- Observation: The example shows 500,000 SYP («ل.س»); the base currency in the same session is JOD. It may be intended as generic teaching text.
- Owner-visible effect: Learning example may confuse users whose company currency is different.
- Expected: Neutral example currency or the company's base currency; wording is a content decision.
- Recommended correction: Owner question: which example currency the learning content should use.
- Confidence: low (content intent unknown)

### F-024 Walkthrough popover covers the data it explains and sits far from its target
- Commit SHA: ca63a867fff5d4576169b925a8b00046ccc21a27
- Severity: Low
- Category: other
- Screen: walkthrough
- Language: ar and en
- Viewport: 1366x768 and 1920x1080
- State: step-1
- Screenshot: qa-artifacts/ar/1366x768/walkthrough--step-1.png; qa-artifacts/en/1366x768/walkthrough--step-1.png; qa-artifacts/en/1920x1080/walkthrough--step-1.png
- Reproduction steps: 1. `cd src/frontend && npm ci && npm run qa:screens` (set QA_CHROMIUM_PATH if needed). 2. Open the files listed above; states used: step-1 (spec `e2e-qa/screens.spec.ts`; the file name is `<screen>--<state>.png`).
- Observation: At 1366 the popover (bottom corner) hides the status and View cells of the first rows; at 1920 it sits about 800 px below the highlighted button.
- Owner-visible effect: The tour hides the data it explains.
- Expected: Popover next to the target, not over related data.
- Recommended correction: Anchor the popover to the target with collision avoidance.
- Confidence: medium

### F-025 Dashboard: Quick access leaves an empty grid cell; icons repeat across unrelated cards
- Commit SHA: ca63a867fff5d4576169b925a8b00046ccc21a27
- Severity: Low
- Category: component-inconsistency
- Screen: dashboard
- Language: ar and en
- Viewport: 1366x768 and 1920x1080
- State: default
- Screenshot: qa-artifacts/ar/1366x768/dashboard--default.png; qa-artifacts/en/1366x768/dashboard--default.png
- Reproduction steps: 1. `cd src/frontend && npm ci && npm run qa:screens` (set QA_CHROMIUM_PATH if needed). 2. Open the files listed above; states used: default (spec `e2e-qa/screens.spec.ts`; the file name is `<screen>--<state>.png`).
- Observation: Three quick-access cards in a two-column grid leave one blank cell; the base-currency KPI uses a document icon and the Currencies card a calculator icon; Setup status and Edition share the gear.
- Owner-visible effect: The dashboard looks unbalanced and some icons do not match their meaning.
- Expected: Icons that match the concept; balanced grid.
- Recommended correction: Pick distinct icons from the SVG set; let the grid fill rows.
- Confidence: medium

### F-026 Disabled Save draft gives its reason only in small grey text
- Commit SHA: ca63a867fff5d4576169b925a8b00046ccc21a27
- Severity: Low
- Category: accessibility
- Screen: journal-new-entry
- Language: ar and en
- Viewport: 1366x768 and 1920x1080
- State: validation
- Screenshot: qa-artifacts/ar/1366x768/journal-new-entry--validation.png; qa-artifacts/en/1366x768/journal-new-entry--validation.png
- Reproduction steps: 1. `cd src/frontend && npm ci && npm run qa:screens` (set QA_CHROMIUM_PATH if needed). 2. Open the files listed above; states used: validation (spec `e2e-qa/screens.spec.ts`; the file name is `<screen>--<state>.png`).
- Observation: Save draft is faded; the reason ("Choose an account for every line") is 12 px grey text under the grid, not near the button.
- Owner-visible effect: Users may not notice why Save draft is disabled.
- Expected: Reason shown next to the disabled action or in an error list at the top.
- Recommended correction: Move the message next to the button and mark the rows that miss an account.
- Confidence: medium

### F-027 First-visit tour banner pushes every page down by about 70 px
- Commit SHA: ca63a867fff5d4576169b925a8b00046ccc21a27
- Severity: Low
- Category: other
- Screen: chart-of-accounts; journal
- Language: ar and en
- Viewport: 1366x768 and 1920x1080
- State: default / empty
- Screenshot: qa-artifacts/en/1366x768/chart-of-accounts--default.png; qa-artifacts/ar/1366x768/journal--empty.png
- Reproduction steps: 1. `cd src/frontend && npm ci && npm run qa:screens` (set QA_CHROMIUM_PATH if needed). 2. Open the files listed above; states used: default; empty (spec `e2e-qa/screens.spec.ts`; the file name is `<screen>--<state>.png`).
- Observation: The walkthrough offer appears at the top of each captured screen; the capture starts with fresh preferences, so a returning user may not see it. Two heavy blue info banners follow on the chart page.
- Owner-visible effect: Every page starts with a banner, which feels noisy for experienced users.
- Expected: A compact, dismissible hint that does not stack with other banners.
- Recommended correction: Confirm with the owner whether the per-page banner should persist after dismissal; no change to the tour logic proposed.
- Confidence: low (first-visit state)

### F-028 Journal list table has no header band, unlike the chart-of-accounts table
- Note (slice 2, D-332): the remaining 27 `className="table"` tables now use table-wrap + data-table; guarded by `tableStyle.test.ts`.
- Follow-up (slice 2 review): `.table-wrap` is not keyboard focusable; add `role="region"`, an accessible label and `tabIndex={0}` (pattern in `visual/cards.tsx`) with a label key per table.
- Commit SHA: ca63a867fff5d4576169b925a8b00046ccc21a27
- Severity: Medium
- Category: component-inconsistency
- Screen: journal
- Language: ar and en
- Viewport: 1366x768 and 1920x1080
- State: long-text-many-rows
- Screenshot: qa-artifacts/en/1920x1080/journal--long-text-many-rows.png vs en/1920x1080/chart-of-accounts--default.png; qa-artifacts/ar/1366x768/journal--long-text-many-rows.png
- Reproduction steps: 1. `cd src/frontend && npm ci && npm run qa:screens` (set QA_CHROMIUM_PATH if needed). 2. Open the files listed above; states used: long-text-many-rows (spec `e2e-qa/screens.spec.ts`; the file name is `<screen>--<state>.png`).
- Observation: The chart of accounts has a shaded header row with small capitals; the journal list header is plain text on white with the same weight as the rows, and its column labels are crowded ("Type Status Total (base)"). Seen first in the independent review of PR 370 and verified here.
- Owner-visible effect: Journal list looks unfinished compared with other lists.
- Expected: The same `.data-table` header treatment on every list.
- Recommended correction: Give the journal list the shared table header style (the table uses `className="table"` at `Journal.tsx:393`, a class with no style rule, the same undefined class reported for `Pricing.tsx` in DESIGN-SYSTEM-AUDIT 2.2; it probably also explains the missing cell padding behind F-002 and F-010).
- Confidence: high
- Status (PR 374, D-330): fixed for `Journal.tsx` only. Next remediation slice: the undefined `className="table"` is still used by 27 tables in 11 files (`apps/web/src/pages`): Pricing 6, Taxes 4, Imports 4, FiscalClosing 3, ExchangeRates 2, PartyRoles 2, FlowModePolicy 2, ApprovalPolicies 1, CostCenterPolicies 1, AttachmentsPanel 1, CostCenters 1. Replace by `table-wrap` plus `data-table`.

### F-029 Journal line grid: the BRANCH column has no control in its cells
- Commit SHA: ca63a867fff5d4576169b925a8b00046ccc21a27
- Severity: Low
- Category: component-inconsistency
- Screen: journal-new-entry
- Language: ar and en
- Viewport: 1366x768 and 1920x1080
- State: dialog / validation
- Screenshot: qa-artifacts/en/1366x768/journal-new-entry--validation.png; qa-artifacts/en/1920x1080/journal-new-entry--dialog.png; qa-artifacts/ar/1366x768/journal-new-entry--dialog.png
- Reproduction steps: 1. `cd src/frontend && npm ci && npm run qa:screens` (set QA_CHROMIUM_PATH if needed). 2. Open the files listed above; states used: dialog; validation (spec `e2e-qa/screens.spec.ts`; the file name is `<screen>--<state>.png`).
- Observation: The line grid shows a BRANCH (الفرع) column header, but both rows have an empty cell: no select, no text. Combined with the clipping in F-011 it takes space for nothing. It may be intentionally filled only when the entry branch is overridden, which the screen does not explain.
- Owner-visible effect: Users see a column that offers nothing to do.
- Expected: A visible control or the column hidden until used.
- Recommended correction: Hide the column until branch override is available, or show the entry branch read-only; needs the owner to confirm the intended behaviour.
- Confidence: medium

### F-030 English capitalization is inconsistent (Title Case vs sentence case, "POSTED" in capitals)
- Commit SHA: ca63a867fff5d4576169b925a8b00046ccc21a27
- Severity: Low
- Category: typography
- Screen: sidebar; View menu; general ledger reports; company selection
- Language: en (LTR)
- Viewport: 1366x768 and 1920x1080
- State: default / menu-open / default
- Screenshot: qa-artifacts/en/1366x768/dashboard--default.png (Company Management, Company Details & Settings next to Cash and bank accounts); qa-artifacts/en/1366x768/shell-view-menu--menu-open.png (Learning Mode, Focus Mode, Reset Workspace Layout next to Information panel, Status bar); qa-artifacts/en/1920x1080/trial-balance--default.png (subtitle: "from POSTED entries only"); qa-artifacts/en/1366x768/company-selection--default.png (Add New Company)
- Reproduction steps: 1. `cd src/frontend && npm ci && npm run qa:screens` (set QA_CHROMIUM_PATH if needed). 2. Open the files listed above; states used: default; menu-open; default (spec `e2e-qa/screens.spec.ts`; the file name is `<screen>--<state>.png`).
- Observation: Labels mix Title Case and sentence case, and one subtitle shouts POSTED in capitals.
- Owner-visible effect: The interface looks inconsistent in English wording style.
- Expected: One capitalization convention for UI labels (English style is a content decision).
- Recommended correction: Choose sentence case or Title Case once, record it in the glossary, then align the catalog strings; lower-case POSTED (`messages.ledger.ts:830`).
- Confidence: high

### F-031 Possible owner terminology questions: «سياسة طريقة المسار» and «تقارير الأستاذ العام»
- Commit SHA: ca63a867fff5d4576169b925a8b00046ccc21a27
- Severity: Low
- Category: accounting-terminology
- Screen: sidebar; general ledger reports
- Language: ar (RTL)
- Viewport: 1366x768 and 1920x1080
- State: default
- Screenshot: qa-artifacts/ar/1366x768/chart-of-accounts--default.png (sidebar «سياسة طريقة المسار»); qa-artifacts/ar/1366x768/trial-balance--default.png (page title «تقارير الأستاذ العام»)
- Reproduction steps: 1. `cd src/frontend && npm ci && npm run qa:screens` (set QA_CHROMIUM_PATH if needed). 2. Open the files listed above; states used: default (spec `e2e-qa/screens.spec.ts`; the file name is `<screen>--<state>.png`).
- Observation: QUESTIONS, not defects or decisions: (a) «سياسة طريقة المسار» (catalog `nav.flow_mode`) is hard to understand as Arabic for "Flow mode policy"; (b) the page title and sidebar say «تقارير الأستاذ العام» while the glossary term for general ledger is «كشف حساب الأستاذ» (the tab uses it). Neither term is in the glossary table; both belong in its "Open terms" list.
- Owner-visible effect: None until the owner answers; Arabic users may find two menu or page names unclear or inconsistent with the glossary.
- Expected: Owner-confirmed terms.
- Recommended correction: Ask the owner; add the answers to the glossary once; no catalog change before that.
- Confidence: low (terminology intent unknown)
- Status: ANSWERED by the owner (docs/OWNER-DECISIONS-2026-12-02.md section 6) and applied by terminology slice 1 (D-338): «سياسة سير المستندات» for the flow mode policy; the page is «تقارير دفتر الأستاذ العام» and its account tab is «كشف حساب» (it shows one account's activity). The server titles of the per-account report (Report Center card, PDF/XLSX/CSV) were aligned to «كشف حساب»/Account statement in the same slice (titles only).

### F-032 Shared Tabs strip scrolls sideways with no overflow cue on narrow screens
- Status: FIXED by UI remediation slice 5 (D-345): the shared `Tabs` wraps on phones and shows a mirrored edge-fade cue with the active tab scrolled into view in narrow containers.
- Severity: Low. Category: component-inconsistency. Screen: financial-statements (3 tabs), any screen with many tabs. Language: ar and en. Viewport: 320 to 390 px.
- Observation: the shared `Tabs` list scrolls horizontally (by design); at 320 px (en, wide fonts) the third tab is not visible, and in ar 360 it is cut. The old hand-rolled strip wrapped.
- Recommended correction: an overflow cue (edge fade or scroll affordance) in the shared `Tabs` component; do not fork the component. Not fixed in slice 3 (follow-up of D-333). Slice 7 follow-up (PR-390 N-1) FIXED: the active tab is scrolled clear of the 1.75rem fade (tablist only, RTL-safe; `Tabs.test.tsx`, `e2e/mobile-slice7.spec.ts`).

### F-033 Stale statement under a switched tab; unisolated filter-summary dates
- Status: FIXED by UI remediation slice 5 (D-345): (a) request sequence guard in FinancialStatements, (b) `isolatedRange` in the Journal and StockDocuments filter summaries.
- Severity: Low. Category: state / rtl-alignment. Pre-existing, found in the PR 378 review.
- Observation: (a) FinancialStatements has no stale-response guard: a Show in flight while the user switches kind later renders the old kind's statement under the new tab. (b) `Journal.tsx` and `StockDocuments.tsx` filter summaries print `from .. to` without isolating each date (see F-006).
- Recommended correction: (a) ignore a response whose kind no longer matches; (b) reuse `isolatedRange`. Not fixed in slice 3 (follow-ups of D-333).

## Follow-ups from the review of PR 378 (UI slice 3)
- **F-034 (Low)** Phones, trial balance: numeric account codes of 10 or more digits (12 digits at 360/390 px) wrap mid-number at the width cap. Recommended: accept (better than before) or widen the cap per breakpoint; owner-visible effect: none unless codes are that long.
- **F-035 (Low)** Test gap: `e2e/mobile-reports.spec.ts` asserts a single line only for the four shortest codes; add a "fits its box" assertion and an 8-digit one-line case. DONE (D-335).
- **F-036 (Low)** The busy Retry button (`aria-disabled`) has no visual cue; add a style for `[aria-disabled="true"]` on the shared button. FIXED by UI remediation slice 6 (D-349; slice 7 follow-up PR-397 L1: the muted look is colour only, no opacity, so the focus ring the button keeps stays at full strength): scoped to `[aria-busy=true][aria-disabled=true]` so menu items and other aria-disabled controls keep their rules; QA state `chart-of-accounts--error-retrying`.
- **F-037 (Low, pre-existing on main)** Phones, trial balance: the account name column shrinks to its narrowest width and names break mid-word ("Ass|ets"). Recommended: give the name column a min-inline-size and let the table scroll. FIXED by UI remediation slice 6 (D-349): 7rem minimum on phones, only overlong words break. Slice 7 follow-up (PR-397 L2): narrowed to the name/label cell (`td.report-name`: trial balance name, statement item); other text cells such as GL descriptions keep the base wrapping.
