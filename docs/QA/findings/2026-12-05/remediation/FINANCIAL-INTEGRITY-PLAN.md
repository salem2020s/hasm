# Financial integrity remediation plan (audit 2026-12-05)

- **Scope:** F-330, F-331, F-332, F-333, F-310, F-311, F-312, F-313, F-120, F-121, F-350, F-351, F-352, and the validations V-F-120 and V-F-121.
- **Status:** a documentation-only plan. No code, test, migration or workflow was changed. No test was run.
- **Basis:** the findings come from an auditor who only read the code. Only F-120 and F-121 have an independent validation (V-F-120, V-F-121). For this plan, every cited code location was read again at `origin/main` = `3dfb0f15` (the source commit of the findings, so the code has not changed since). Where this plan says "re-verified", it means only that the code was read again. Nothing was executed.
- **Severity scale:** Critical, High, Medium, Low.
- **Migration numbering:** `main` is at company migration 0053 and system migration 0044. Company 0054 is claimed by the WIP branch `feature/phase-3-8c-s1b` (`0054_company_lot_serial_registers.sql`). Any company migration proposed here takes the next free number when it merges, so 0055 or later. Per `docs/INTEGRATION-STATUS.md`, only one PR that carries a migration may be open at a time. A merged migration is permanent.
- **Routine technical choices:** these are made under the standing authorization (CLAUDE.md, D-048) and must be recorded in `docs/DECISIONS.md` by the PR that implements them. Choices that need the owner are marked **OWNER DECISION REQUIRED**. This plan approves none of them.

## Root-cause groups

| Group | Shared root cause | Findings | Packages |
|---|---|---|---|
| G1 | Year-end and reversal dates are unconstrained, and reports assume the dates are sane | F-330, F-331, F-312 (and the F-332 year-end check) | PKG-FIN-01, PKG-FIN-02, PKG-FIN-03 |
| G2 | Configuration changes are accepted while live balances or positions depend on them | F-121, F-350, F-333 | PKG-FIN-04, PKG-FIN-05 |
| G3 | Generic journal endpoints (update, cancel, reverse) can change automatic stock entries, and stock state is derived from incomplete facts | F-120, F-352, F-351 | PKG-FIN-06, PKG-FIN-07 |
| G4 | Commercial tax: rounding happens twice, and a missing tax rule is treated as untaxed | F-310, F-311 | PKG-FIN-08, PKG-FIN-09 |
| G5 | The statement reconciliation checks are tautological | F-313 | PKG-FIN-10 |

---

## PKG-FIN-01: year-end and reversal date rules (F-330, F-331)

**Classification:** F-330 (High) and F-331 (Medium) are immediate defect corrections for the year-end pin. The general rule that a reversal may not be dated before its original needs **an owner decision (OD-FIN-A)**.

### Root cause and evidence (re-verified)
- `FiscalYearClosingService.cs:476-485`: `ReverseClosingAsync` passes `input?.EntryDate` through unchanged. `ReverseOpeningAsync` (`:463-473`) does the same.
- `JournalService.cs:505`: `ReverseAsync` refuses a null date (`entryDate required`). `ReverseInWorkAsync` (`:452-501`) has no rule that relates the reversal's date to the original's date.
- Migration `0009`:
  - `f_d80dfe38` (`:536`) pins only the CLOSING entry's date to the year end.
  - `f_79e11403` pins the OPENING entry's date to the first day of the next year.
  - `f_64d2a45a` (`:580-597`) checks kind 3 (the reversal of a closing) only for "opening reversed first".
  - `f_09413dbf` (`:420-427`) classifies entries as kind 1 closing, 2 opening, 3 closing reversal, 4 opening reversal.
  - The profit-and-loss function excludes kinds 1 and 3 whatever their date.
  - The balance-sheet function counts the closing entries by date.
- These functions and triggers are not redefined in any later migration (grep of 0010-0053).
- F-331 re-verified: `FiscalClosing.tsx:153-154` sends no date, and the api-client sends `{entryDate: null}`, so the server returns 400.
- Every backend test passes exactly the year end (closing) or the first day of the next year (opening):
  - `YearEndHardeningTests.cs:76,262,265,324,368-369`
  - `FiscalClosingTests.cs:314,319`
  - `FinancialStatementTests.cs:250`

  So the pin below is compatible with all existing tests.

