# F-333 Changing the base currency keeps exchange rates quoted against the OLD base; they are silently applied against the new base

- **Finding ID:** F-333
- **Title:** Exchange rates store no quote (base) currency and are not invalidated when the base currency changes, so pre-change rates are reinterpreted as "new base per unit"
- **Severity:** Medium
- **Classification:** Confirmed defect
- **Area:** Foreign currency / base-currency change rules
- **Source commit:** 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0

## Affected components
- `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0008_company_general_ledger.sql:145-190` (rate table: currency, rate, valid_from, entered at/by, note, audit; append-only; resolver `f_56eae1de`)
- `src/backend/Hasm.Infrastructure/CompanyConfiguration/CompanyConfigurationService.cs:381-385` (base change gated only by the financial-history probes)
- `src/backend/Hasm.Infrastructure/Ledger/LedgerProbes.cs:31-35` (`general_ledger` history = posted/reversed entries only)
- `src/backend/Hasm.Infrastructure/Ledger/JournalService.cs:631-638` and `0009_company_gl_completion.sql:626-628,665-667` (resolve and validate by rate id/value only)

## Evidence
```sql
-- 0008:145 "A rate is 'units of the BASE currency for ONE unit of the foreign currency' ..."
CREATE TABLE t_eba5b513 ( c_e3463fc9 bigint ..., c_3fdf88c5 varchar(3) NOT NULL /* currency */, c_515a2107 numeric(20,10) NOT NULL /* rate */,
    c_94455323 date NOT NULL /* valid_from */, ... )   -- no column for the base the rate is quoted against
CREATE FUNCTION f_56eae1de(p_currency varchar, p_date date) ... SELECT c_e3463fc9 FROM t_eba5b513 WHERE c_3fdf88c5 = p_currency AND c_94455323 <= p_date ORDER BY ...
-- 0008:169 'exchange rates are append-only (enter a new rate to correct one)'
```
```csharp
// CompanyConfigurationService.cs:381-385 – the only guard on a base change
if (wantBase && oldBase is not null && oldBase.Code != code) {
    var lockInfo = await financialHistory.EvaluateAsync(...);
    if (lockInfo.Locked) throw new ConfigAbort(ConfigStatus.Conflict, "base_currency_locked"); }
```
Nothing in the base-change transaction reads, flags or supersedes exchange-rate rows (no reference to the rate table in `CompanyConfigurationService.cs`), and the posting checks compare only the rate id/value with the rate row (0009:626) and the effective id for the date (0009:665).

## Worked example
1. New company, base SAR. Enable USD and EUR; enter EUR 4.1000000000 (SAR per EUR) valid from 2026-01-01 and USD 3.7500000000.
2. No entry posted yet; the owner switches the base to USD (allowed: `general_ledger` probe false).
3. Draft a journal 2026-02-01: Dr Expense EUR 100.00 / Cr Bank USD ...: EUR line resolves rate id of step 1 -> base = 100.00 x 4.10 = **USD 410.00** instead of about USD 109.33 (4.10 / 3.75 x 100). The entry posts (rate id is the effective one, value matches its row). The ledger is overstated by a factor of 3.75 for every EUR line.
4. Because rates are append-only, the stale row cannot be removed; every valid_from date entered under SAR must be re-entered by hand to be superseded, and the UI gives no warning.

## Impact
Silent, posted misconversion of every foreign line until each old rate date is re-entered; it happens precisely in the setup window where a base change is permitted. No integrity guard catches it.

## Recommended action
Record the quote (base) currency on each rate row (new migration, default = current base) and make the resolver/posting check require `quote = current base`; or, as a smaller step, refuse a base change while any exchange-rate row exists (fail closed) or require the change transaction to supersede them, with an audit event. Show the quote currency in the rates UI.

## Owner approval required
No for fail-closed refusal (routine integrity guard, recorded in DECISIONS.md); the schema change needs a new migration through the normal review gates (no destructive change).

## Confidence
High (table definition, resolver and base-change path read). Not executed.

## Proposed verification tests
- Integration (5433): enter EUR rate under SAR, change base to USD -> expect refusal `base_currency_has_rates` (or the rate no longer resolves).
- Integration: after re-entering rates under the new base, posting resolves only new-base rates.

## Duplicate check
Searched `docs/DECISIONS.md`, `docs/ROADMAP.md`, `docs/INTEGRATION-STATUS.md`, `docs/RESTART-HANDOFF.md`, `docs/OWNER-DECISION-PACKAGE-2026-12-05.md` for "base currency change" with "rate": no record. Not covered by F-100..F-240 / F-370.
