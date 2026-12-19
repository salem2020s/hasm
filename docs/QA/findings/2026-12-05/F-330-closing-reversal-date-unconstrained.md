# F-330 Reversal of a year-end closing entry may be dated in the next year, which corrupts the closed year and blocks the carryforward

- **Finding ID:** F-330
- **Title:** Reversal date of a year-end closing entry (and of any journal) is unconstrained; a closing reversal dated after the year end double-counts the result in equity at year end and leaves an unclosable P&L balance in the next year
- **Severity:** High
- **Classification:** Confirmed defect
- **Area:** Fiscal year closing / transaction reversal rules
- **Source commit:** 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0

## Affected components
- `src/backend/Hasm.Infrastructure/Ledger/FiscalYearClosingService.cs:476-485` (`ReverseClosingAsync`: passes the caller's `EntryDate` through unchanged)
- `src/backend/Hasm.Infrastructure/Ledger/JournalService.cs:452-510` (`ReverseInWorkAsync` / `ReverseAsync`: only `entryDate required`; no relation to the original's date)
- `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0009_company_gl_completion.sql:431-441` (P&L function excludes kinds 1 and 3 regardless of date)
- `.../0009_company_gl_completion.sql:473-487` (balance-sheet function counts every posted/reversed entry `<= p_end`, closing entries included)
- `.../0009_company_gl_completion.sql:578-597` (posting trigger for kind 3 only checks that the opening balances are reversed)
- `.../0009_company_gl_completion.sql:647-657` (posting-grade validation of a reversal: mirrors lines, no date rule)

## Evidence
Service (no date rule):
```csharp
// FiscalYearClosingService.cs:484
return await journal.ReverseAsync(userId, companyId, target.ClosingEntryId, entry.Value!.Header.Revision, new ReversalInput(input?.EntryDate, "Reversal of year-end closing"), ct);
// JournalService.cs:505
if (input?.EntryDate is null) return ConfigResult<JournalEntryView>.Invalid([new("entryDate", "required")]);
```
PostgreSQL, kind 3 (reversal of a closing) at posting:
```sql
-- 0009:588-593
ELSIF v_kind = 3 THEN
    IF EXISTS (... opening balances of this closing not reversed ...) THEN
        RAISE EXCEPTION 'reverse the opening balances carried forward by this closing first';
```
The closing insert guard pins only the CLOSING entry date (`0009:536` "the closing entry must be dated the last day of the fiscal year"); nothing pins its reversal. P&L function: `AND COALESCE(f_09413dbf(e.c_14f317c6), 0) NOT IN (1, 3)` (0009:438) for any year. Balance-sheet function: `WHERE e.c_4e4c6448 IN (4, 5) AND e.c_4cb99522 <= p_end` (0009:478/483), excluding only opening entries and their reversals.

## Worked example (base SAR, year 2026, next year 2027)
1. E1 2026-05-01: Dr Cash 1,000 / Cr Revenue 1,000. Posted.
2. Closing v1 C1 dated 2026-12-31: Dr Revenue 1,000 / Cr Retained earnings 1,000. Posted. (No carryforward yet.)
3. `POST .../reverse-closing {"entryDate":"2027-01-10"}` -> R1 dated 2027-01-10: Dr RE 1,000 / Cr Revenue 1,000. Period 2027-01 is open, kind-3 trigger passes (no opening). Posted; C1 becomes Reversed (status 5).
4. Preview of 2026 again: P&L function ignores C1 and R1 -> Revenue -1,000 -> `no_active_closing` passes (C1 reversed) -> closing v2 C2 dated 2026-12-31: Dr Revenue 1,000 / Cr RE 1,000. Posted (it matches `f_b6fc8d8c`).
5. Balance sheet at 2026-12-31 (`f_1246db8b`): Cash +1,000; RE = -1,000 (C1, status 5 still counts) -1,000 (C2) = **-2,000**; R1 is outside the date range. The generated opening entry is Dr Cash 1,000 / Cr RE 2,000 -> **unbalanced**, cannot be submitted (`the entry is not balanced in base currency`). The year can never be carried forward.
6. Trial balance 2026 with closing entries: Revenue = -1,000 +1,000 +1,000 = **+1,000 debit** (a closed year shows negative revenue) and RE credit 2,000.
7. Year 2027: R1 leaves Revenue credit 1,000 and RE debit 1,000 in 2027. The 2027 closing excludes kind 3 from the P&L function, so this Revenue balance is **never closed**; after the 2027 closing the P&L account still carries 1,000.

All entries are immutable (posted/reversed) and a reversal cannot itself be reversed (`JournalService.cs:456` `cur.Type == JournalType.Reversal` -> `entry_not_reversible`), so recovery requires manual adjusting entries in the closed year.

Secondary (same root cause, lower impact): any reversal may be dated BEFORE its original (e.g. original 2026-06-15, reversal 2026-01-01); no service or database rule refuses it, so period reports between the two dates show only the reversal.

## Impact
Permanent misstatement of the closed year's equity and P&L and a blocked carryforward, reachable by any user with `company.fiscalclosing.reverse` + journal reverse through the documented API (`docs/PHASE-3.2C.md` S3 "Reversals ... optional date"). The correction workflow documented for a reopened year ("reverse the opening balances, reverse the closing, close again") is exactly the path where the next-year date is natural (the opening reversal is dated in the next year, and the tests use 2027-01-01 for it).

## Recommended action
Enforce in PostgreSQL (kind 3 in `f_64d2a45a`, or the closing-reversal draft path) that the reversal of a closing entry is dated the closing entry's date (the year end), and have `ReverseClosingAsync` default/force that date; analogously date the reversal of an opening entry on the opening date. For ordinary reversals, refuse an entry date earlier than the original's date (service and database).

## Owner approval required
No for the closing/opening reversal date pin (it implements the documented intent "closing dated the last day"; schema change goes through a new migration and normal review). The general "reversal not before original" rule is a business rule: confirm with owner (yes) if not already in the decision register.

## Confidence
High (traced service + SQL; numeric example follows the exact function definitions). Not executed.

## Proposed verification tests
- Integration (5433): close 2026, reverse closing with 2027-01-10 -> expect refusal (`closing_reversal_must_be_dated_year_end`).
- Integration: after a refused attempt, reverse with 2026-12-31, close v2, carry forward -> opening balanced, trial balance 2026 P&L all zero.
- Integration: ordinary entry dated 2026-06-15, reversal dated 2026-01-01 -> refused.

## Duplicate check
Searched `docs/DECISIONS.md`, `docs/INTEGRATION-STATUS.md`, `docs/ROADMAP.md`, `docs/RESTART-HANDOFF.md`, `docs/OWNER-DECISION-PACKAGE-2026-12-05.md`, `docs/PHASE-3.2C.md` for reversal date rules ("reversal date", "dated", "revers... closing"): only "closing dated the last day" / "opening dated the first day" (entries, not reversals). Existing findings F-100..F-240, F-370 do not cover it.
