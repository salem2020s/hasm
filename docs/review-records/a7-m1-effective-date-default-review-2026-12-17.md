# Independent review record (focused accounting/correctness review of audit finding A7-M1; no PR)

* **Pull request:** none (one finding of `docs/review-records/fidelity-audit-A7-A9-2026-12-17.md` on `origin/claude/fidelity-audit-a7-a9` @ e1289bcad88a, against the audited tree `origin/feature/batch-1-2-cloud`)
* **Head SHA reviewed (full 40 characters):** 0657114b9458de1f72adf4b8fb6a369e23b9beda
* **Reviewer context:** separate Cloud subagent (Claude Opus 5.5, model family Opus, lead session session_01JFrf3ZBnAJiwKhccGDcYgQ); NOT the author of the A7-A9 audit or of the C8 clearance. Prompt summary: docs-only focused accounting/correctness review of finding A7-M1 (UTC "Effective from" default in `ExchangeRates.tsx`): is it real, severity, whether clearance C8 (`origin/claude/design-clearance-c8c` @ e127d75a7aa1) already covers it, the exact fix without inventing an accounting rule, and which other screens share the pattern; no builds or tests, no source edits.
* **Scope read:** at 0657114b9458: `src/frontend/apps/web/src/pages/ExchangeRates.tsx` 1-60; `format.ts` 1-60 and 258-266; `useDisplayFormat.ts` 25-40; `statusBar/StatusBar.tsx` 43-46, 76; `pages/FiscalYears.tsx` 19, 290-295; `pages/Journal.tsx` 97-101, 133-136; `Ledger/ExchangeRateModel.cs` 9-56; `Ledger/ExchangeRateService.cs` 35-126; `Ledger/JournalService.cs` 640-656; `Commercial/CommercialDocumentService.cs` 546; `CompanyConfiguration/FiscalCalendarService.cs` 75-81; `Hasm.Api/Company/FiscalEndpoints.cs` 77-82; `docs/PHASE-3.1A-2-PROPOSAL.md` 41-44; `docs/DECISIONS.md` D-278, D-556, D-637 (Q-FX list), D-646 (FX-1..FX-5); `docs/strategy/RESIDUAL-QUESTIONS-RESOLUTION.md` Q-FX-003..008 rows. At e127d75a7aa1: `docs/evidence/design/CLEARANCE-C8-exchange-rates-and-fx-revaluation.md` (F-3, F-4, F-8, F-9, A3, A4, A8, WP-C8-1..4, revision log rows 2-3). Repository-wide grep of `src/frontend` for UTC and browser-local "today" defaults.
* **Checks run (commands and results):** `git fetch origin` (heads: audit branch e1289bcad88a, batch 0657114b9458, C8 e127d75a7aa1, unchanged from the brief); `git show`/`git grep` reads listed above; `git merge-base --is-ancestor e127d75a7aa1 0657114b9458` -> C8 is NOT in the audited batch tree (C8 is a design clearance, nothing implemented yet); `node tools/verify/check-review-record.js` on this record. No build, no test, no PostgreSQL run (none needed for a docs-only review; no test result is claimed).
* **Findings:** A7-M1 CONFIRMED, Medium (accounting-adjacent); already covered by C8 F-4/A3/WP-C8-1 for the Exchange Rates screen, so no C8 addendum is needed for that screen; R-1 Medium (new, outside C8): the same UTC "today" pattern sets the journal entry date default and the journal date prompt, and browser-local "today" is used on the commercial, cash, stock, pricing and tax screens; needs its own tracker row. R-2 Low: preferred source of "today". Details below.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** runtime behaviour (no test executed; the midnight-boundary effect is derived from source); whether a journal draft resolves its rate at save or only at posting (`JournalService.cs` 651 sits in `ComputeLinesAsync`, called on compute; the exact call sites were not traced); native Windows/Tauri and real backend; the C8 independent and delta review records themselves (only the clearance text and its revision log citing them were read).
* **Verdict:** request changes

