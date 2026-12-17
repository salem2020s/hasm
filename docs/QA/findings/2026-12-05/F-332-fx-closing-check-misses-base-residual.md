# F-332 Year-end FX guard checks only the foreign-currency amount; a realized exchange difference left in a balance-sheet account passes and is carried forward

- **Finding ID:** F-332
- **Title:** `foreign_currency_balances` check sums transaction-currency amounts only; when the foreign amount nets to zero but the base amount does not (an unrecognized realized FX difference), the closing and carryforward proceed and the residual is carried into the next year
- **Severity:** Medium
- **Classification:** Confirmed defect (against the documented fail-closed rule)
- **Area:** Foreign currency / fiscal year closing
- **Source commit:** 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0

## Affected components
- `src/backend/Hasm.Infrastructure/Ledger/FiscalYearClosingService.cs:207-218` (the check)
- `src/backend/Hasm.Infrastructure/Ledger/FiscalYearClosingService.cs:197-206` (the `single_currency_accounts` check covers only currency policy 3)
- `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0009_company_gl_completion.sql:473-487` (opening balances are base amounts only)
- `src/backend/Hasm.Infrastructure/Ledger/JournalService.cs:615-640` (each foreign line is converted at the rate of its own entry date; nothing recognizes a settlement difference)

## Evidence
```csharp
// FiscalYearClosingService.cs:210-211 (JL.Debit/JL.Credit = c_d0e33fe9/c_a1befb78 = LINE-currency amounts, CompanySchema.LedgerJournal.cs:73,75)
$"SELECT a.{AC.Code} || '/' || btrim(l.{JL.Cur}) FROM {JL.Table} l ... AND a.{AC.Statement} = 1 " +
$"WHERE e.{JE.Status} IN (4, 5) AND e.{JE.Date} <= @end AND btrim(l.{JL.Cur}) <> @b GROUP BY a.{AC.Code}, btrim(l.{JL.Cur}) HAVING SUM(l.{JL.Debit} - l.{JL.Credit}) <> 0"
```
The base-currency residual of the same lines (`BaseDebit`/`BaseCredit`) is never compared. Documented intent: `docs/PHASE-3.2C.md` final-review item 6 "Foreign-currency balance-sheet positions and accounts tied to a foreign currency still block the year-end closing/carryforward (fail closed): nothing is converted, discarded or misstated"; `docs/ROADMAP.md:609` "year-end closing and opening balances refuse any foreign-currency balance-sheet position ... (no FX revaluation or realized/unrealized difference exists yet)".

## Worked example (base SAR, account 1210 Receivables with currency policy 2 "any")
- 2026-03-01 invoice: Dr 1210 USD 100.00 @ 3.75 = SAR 375.00 / Cr Revenue SAR 375.00.
- 2026-04-15 receipt: Dr Bank SAR 380.00 / Cr 1210 USD 100.00 @ 3.80 = SAR 380.00.
- 1210 at 2026-12-31: USD 100 - 100 = **0** -> `foreign_currency_balances` passes; base 375 - 380 = **SAR -5.00** (credit).
- Closing: P&L shows revenue 375 only; the realized FX gain of SAR 5.00 (SRS §4 line 54 "إثبات فروقات العملة") is never recognized.
- Carryforward: `f_1246db8b` yields 1210 = -5.00 -> the opening entry carries a **SAR 5.00 credit on a receivable whose USD balance is zero** into 2027, and the equity of 2026 is understated by 5.00. The year counts as "closed" although the documented rule says FX years must stay blocked.

Same pattern for any policy-2 bank/payable account: deposit USD 1,000 @ 3.7500 (3,750.00), withdraw USD 1,000 @ 3.7520 (3,752.00) -> USD 0, SAR -2.00 carried.

## Impact
Misstated balance-sheet accounts and equity in the opening balances of the next year, contrary to the stated fail-closed guarantee. Every multi-currency company that settles a foreign item at a different rate hits it; the closing screen shows all checks passed.

## Recommended action
Extend the check so a balance-sheet account (statement 1) blocks when it has ANY non-base line up to the year end whose base residual is non-zero, i.e. group by account (and branch) and block when `SUM(base)` differs from zero while the foreign sum is zero, or more simply block any balance-sheet account that ever received a non-base line and still has a non-zero base balance, until Phase 3.18 (realized/unrealized difference accounting) exists. Keep fail-closed; do not convert.

## Owner approval required
No for tightening the fail-closed check (implements the documented rule). Yes for any FX difference accounting (Phase 3.18, accounting policy).

## Confidence
High (column mapping and SQL traced). Not executed.

## Proposed verification tests
- Integration (5433): the two-entry example above, preview of 2026 -> `foreign_currency_balances` blocked naming 1210/USD (residual), carryforward refused.
- Regression: foreign amount and base both zero -> passes; base-only account -> passes.

## Duplicate check
Searched `docs/ROADMAP.md` (lines 307, 597, 609: FX revaluation/realized differences planned for 3.18; year-end blocked for FX positions), `docs/PHASE-3.2C.md` known limitations, `docs/DECISIONS.md`, `docs/INTEGRATION-STATUS.md`, `docs/OWNER-DECISION-PACKAGE-2026-12-05.md`, `docs/RESTART-HANDOFF.md` for "revaluation|realized|exchange difference". The missing FX accounting is a known roadmap item; the hole in the fail-closed check (zero foreign amount, non-zero base) is not recorded. Not in F-100..F-240 / F-370.
