# F-312 "Exclude closing entries" removes EVERY year's closing entries, so a later year's trial balance / general ledger carries all earlier years' profit in the P&L opening balances and none in equity

- **Finding ID:** F-312
- **Title:** `ExcludeClosing` filter is not date-bounded: prior-year closing entries are excluded from the opening balance too
- **Severity:** Medium
- **Classification:** Confirmed defect
- **Area:** (b) trial balance / general ledger / statements posting filter and date semantics
- **Source commit:** 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0

## Affected components
- `src/backend/Hasm.Infrastructure/Ledger/LedgerReportService.cs:98-99` (`LinesCte` WHERE clause)
- `src/backend/Hasm.Infrastructure/Ledger/LedgerReportService.cs:119` (TB opening = `SUM(bd - bc) FILTER (WHERE d < @from)` over the same filtered set), `:234` (GL header opening), `:342-347`, `:350-355` (TB/GL accept `excludeClosing`)
- `src/backend/Hasm.Api/Company/LedgerReportEndpoints.cs:97-108`; UI checkbox `src/frontend/apps/web/src/pages/LedgerReports.tsx:218` (and Cash movement)
- Not affected: P&L / Trading Account (`FinancialStatements.cs:94`, movement only `d >= @from`) and Balance Sheet (never excludes closing).

## Evidence
LedgerReportService.cs:98-99:
```sql
WHERE e.status IN (4, 5) AND e.date <= @to
  AND (NOT @exclclose OR COALESCE(f_09413dbf(e.id), 0) NOT IN (1, 3))
```
The closing exclusion is applied to ALL entries `<= @to`, i.e. also to entries dated before `@from`, which feed the opening column (line 119: `SUM(bd - bc) FILTER (WHERE d < @from)`).
Intent per `docs/PHASE-3.2C.md:62`: "reports accept `excludeClosing` to show **a year's activity** without the closing entries". Existing tests only use `excludeClosing: true` for the first year before any closing (`tests/integration/Hasm.Database.IntegrationTests/YearEndHardeningTests.cs:339,355`, `FiscalClosingTests.cs:147`, `CrossModuleScenarioTests.cs:232`); no test covers a later year.

## Worked example (the data of YearEndHardeningTests:336-343)
2026: Sales Cr 1,300, Expense Dr 200 -> closing 2026-12-31: Dr Sales 1,300 / Cr Expense 200 / Cr Equity 1,100.
2027: Sales Cr 500, Expense Dr 100 -> closing 2027-12-31.
Trial balance 2027-01-01..2027-12-31 with "exclude closing entries" (the pre-closing TB of 2027):

| Account | Expected opening | Expected closing | HASM opening | HASM closing |
|---|---|---|---|---|
| Sales | 0 | -500 | **-1,300** | **-1,800** |
| Expense | 0 | 100 | **200** | **300** |
| Equity | -1,100 | -1,100 | **0** | **0** |

Totals still balance (both sides of the 2026 closing are dropped), so the `Balanced` flag and the reconciliation do not detect it. Every later year accumulates all earlier results in the P&L accounts. The same applies to the general ledger of a revenue/expense/equity account with the option ticked (opening balance and running balance).

## Impact
The option is presented as "show a year's activity without the closing entries", but for any year after the first closed year it shows lifetime P&L balances and an equity balance without retained earnings. Users preparing a pre-closing TB, a P&L reconciliation or an audit file for year 2+ get wrong opening and closing balances on P&L and equity accounts (the period debit/credit columns are right).

## Recommended action
Exclude closing entries only inside the reported range: `AND (NOT @exclclose OR e.date < @from OR COALESCE(f_09413dbf(e.id),0) NOT IN (1,3))` (or, equivalently, exclude only closings/reversals of fiscal years that end within `[@from, @to]`). Keep the P&L statement behaviour (movement only) unchanged. Add regression tests for year 2 and for a multi-year range.

## Owner approval required
No (reporting fix restoring the documented intent; no accounting rule, schema or migration change).

## Confidence
High (SQL traced; example uses an existing test's data).

## Proposed verification tests
- Integration: after the two year-ends of `Balances_are_reproducible...`, `TbOf("2027-01-01","2027-12-31", excludeClosing: true)` -> Sales (0, 0, 500, -500), Expense (0, 100, 0, 100), Equity opening -1,100; `Balanced` true.
- Integration: GL of Sales for 2027 with excludeClosing -> opening 0.
- Property: for every year Y, TB(Y, excludeClosing) opening == TB(Y, includeClosing) opening.

## Duplicate check
Searched AUDIT-SUMMARY.md and F-100..F-240 (F-182 is about ledger SQL performance only); `docs/DECISIONS.md`, `docs/ROADMAP.md`, `docs/INTEGRATION-STATUS.md`, `docs/RESTART-HANDOFF.md`, `docs/OWNER-DECISION-PACKAGE-2026-12-05.md` for "excludeClosing / exclude closing"; only PHASE-3.2C.md:62/72 and PHASE-3.3.md:34 describe the option (as a year's activity).