## Design fidelity
* **References inspected (path or image name; the reviewer opened each personally):** none; this is a functional/accounting review of one date default with no layout effect. The design gate of the A7-A9 audit is unaffected and stays as that record states.
* **Requirement checklist (ID, requirement, measured value vs target, DONE / DEFERRED with tracker row / OPEN):** C8 F-4 and A3 (company-zone default valid-from): OPEN, released to Local as WP-C8-1.
* **Side-by-side image paths (reference vs production, per screen, locale, viewport, tool state):** none (no visual claim made).
* **Measured values (gates G1 to G8 of `docs/DESIGN-FIDELITY-DOD.md`, rechecked by the reviewer):** not applicable (no visual change assessed).
* **Evidence layers (source / browser mock / real backend / native Windows/Tauri), each stated separately:** source only; browser, real backend and native NOT VERIFIED.
* **Design verdict:** functional-only (references not inspected; the design gate stays open and the PR is not design-complete).

## 1. Is the finding real

Yes.

* Default: `ExchangeRates.tsx` 16 `const today = () => new Date().toISOString().slice(0, 10);` is the UTC calendar date of the client clock, captured once as the `validFrom` initial state (line 23).
* Company zone: the company has a business time zone (`time_zone`, IANA id, NULL until setup; `PHASE-3.1A-2-PROPOSAL.md` 41-44: "UTC is only the internal timestamp standard" and company-local business dates come from the business clock). The server's own definition of the business date is `FiscalCalendarService.TodayAsync` (75-81): "today" in the company zone, null while the zone is unset. D-278 (3) makes `format.ts` (company zone, UTC while unset) the single date helper. The screen's own history note (`history.time_note`) states that times follow the company zone, so the default contradicts the screen.
* Server semantics: `validFrom` is a `DateOnly` (`ExchangeRateModel.cs` 9-14, 54-56: required, 2000-01-01..2100-12-31; no past-date or closed-period guard). The applicable rate for a date is resolved by the company resolve function on a `date` parameter (`ExchangeRateService.cs` 92-101), used for journal lines (`JournalService.cs` 651) and commercial documents (`CommercialDocumentService.cs` 546). Document dates are company-local calendar dates typed in the UI. So the effective date is a company-local calendar date and the UTC default is wrong in it.
* Window: in Asia/Damascus (UTC+3) between 00:00 and 03:00 local the default is the previous day; in a zone west of UTC it is the next day in the evening hours.

## 2. Severity: Medium (confirmed, not High)

Accounting impact if the user accepts the default: the new rate becomes effective one day early, so any document or journal dated that previous day whose rate is resolved after the entry (an unposted draft, a back-dated entry) takes the new rate instead of the one that was in force; west of UTC the new rate starts a day late and today's documents take the old rate. Posted journals are not changed (they keep their own copy of the applied rate; rates are append-only). Correction is possible but awkward: a later entry for the correct date does not remove the early-dated one, the previous rate must be re-entered for the wrong day (allowed, since `rate_unchanged` only refuses the same date and rate, `ExchangeRateService.cs` 124), and both entries stay in history.

Not High: the field is visible, required and editable before saving, the window is a few hours, no posted amount changes, and nothing is computed silently. Not Low: it is a wrong default on a field that selects the rate used for posting, in the target market's early-morning hours, with no server guard, and it contradicts the approved business-zone semantics. Medium per the audit stands.

## 3. Coverage by C8 and the exact fix

C8 already covers it for this screen; no addendum is needed there:
* F-4 (row 104) names exactly this defect and prescribes the company-zone default from `useDisplayFormat().format.timeZone`, UTC while the zone is null (same as `format.ts`), recomputed when the zone arrives only while the field is untouched.
* A3 (row 173) is the fixed-clock acceptance test (2026-12-17T22:30Z, Asia/Damascus -> 2026-12-18; UTC -> 2026-12-17; null zone -> 2026-12-17, then 2026-12-18 on zone arrival if untouched).
* F-3/A4 use the same company-zone "today" for the future badge; WP-C8-1 releases F-4 to Local with A3; WP-C8-4 releases a pure company-zone date helper (null zone = UTC). N-1 (`formatDateOnly`) concerns DISPLAY of stored `yyyy-MM-dd` values (F-9, A8) and is a separate, correct rule; it does not compute "today" and must not be used for that.

