# F-313 The statements' "agrees with the trial balance" checks compare a figure with itself and can never fail; the comparative balance sheet is not equation-checked

- **Finding ID:** F-313
- **Title:** `result_matches_trial_balance`, `net_sales_matches_trial_balance` and `balance_sheet_matches_trial_balance` are tautological; no accounting-equation check on the comparative column
- **Severity:** Low
- **Classification:** Improvement opportunity
- **Area:** (b) financial statements reconciliation
- **Source commit:** 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0

## Affected components
- `src/backend/Hasm.Infrastructure/Reporting/Statements.cs:209-210` (P&L), `:233-234` (Trading Account), `:272-278` (Balance Sheet)
- `src/backend/Hasm.Infrastructure/Reporting/FinancialStatements.cs:33` (the only figures source)
- UI labels `src/frontend/apps/web/src/messages.statements.ts:21-22,71-72` ("The net result agrees with the trial balance", "The balance sheet agrees with the trial balance balances")

## Evidence
P&L, Statements.cs:209: `var source = -accounts.Where(a => !a.IsGroup && a.Type is AccountType.Revenue or AccountType.Expense).Sum(a => current.GetValueOrDefault(a.Id));` - the same `current` dictionary from which every row (and therefore `result`) was built (`Rows(...)`, line 176). Every non-group revenue/expense account with a balance lands in exactly one section or in the unclassified block, so `result == source` by algebra.
Trading Account, line 233: `sourceNet` sums `-current` over accounts whose section is OperatingRevenue/RevenueReductions, i.e. exactly the rows summed into `net`.
Balance Sheet, line 273: `var statementBs = assets - liabilities - (equity - unclosed);` vs line 272 `sourceBs` = signed sum of the same accounts from the same dictionary.
Line 278: `accounting_equation` is evaluated only for `current`; `assetsC/liabilitiesC/equityC` are never checked.
The figures come from one query (`FinancialStatements.cs:33`, `LedgerReportService.LinesSql + "SELECT account, SUM(bd - bc) ..."`), not from `TrialBalanceCoreAsync`, so nothing independent is compared.

## Worked example
Result algebra for any data: revenue rows R (natural = -signed), expense rows E (natural = signed): result = Sum(-s_R) - Sum(s_E) = -Sum(s over R and E) = source. With revenue -1,000 and expense 600: result 400, source -(-1,000 + 600) = 400 -> "passed", and it would still pass if the shared SQL dropped or double-counted a line (e.g. the F-312 opening drift had it affected statements).

## Impact
The screen and exports show green "agrees with the trial balance" ticks (REPORTING-REQUIREMENTS.md item 10 "each statement reconciles to the trial balance") that provide no assurance. A comparative balance sheet that does not balance is shown without any failed check.

## Recommended action
Either rename the checks to what they are ("every account with a balance is presented exactly once"), or make them real: compute the trial-balance closing/movement via `TrialBalanceCoreAsync` on the same snapshot and compare per account; add `accounting_equation_comparative` for the comparative column.

## Owner approval required
No.

## Confidence
High.

## Proposed verification tests
- Unit: mutate one figure between rows and source (inject a second dictionary) and assert the check fails - today impossible by construction.
- Unit: comparative figures that do not balance -> expect a failed comparative equation check.

## Duplicate check
Searched AUDIT-SUMMARY.md and F-100..F-240; DECISIONS/ROADMAP/INTEGRATION-STATUS/RESTART-HANDOFF for "matches_trial_balance", "reconcil" + statement; no prior record.