### The exact rule (design)
Three candidate formulations were considered for a closing reversal:
- (i) inside the closed fiscal year;
- (ii) not before the original;
- (iii) equal to the closing date.

The closing entry is always dated the last day of the year, so (i) and (ii) together leave exactly one date, which is (iii).

(i) alone is not enough. A reversal dated, say, 2026-06-30 nets to zero at the year end, but every interim balance sheet and trial balance from 2026-06-30 to 2026-12-30 would show the reversal of a closing that does not exist yet.

**Rules:**

| Rule | Applies to | Requirement | Refusal code |
|---|---|---|---|
| R1 | kind 3, the reversal of a closing | Entry date **=** the closing entry's date (the fiscal year end). | `closing_reversal_must_be_dated_year_end` |
| R2 | kind 4, the reversal of an opening | Entry date **=** the opening entry's date (the first day of the next year). | `opening_reversal_must_be_dated_opening_date` |
| R3 | every other reversal (manual, stock, adjustment, negative settlement, commercial) | Entry date **>=** the original entry's date. | `reversal_before_original` |

- **R1 consequence:** the closed year's equity, and the profit and loss of the next year, never depend on the reversal's date. This is the "closing-entry reversal stays in the closed year" requirement.
- **R2 note:** opening entries and their reversals are excluded from every balance and report function (`LedgerReportService.cs:100`, `NOT EXISTS ... carryforward IN (e.id, e.reverses)`), so this date only matters for the period lock.
  - The alternative is "any date on or after the opening date, inside the next year". It is a routine choice. Choose it only if the first period of the next year is typically Final Closed when an opening reversal is needed. Record the choice in DECISIONS.md.
- **R3 needs the owner.** The SRS (lines 43, 50, 168, 184) requires correction by reversal but says nothing about the reversal's date, and `docs/DECISIONS.md` and `docs/PHASE-3.2C.md` have no rule either. R3 is therefore a business rule.

**OWNER DECISION REQUIRED (OD-FIN-A): may a reversal be dated before its original?**
- (a) Refuse it (R3). **Recommended.** It is fail-closed, and a back-dated reversal makes every report between the two dates show only half of the pair.
- (b) Allow it, but warn.
- (c) Keep today's behaviour.

R1 and R2 do NOT need the owner. They implement the documented intent ("closing dated the last day", the correction workflow in `docs/PHASE-3.2C.md:60`), and only the exact date keeps the year-end functions correct. Record them in DECISIONS.md under D-048.

### Implementation
1. **Service, `FiscalYearClosingService`:**
   - `ReverseOpeningAsync` and `ReverseClosingAsync` default a missing `EntryDate` to the target entry's date: the closing entry date, or the opening entry date. They then call the journal.
   - A different explicit date is refused with the R1 or R2 code before any write. This also fixes F-331: the parameter becomes truly optional, as `docs/PHASE-3.2C.md:71` documents.
2. **Service, `JournalService.ReverseInWorkAsync`:** after `RequireAsync` and the already-reversed check, evaluate `f_09413dbf(original)`.
   - Kind 1 (closing) means the new entry is kind 3, so apply R1.
   - Kind 2 (opening) means kind 4, so apply R2.
   - Otherwise apply R3 (after OD-FIN-A).

   This covers the generic `POST /journal/{id}/reverse` path (`JournalManagementService.cs:217`) and the stock callers (`StockPosting.Reversal.cs:88`, `StockAdjustment.cs:460`, `StockPosting.Negative.cs:290`). The stock callers already require `date >= postedOn`, so R3 changes nothing for them. Confirm this with their test suites.