Fix recommendation (no new accounting rule: the company business date is already defined by the server's `TodayAsync` and by D-278/PHASE-3.1A-2):
* Implement per C8 F-4/A3 through the WP-C8-4 helper: a pure `companyToday(timeZone, now)` that formats `now` with `Intl.DateTimeFormat` in the company zone (the same mechanism as `zonedParts` in `format.ts` 22-29, including its UTC fallback for a null or unknown id), returning `yyyy-MM-dd`. No helper of that exact shape exists today (grep: no `companyToday`/zoned "today" in `src/frontend`).
* Add the A3 midnight-boundary test with a fixed clock; the existing expectation `journalGuide.test.tsx` 228 (UTC date) will need the company-zone value when Journal adopts the helper (a correction of the expectation, not a weakening).
* R-2 Low: the fallback for a null zone is a UI-default choice. C8 chose UTC (matches `format.ts`). The server's own definition returns null ("nothing is ever defaulted"); an alternative is to use the server business date (`listFiscalYears().today`, already used by `FiscalYears.tsx` 294 and the status bar, `StatusBar.tsx` 76), which also removes client-clock skew, but it requires the fiscal view permission. Both are routine D-048 choices with no accounting effect because the user confirms the date; C8's choice is acceptable. No owner question is needed.

## 4. Other screens with the pattern (file:line only; no edits)

UTC calendar date as a business-date default (same defect class):
* `src/frontend/apps/web/src/pages/ExchangeRates.tsx:16` (A7-M1; covered by C8 F-4)
* `src/frontend/apps/web/src/pages/Journal.tsx:135` (journal entry date default; determines fiscal period and the resolved rate)
* `src/frontend/apps/web/src/pages/Journal.tsx:101` (date prompt default of the journal actions)
* `src/frontend/apps/web/src/pages/CashMovementReport.tsx:17` (used for the default "to" at 41)
* `src/frontend/apps/web/src/pages/FinancialStatements.tsx:22` (default "to" at 47)
* `src/frontend/apps/web/src/pages/LedgerReports.tsx:20` (default "to" at 63)
* `src/frontend/apps/web/src/journalGuide.test.tsx:228` (test asserts the UTC default)

Browser-local calendar date (correct only when the device zone equals the company zone):
* `src/frontend/apps/web/src/pages/cashDocs.tsx:18` (used by `CashTransfers.tsx:27`, `CashVouchers.tsx:38`)
* `src/frontend/apps/web/src/pages/CommercialDocuments.tsx:32` (document date default at 210)
* `src/frontend/apps/web/src/pages/StockDocuments.tsx:32` (162, 213, 530)
* `src/frontend/apps/web/src/pages/StockAdjustmentPanel.tsx:15` (26)
* `src/frontend/apps/web/src/pages/StockBalances.tsx:16`, `:18` (90, 108)
* `src/frontend/apps/web/src/pages/Stocktakes.tsx:31` (205)
* `src/frontend/apps/web/src/pages/NegativeStock.tsx:15`
* `src/frontend/apps/web/src/pages/Pricing.tsx:27`, `src/frontend/apps/web/src/pages/Taxes.tsx:20`
* `src/frontend/apps/web/src/pages/CashMovementReport.tsx:40`, `FinancialStatements.tsx:45`, `LedgerReports.tsx:61` (`getFullYear()` for the default "from")

Correct already: `FiscalYears.tsx:294` (server business date, UTC fallback); `FiscalYears.tsx:19` is pure date arithmetic on a stored date (no "today"); `e2e-fullstack/support.ts:111,116` is test support.

R-1 Medium (outside C8): the journal entry date default (`Journal.tsx:135`) has the same accounting-adjacent effect as A7-M1 (period and rate selection) and is not covered by any clearance read here; the browser-local defaults are a consistency defect of the same class. Recommendation: one cross-screen tracker row (frontend, Local, after WP-C8-4 delivers the helper) to adopt the company business date in every listed default, Journal first, each with a fixed-clock test; this follows the "adopt when next revised" rule for the report "to" defaults. No owner decision is required: the company business date is already defined.