3. **PostgreSQL, a new company migration (number at merge, 0055 or later):** an ADDITIVE trigger function and a `BEFORE INSERT OR UPDATE` trigger on the journal entry table.
   - It fires for rows with `type = 2` (reversal) on INSERT, and on UPDATE when the date changes or the status moves to 2, 3 or 4.
   - It returns early when `OLD.status = 4`, so posted history is never re-evaluated.
   - It enforces R1 and R2 (and R3 after OD-FIN-A) against `reverses`.
   - Do NOT replace `f_64d2a45a` or the posting-grade validation function. D-190 safeguard (1) says to preserve existing triggers, and an additive trigger keeps the existing ones byte-identical.

   This is preferred over a service-only guard because the year-end design states "for every writer" (`0009:574-576` comment).
4. **Frontend (shared, Web and Tauri):**
   - No change to the screen is needed for the default.
   - Add AR and EN messages for the new codes in `src/frontend/apps/web/src/messages.errors.ts`.
   - Optionally show the date that will be used ("dated 2026-12-31") beside the button.
   - Any text change triggers the Visual and Localization QA gates (`docs/VISUAL-LOCALIZATION-QA.md`, `tools/verify/check-qa.js`).

### Affected components
- `src/backend/Hasm.Infrastructure/Ledger/FiscalYearClosingService.cs`
- `src/backend/Hasm.Infrastructure/Ledger/JournalService.cs`
- the new `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/00NN_company_reversal_dates.sql`
- the pinned migration lists and the schema-contract test
- `src/frontend/apps/web/src/messages.errors.ts`
- `src/frontend/apps/web/src/fiscalclosing.test.tsx`

### Regression tests (PostgreSQL on the isolated 5433 cluster, plus frontend)
- `ReverseClosing_DatedNextYear_Refused` (the F-330 example; expect `closing_reversal_must_be_dated_year_end`, and nothing is written).
- `ReverseClosing_NoDate_DefaultsToYearEnd_ThenCloseV2_CarryForward_Balanced` (F-330 and F-331). Assert that the 2026 trial balance has all profit-and-loss accounts at zero and the opening entry is balanced.
- `ReverseOpening_NoDate_DefaultsToOpeningDate` and `ReverseOpening_OtherDate_Refused`.
- An API test: `POST .../reverse-closing` and `.../reverse-opening` with the body `{}` return 200 and a draft with the expected date.
- `DirectSql_ClosingReversalWrongDate_RefusedByTrigger`: an INSERT or UPDATE through SQL that bypasses the service.
- `PostedHistory_NotReevaluated`: seed a posted reversal through SQL before the migration, then apply the migration. Assert that later status updates of its ORIGINAL (to 5, Reversed) still work, and that the trigger raises nothing for rows where `OLD.status = 4`.
- After OD-FIN-A:
  - `OrdinaryReversal_BeforeOriginal_Refused` and `OrdinaryReversal_SameDay_Allowed`.
  - The stock suites run unchanged and stay green: `StockReversalTests`, `StockAdjustmentTests` (reversal), `NegativeStockTests` (settlement reversal).
- Frontend `fiscalclosing.test.tsx`: assert the request body (no date, relying on the server default) and the mapping of the new error codes in AR and EN.
- Existing `YearEndHardeningTests`, `FiscalClosingTests` and `FinancialStatementTests` stay green unchanged.

### Migration and compatibility
- The trigger is additive and touches no rows. Posted rows are skipped (`OLD.status = 4`).
- **Existing data:** add a read-only diagnostic query to the PR and its runbook that lists:
  - kind 3 and kind 4 reversals whose date differs from their original's date;
  - (after OD-FIN-A) reversals dated before their original.

  Any hit cannot be rewritten (posted entries are immutable). It needs manual adjusting entries chosen by an accountant, which is **OWNER DECISION REQUIRED** per affected company.
- No released production database is recorded in `docs/ROADMAP.md`. This was not verified beyond that file.
- Draft reversals that already exist and carry a wrong date are refused at submit or post by the trigger. The user cancels the draft and drafts it again.

**Dependencies and order:** none upstream. Do this first in G1: PKG-FIN-03 (F-312) relies on R1. This package carries a migration, so serialize it with S1b (0054) and any other package that carries a migration.

**Effort:** M (S without the migration).

**Parallel with:** PKG-FIN-02, PKG-FIN-05a, PKG-FIN-07, PKG-FIN-08a, PKG-FIN-10.
