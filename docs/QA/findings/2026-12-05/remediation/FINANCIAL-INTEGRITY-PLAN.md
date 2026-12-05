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

---

## PKG-FIN-02: the year-end foreign-currency check misses a base-currency residual (F-332)

**Classification:** an immediate defect correction (Medium). The fail-closed rule it enforces is already documented, and the owner has accepted that it blocks year-end until Phase 3.18.

### Root cause and evidence (re-verified)
- `FiscalYearClosingService.cs:207-218`: the `foreign_currency_balances` check groups by account and currency and blocks only when `SUM(l.Debit - l.Credit) <> 0` (line-currency amounts). It never compares `BaseDebit - BaseCredit` of the same foreign-currency lines.
- The check's scope is `"carry"`, so it gates the carryforward.
- `docs/ROADMAP.md:609` already says: "a company holding such balances cannot close the year in the application until the FX policy ... exists". Phase 3.18 is Not started.

### Impact
- A realized exchange difference (foreign amount 0, base amount not 0) is carried into the next year's opening balances.
- Equity is misstated by the unrecognized difference, while the screen shows every check passed.

### Implementation
- Change the query to group by `account, currency` over the lines with `currency <> base` up to the year end.
- Block when `SUM(debit - credit) <> 0 OR SUM(base_debit - base_credit) <> 0`.
- Report `code/currency (base residual X)` for the second case so the user sees the reason.
- Do not convert or discard anything.

**Known consequence (documented, not new):**
- A manual base-currency correction line cannot clear the residual, because it is not a foreign-currency line.
- Such a company stays blocked until Phase 3.18 provides the realized-difference accounting. This matches ROADMAP:609.
- If the owner wants an interim manual FX-difference workflow, that is a new accounting workflow and belongs to Phase 3.18 (**OWNER DECISION**, not part of this package).

**Database:** keep the check in the service, the same as the existing check. The opening-entry match (`f_457ef32f`) is not FX-aware either. A database guard is optional and is not proposed here (no migration).

### Affected components
- `src/backend/Hasm.Infrastructure/Ledger/FiscalYearClosingService.cs`
- the AR and EN detail text of the check, if the detail format is localized: `src/frontend/apps/web/src/messages.*`, which triggers the QA gates

### Regression tests (PostgreSQL, 5433)
- `ForeignCurrency_ZeroForeign_BaseResidual_BlocksCarryforward`: the 1210 USD example (375 against 380). The preview shows `foreign_currency_balances` blocked and names 1210/USD, and `CarryForwardAsync` is refused.
- `ForeignCurrency_ForeignAndBaseZero_Passes`
- `BaseOnlyAccount_Passes`
- `ForeignBalanceNonZero_StillBlocks`: no regression of the existing rule.

### Migration and compatibility
- No schema change.
- **Existing carried years:** a carryforward that was already posted with such a residual stays posted. Add a read-only diagnostic (the same query against every closed year) to the PR runbook. Any repair is an accountant's correction (**OWNER DECISION** per company).

**Dependencies:** none.

**Effort:** S.

**Parallel with:** everything except other edits to `FiscalYearClosingService.cs` (PKG-FIN-01). Coordinate the merge order with PKG-FIN-01 or rebase by merge.

---

## PKG-FIN-03: "exclude closing entries" is not limited to the report's date range (F-312)

**Classification:** an immediate defect correction (Medium). It is a reporting fix and needs no owner decision.

### Root cause and evidence (re-verified)
- `LedgerReportService.cs:99`: `AND (NOT @exclclose OR COALESCE(kind(e.id), 0) NOT IN (1, 3))` applies to every entry `<= @to`, including the opening column (`SUM ... FILTER (WHERE d < @from)`, `:119`, and the GL header `:234`).
- The intent is in `docs/PHASE-3.2C.md:62`: "a year's activity".
- Existing tests exercise only the first year (`YearEndHardeningTests.cs:339,355`).

### Implementation
- Change the predicate to `AND (NOT @exclclose OR e.date < @from OR COALESCE(kind(e.id), 0) NOT IN (1, 3))`.
- This is correct only if closing reversals are dated in the closed year. PKG-FIN-01 R1 guarantees that. Without R1, a closing reversal dated in the next year would be excluded from the range while its closing is kept in the opening column.
- **Alternative**, if PKG-FIN-01 is delayed: exclude kinds 1 and 3 only for closings of fiscal years whose end date lies in `[@from, @to]`. Join to the closing record and use the CLOSING entry's date for both kinds. This gives the same result with R1 and is robust without it. Choosing between them is a routine choice under D-048; record it.
- The P&L and Trading Account (movement only) and the Balance Sheet (never excludes) are unchanged.

### Affected components
- `src/backend/Hasm.Infrastructure/Ledger/LedgerReportService.cs`: `LinesCte`. It is shared with the TB, the GL, Cash movement and the statements (`FinancialStatements.cs:33`).
- **Coordinate with the performance finding F-182** (ledger SQL), which touches the same CTE. Do not run the two packages in parallel on that file.

### Regression tests
`LedgerReportTests` or `YearEndHardeningTests`, using the data of `Balances_are_reproducible...` with two year-ends:
- `TrialBalance_Year2_ExcludeClosing`:
  - Sales: opening 0, closing -500.
  - Expense: opening 0, closing 100.
  - Equity: opening -1,100.
  - `Balanced` is true.
- `GeneralLedger_Year2_Sales_ExcludeClosing_OpeningZero`
- `MultiYearRange_ExcludeClosing`: the range 2026-01-01 to 2027-12-31 excludes both closings.
- Property test: for every year Y, the opening column of `TB(Y, excludeClosing)` equals the opening column of `TB(Y, includeClosing)`.
- The existing first-year tests stay green.

**Migration:** none. Historic data needs no repair, because the report is recomputed on every request.

**Dependencies:** after PKG-FIN-01 (R1), or use the alternative predicate.

**Effort:** S.

**Parallel with:** PKG-FIN-02, PKG-FIN-04 to PKG-FIN-09. Not with F-182 work.

---

## PKG-FIN-04: valuation-method and inventory-account changes while positions exist (F-350, F-121 with V-F-121)

**Classification:**
- F-350 (Medium): an immediate fail-closed correction.
- F-121 (Medium, validated by V-F-121, which adds trigger B, the group reparent): the refusal is a fail-closed validation that may be adopted under D-048 and must be recorded in DECISIONS.md. The automatic reclassification alternative needs **OWNER DECISION (OD-FIN-C)**.

### Root cause (one shared cause, re-verified)
Master-data and configuration saves change how an item resolves (its valuation method, or its inventory GL account) without looking at that item's cost positions. The save paths:
- `CompanyInventoryService.SaveSettingsAsync`, `:136-162`: the company default valuation. It checks only the revision and "unchanged", and clearing it to null is accepted.
- `UpdateGroupAsync`, `:412-440`: the group valuation and the parent.
- `UpdateItemAsync`, `:699-729`: the item's group. `ValidateItemRefs` checks only that the group exists, is active and resolves a method.
- `InventoryAccounting.SaveAsync`, `:155-250`: the mapping version.

What happens afterwards:
- The costing engine refuses every later movement on such a position (`InventoryCostingService.cs:206-224`, `valuation_method_changed`, whatever the quantity), so F-350 freezes stock.
- Stock postings resolve the inventory account live (`StockPosting.cs:283,318,350`), so F-121 splits the value across GL accounts.
- The close probe compares totals only (`InventoryValuationProbe.cs:67-73`), so F-121 is never detected.

The only existing database guard is R12 (`0020`), which applies only while a negative-stock obligation is open.

### Implementation: one shared "resolution impact" evaluator
1. A new internal helper (for example `Inventory/InventoryPolicyImpact.cs`). Given a proposed change, it computes for every affected item (resolved through the group parent chain, `InventoryAccounting.cs:45-48`) the resolved method and inventory account before and after the change.
   - **Method changed, any `CostPosition` row exists (even with quantity 0):** refuse with `valuation_policy_in_use` (F-350). The engine refuses empty positions too, so the guard must match it.
   - **Default cleared while any goods item inherits it:** refuse with `valuation_method_unresolved`.
   - **Account changed, the position has quantity or value not equal to 0:** refuse with `inventory_account_change_item_has_stock` (F-121, all three triggers). Positions with quantity 0 and value 0 are allowed.
   - The refusal lists up to N `item/warehouse` pairs, following the pattern of `tracking_change_item_has_stock`.
2. Call the helper from all four save paths, before the write and inside the same transaction.
3. **Concurrency:** take the same lock that stock posting takes before it resolves the method and account. Today that is `pg_advisory_xact_lock` in `StockPosting.cs:244`. The implementer must confirm its key and its scope against F-183. Otherwise a receipt committed between the check and the save recreates the problem.
4. Map `valuation_method_changed` (`messages.errors.ts:71,194`) to a message that names the cause, and add messages for the new codes in AR and EN. This triggers the QA gates.
5. **Database guard:**
   - Not proposed for F-350. The costing engine already fails closed at movement time, so integrity is protected and the guard is only about usability.
   - For F-121, a service guard plus an optional per-account close finding is recommended over a trigger. A database trigger would need to resolve the group chain and the mapping version inside SQL, which is a large change carried by a migration. That is a routine choice under D-048; record it.
6. **Optional follow-up (nonessential, S to M):** a per-account inventory reconciliation report. For each inventory account, compare the GL balance with the costing value of the items that currently resolve to it. It detects remaps made before the fix and remaps made by direct writers.

**OWNER DECISION REQUIRED (OD-FIN-C): handling a group, reparent or mapping change for items with stock on hand.**
- (a) Refuse it. **Recommended now.** It is fail-closed and creates no new accounting.
- (b) Generate a balanced reclassification journal (old account to new account, at position value) in the same transaction. This is a new accounting workflow.
- (c) Both: refuse by default, with an explicit "reclassify" action.

The refusal (a) can ship under D-048 before the owner answers, recorded in DECISIONS.md, because it removes an ability that exists today. **The F-350 method-change refusal needs no owner decision.** A real conversion of a valuation method stays gated by D-193/D-199.

### Affected components
- Backend:
  - `src/backend/Hasm.Infrastructure/Inventory/CompanyInventoryService.cs`
  - `src/backend/Hasm.Infrastructure/Inventory/InventoryAccounting.cs`
  - the new `Inventory/InventoryPolicyImpact.cs`
  - `InventoryCostingService.cs` (read only, to reuse the resolution)
- Frontend: `src/frontend/apps/web/src/messages.errors.ts` (shared Web and Tauri). The item, group and inventory-accounting screens show the refusal list through the existing error display.

### Regression tests (PostgreSQL, 5433)
F-350 (method change):
- `DefaultValuationChange_WithPositions_Refused`: receive 10 @ 5 and 10 @ 7 (FIFO), issue 15, switch to AVG, and expect `valuation_policy_in_use`.
- `GroupValuationChange_WithPositions_Refused`, `GroupReparent_ChangesMethod_Refused`, `ItemGroupChange_ChangesMethod_Refused`.
- `EmptyPosition_MethodChange_Refused`: quantity 0.
- `NoPositions_MethodChange_Allowed`.
- `ClearDefault_WithInheritingItems_Refused`.

F-121 (account change), named as in V-F-121:
- `ItemGroupChange_WithStockOnHand` (refused), `GroupReparent_ChangesResolvedAccount_WithStock` (refused).
- `GroupReparent_ResolvedAccountUnchanged_Allowed`.
- `InventoryAccountingSave_RemapGroupWithStock` (refused), `InventoryAccountingSave_RemapGroupZeroStock_Allowed`.
- `ItemGroupChange_ZeroStock_Allowed`.
- R12 ordering: `negative_obligation_open` is still returned first.

Concurrency:
- `PolicyChange_vs_Receipt_Race`: use a barrier, as in `ConcurrencyInvariantTests`. Either the receipt commits first and the change is refused, or the change commits first and the receipt uses the new method or account. A frozen or split position must never result.

All existing tests must stay green: `InventoryMasterDataTests`, `InventoryAccountingTests`, `InventoryCostingTests`.

### Migration and compatibility
- No migration.
- **Existing data:**
  - Items already frozen by a past method change can be found with a read-only query: positions whose stored method differs from the current resolution. The recovery today is to set the policy back. The guard then blocks the harmful direction.
  - Value already split by past remaps can be found with the per-account diagnostic (step 6). Repairing it needs an accountant's manual reclassification journal (**OWNER DECISION** per company).

**Dependencies:** none upstream. OD-FIN-C affects only the optional reclassification path.

**Effort:** M.

**Parallel with:** PKG-FIN-01, 02, 03, 05, 07, 08, 10. It touches `CompanyInventoryService.cs`, which S1b (`feature/phase-3-8c-s1b`, tracking flags) also edits. Merge it after S1b, or bring S1b in by merging `main`.

---

## PKG-FIN-05: changing the base currency keeps exchange rates quoted against the old base (F-333)

**Classification:**
- PKG-FIN-05a: an immediate fail-closed correction (Medium), routine under D-048.
- PKG-FIN-05b: a nonessential schema improvement, carried by a migration.

### Root cause and evidence (re-verified)
- `CompanyConfigurationService.cs:381-385`: the only guard on a base change is `financialHistory.EvaluateAsync`, which counts posted or reversed entries only (`LedgerProbes.cs:31-35`).
- The rate table (`0008:145-190`) stores no quote currency, and it is append-only.
- `f_56eae1de` resolves rates by currency and date only.

### Implementation
- **05a (no migration):**
  - In the base-change branch, refuse with `base_currency_has_rates` (409) when any exchange-rate row exists for a currency other than the new base.
  - Also refuse while any draft or pending journal line carries a non-base currency (`base_currency_has_open_foreign_drafts`). Drafts converted under the old base would otherwise post under the new one. The implementer must verify whether posting already compares the entry's stored `BaseCur` with the company base. If it does, this second check is a usability message only.
  - Show the reason in the currencies screen. The rates are append-only, so in practice the base can change only before the first rate is entered. State this in the message and in the user documentation, AR and EN.
  - Record the decision in DECISIONS.md.
- **05b (follow-up, company migration 0055 or later, allocated at merge):**
  - Add a `quote_currency` column, NOT NULL. Backfill it from the current base, which is correct for every existing row: the base cannot have changed after rates existed once 05a is in place. **If any company changed its base before 05a, the backfill would be wrong for that company.** Add a pre-migration diagnostic that compares rate entry times with the base-change audit events, and stop on any hit.
  - The resolver and the posting-grade check require `quote_currency = current base`. Add an additive check function; do not replace `f_56eae1de`'s signature.
  - 05b may then relax 05a to "refuse only while open foreign drafts exist". That relaxation is a deliberate, reviewed change, not the weakening of a test.

### Affected components
- `src/backend/Hasm.Infrastructure/CompanyConfiguration/CompanyConfigurationService.cs`
- 05b only: `Ledger/JournalService.cs:631-638`, the new migration, and the rates screen (which shows the quote currency)
- `src/frontend/apps/web/src/messages.errors.ts`

### Regression tests
- `BaseChange_WithRates_Refused`: enter an EUR rate under SAR, then switch the base to USD. Expect `base_currency_has_rates`.
- `BaseChange_NoRates_NoHistory_Allowed`: no regression.
- `BaseChange_WithForeignDraft_Refused`.
- 05b only:
  - `Rate_QuotedOldBase_NotResolved`
  - `Posting_RateWithWrongQuote_RefusedByDb`
  - a migration drill test of the backfill
- The existing `ExchangeRateTests` stay green.

**Dependencies:** none for 05a. 05b comes after 05a and is serialized with the other packages that carry a migration.

**Effort:** 05a XS to S; 05b M.

**Parallel with:** all others for 05a.

---

## PKG-FIN-06: protecting automatic stock journals from the generic journal endpoints (F-120 with V-F-120, F-352 option (a))

**Classification:** needs **OWNER DECISION (OD-FIN-B)** before the behavioural part.

**Correction to F-120, from V-F-120:** F-120 says no owner approval is needed. That is wrong.
- `docs/PHASE-3.13-S4D3-5-IMPLEMENTATION-PLAN.md:24` (item 10) records that refusing edits to automatic drafts is "a workflow change" and is NOT adopted.
- D-421 and `INTEGRATION-STATUS.md:497(a)` rely on "Draft lines stay editable", and only for commercial COGS.

So F-120 is a known, deliberately retained behaviour for the COGS flows. It is an unguarded gap for plain stock receipts, issues, adjustments and negative settlements.

### Root cause and evidence (re-verified)
- `JournalService.UpdateDraftAsync`, `:267-293`, refuses only:
  - `entry_not_draft`;
  - `reversal_not_editable`;
  - `RevenueJournalProtection.GuardMutationAsync`, which is a no-op except for `commdoc:<id>:accounting:revenue` (`RevenueJournalProtection.cs:26`).
- `CancelInWorkAsync`, `:332-340`, has the same exceptions.
- Automatic stock entries carry these keys:
  - `stock_document:{id}` (`StockPosting.cs:77`)
  - `stock_adjustment:{id}` (`StockAdjustment.cs:65`)
  - `stock_negative_settlement:{obligation}:{posting}:{line}` (`NegativeStock.cs:339`)
- The draft reversal that a stock reversal creates is inserted by `ReverseInWorkAsync` with `Source = 1` (manual) and **no source key** (`JournalService.cs:466-467`). Only the stock reversal row's `JournalEntryId` (with `JournalAction = 2`) identifies it.
- The editor in `Journal.tsx:163` does not look at `source` either (V-F-120).

**Aggravation found by V-F-120:**
- The R9 rule of `0020` (`f_e324c81a`, "obligation account is automatic-only") checks only `Source = 1`.
- An edited automatic draft keeps `Source = 2`, so the rule can be bypassed.

### OWNER DECISION REQUIRED (OD-FIN-B): may users edit or cancel the journals the stock module generated?

| Option | Behaviour | Detective controls | Notes |
|---|---|---|---|
| (a) Refuse. **Recommended.** | `UpdateDraftAsync` refuses keys starting `stock_document:`, `stock_adjustment:` and `stock_negative_settlement:` with `automatic_entry_not_editable`. `CancelInWorkAsync` refuses a reversal entry named by a `StockPostingReversal` or `StockAdjustmentReversal` row with `JournalAction = 2`, with `stock_reversal_journal_not_cancellable`. | Not needed. | Corrections go through the stock reversal plus a new document. The commercial COGS flows keep their current behaviour (D-421): scope the refusal to the three stock prefixes only, so `CogsReclassPostGuardTests.cs:117` stays valid and is not weakened. |
| (b) Keep editability. | Unchanged. | A derived close finding compares each stock-owned Posted journal line by line with its stock posting plan (accounts and amounts). This generalizes the deferred `accounting_cogs_inconsistent` follow-up. | |
| (c) Keep today's behaviour. | Unchanged. | None. | Not recommended: P&L misstatements stay undetected. |

**Independent of the option** (D-048 routine, recorded in DECISIONS.md):
- **R9 alignment:** in `UpdateDraftAsync`, refuse any line on a negative-stock obligation account, whatever the source (`account_automatic_only`). Restoring the intent of an existing database safeguard is not a workflow change. If the lead prefers the more cautious reading of V-F-120, ship it together with OD-FIN-B.
- **Audit:** for entries with `Source = 2`, the `JournalUpdated` audit detail records the before and after lines.

### Affected components
- Backend:
  - `src/backend/Hasm.Infrastructure/Ledger/JournalService.cs`
  - a new `Ledger/StockJournalProtection.cs`, modelled on `RevenueJournalProtection`, with the same lock-order discipline
  - `Ledger/JournalManagementService.cs` (unchanged; it delegates)
- Frontend: `src/frontend/apps/web/src/pages/Journal.tsx`. Hide Edit and Cancel for stock-owned entries under (a), with a tooltip that explains the stock reversal path. Add messages to `messages.errors.ts`. This triggers the shared component tests and the AR/EN visual QA.
- Option (b) only: `Inventory/InventoryValuationProbe.cs` or a new finding.

### Regression tests (PostgreSQL, 5433), named after V-F-120
- `StockIssueJournal_DraftEdit_CounterAccount`: refused under (a), flagged under (b).
- The same for a stock adjustment journal and a negative settlement journal.
- `EditedAutomaticDraft_ObligationAccountLine_IsRefused`: the R9 alignment.
- `SameTotalInventorySwap`: refused under (a), flagged under (b).
- `StockReversalDraft_Cancel_Refused`: F-352(a).
- `UntouchedAutomaticDraft_SubmitsApprovesPosts_StatePosted`.
- The existing `CogsReclassPostGuardTests` stay green.
- Frontend: a Journal editor test for a stock-owned draft in AR RTL and EN LTR.

**Migration:** none for the service guard. A database trigger on the journal line table is possible later (a new migration), but the S4d3-5 OQ-C precedent ("no trigger on a ledger table") points to service plus detection. Keep it consistent with that precedent.

**Existing data:** for edits made in the past, run a read-only diagnostic. List each stock-owned posted journal whose lines differ from the stock posting plan. Any repair is an accountant's decision.

**Dependencies:** OD-FIN-B. PKG-FIN-07 can ship first.

**Effort:** M.

**Parallel with:** PKG-FIN-02, 03, 04, 05, 08, 10. Do not run it in parallel with PKG-FIN-01, which also edits `JournalService.cs`: serialize, or merge `main` in between.

---

## PKG-FIN-07: stock reversal dating and accounting-state diagnostics (F-351, F-352 option (b))

**Classification:** immediate defect corrections (Low). Fail-closed validation and diagnostics; no owner decision.

### Root cause and evidence (re-verified)
- `StockPosting.Reversal.cs:79-93` and `StockAdjustment.cs:451-465`:
  - The same-period rule is skipped when the journal is `Posted` **or `Reversed`**.
  - For `Reversed` (undone outside the stock reversal), `action = 1`, and the stock effective date is not tied to the date of the reversing GL entry (F-351).
- `StockPosting.DeriveState`, `:110-112`, returns `Reversed` as soon as a reversal row exists. It ignores the status of the reversal journal (F-352).
- The "failed" probe (`InventoryValuationProbe.cs:43-48`) looks only at the ORIGINAL journal's status, which is 5 or 6.

### Implementation
1. **F-351**, for `JournalStatus.Reversed`:
   - Load the POSTED reversal entry (`reverses = jid AND status = 4`).
   - Require the stock reversal's effective date to fall in the same fiscal period as that entry's date. Use `PeriodOfAsync`, as the existing rule does. Otherwise refuse with `must_match_journal_reversal_period`.
   - Default the date to the reversing entry's date when the caller sends none, if the API allows an empty date.
   - `Cancelled` keeps the existing posting-period rule.
   - Apply the same change in `StockAdjustment.cs`.
   - Routine (D-048). Record the rule and the choice "same period, not same date" in DECISIONS.md. "Same date" would be stricter, but it would refuse repairs whose reversing entry is in an open period while that exact date is not convenient. The period is what the probe compares.
2. **F-352(b), no workflow change:**
   - Extend `DeriveState` with the status of the reversal journal. A reversal row with `JournalAction = 2`:
     - whose journal is Cancelled (6) is **Failed**;
     - whose journal is still Draft, Pending or Approved is **Pending**, or a new "Reversal pending" state if the UI enum allows it. A new state is a UI/API contract change that needs AR and EN labels.
   - Extend the probe's "failed" query with: a reversal row whose `JournalAction = 2` journal is Cancelled, **and** the original journal is still Posted (4).
   - The manual repair (reversing J1 through the generic reversal, which `already_reversed` allows because cancelled reversals are ignored, `JournalService.cs:457`) clears the condition, because J1 then becomes 5.

### Affected components
- `Inventory/StockPosting.Reversal.cs`
- `Inventory/StockAdjustment.cs`
- `Inventory/StockPosting.cs` (`DeriveState` and its callers)
- `Inventory/InventoryValuationProbe.cs`
- possibly the stock-adjustment state derivation
- frontend state labels, if a new state is added

### Regression tests (PostgreSQL, 5433)
F-351:
- `StockReversal_AfterOutsideJournalReversal_OtherPeriod_Refused`: January receipt, GL reversal on 5 Feb, stock reversal on 3 Mar. Refused.
- `..._SamePeriod_Allowed`: GL on 5 Feb, stock on 20 Feb. Allowed, and `HasBlockersAsync(February)` is false.
- The mirror case: GL in March, stock in February. Refused.
- The same three cases for a stocktake adjustment.

F-352:
- `StockReversalJournal_Cancelled_StateFailed_ProbeBlocks`
- `..._ManualReReversal_ClearsFailed`
- The same for an adjustment.

The existing `StockReversalTests`, `StockAdjustmentTests` and `InventoryPeriodInvariantTests` stay green. The expected test count goes up; it never goes down.

**Migration:** none.

**Existing data:**
- The new probe condition can block a period close where data from before the fix holds a cancelled stock-reversal journal. That is the intended fail-closed signal. Document the repair (reverse J1) in the PR.
- Data from before the fix that was mis-dated by F-351 cannot be repaired by the application, because stock reversal rows are append-only. Use a diagnostic query plus an accountant's correction (**OWNER DECISION** per company).

**Dependencies:** none. If OD-FIN-B chooses (a), the cancel refusal comes later in PKG-FIN-06, and the diagnostics stay useful for direct-SQL writers.

**Effort:** S to M.

**Parallel with:** PKG-FIN-01, 02, 03, 05, 08, 10. Merge it before or after PKG-FIN-04; both touch inventory, but in different files.

---

## PKG-FIN-08: pricing and tax round the line net twice (F-310)

**Classification:**
- 08a: an immediate fail-early defect correction (Medium).
- 08b: needs **OWNER DECISION (OD-FIN-E)**, because the two approved designs conflict.

### Root cause and evidence (re-verified)
- `CommercialDocumentService.cs:475-476` and `:485-487`:
  - The stored line net is the pricing `LineNet`.
  - The tax engine receives `TaxLineInput(n+1, Quantity, NetUnitPrice, 0, ...)`.
- `TaxEngine.Calculate`, `:128-129`, recomputes `qty x price` and rounds it with the TAX policy's mode and decimals (`RoundUnits`, `:42-50`).
- `PricingEngine.ExactLine` always rounds half away from zero with the PRICING decimals.
- The document totals come from the tax engine (`:494-495`).

**Requirements conflict (reported per CLAUDE.md "Source of Truth"):**
- `docs/PHASE-3.10.md:19` says the tax rounding policy rounds "every amount ... once".
- The pricing design seals its own rounded `LineNet`.
- Both are approved, and nothing says which one governs the line net.

### Implementation
- **08a: fail early, no change to accounting rules.**
  - At quote time (`CommercialDocumentService` quote and submit), compare each tax-engine line net with the sealed pricing `LineNet`. On any mismatch, refuse with `rounding_policy_mismatch` and the line number. The document then never reaches approval to stall in Pending (`CommercialRevenueAccountingEffect.cs:139`, `accounting_snapshot_not_representable`).
  - At policy save (`TaxConfigService.cs:493-495` and `PricingConfigService.cs:101-102`), refuse a tax `MoneyDecimals` that differs from the pricing `MoneyDecimals` (`rounding_decimals_mismatch`), in both directions.
  - Routine (D-048). Record it in DECISIONS.md.
  - Limitation: with HalfEven, midpoint lines are still refused by the quote check until 08b.
- **08b, after OD-FIN-E:**
  - Pass the sealed line net to the tax engine. Add an optional `LineAmount` to `TaxLineInput`; the engine uses it as is when it is present.
  - Keep `Quantity` and `UnitPrice` in the snapshot for display, so the snapshot schema stays additive.
  - Existing sealed snapshots are never recomputed. The content hash of new snapshots changes only when the field is present; an old snapshot has no `LineAmount` and keeps its hash. Verify this with the snapshot derivation tests (`TaxSchemaDerivationTests`).

**OWNER DECISION REQUIRED (OD-FIN-E): which rounding governs the commercial line net?**
- (a) The pricing `LineNet` governs. The tax policy's mode and decimals apply only to tax amounts and their allocation. **Recommended:** the price and the line are a pricing result, and tax is computed on the sealed net.
- (b) The tax policy governs the net. This changes the pricing rounding rule.
- (c) Require the two policies to be identical, and keep 08a permanently.

### Affected components
- `src/backend/Hasm.Infrastructure/Commercial/CommercialDocumentService.cs`
- `Taxes/TaxConfigService.cs`
- `Pricing/PricingConfigService.cs`
- 08b only: `Taxes/TaxEngine.cs` and `Taxes/TaxModel.cs`
- `messages.errors.ts` (AR and EN)

### Regression tests
- Integration:
  - `Quote_HalfEvenTax_MidpointLine_RefusedWithRoundingPolicyMismatch`: qty 3 x 0.835.
  - `PolicySave_TaxDecimalsDifferFromPricing_Refused`, in both directions.
  - `Quote_CompatiblePolicies_TotalNetEqualsSumOfLineNets_RevenueNotPending`.
- 08b:
  - A unit property test: whenever `LineAmount` is given, the tax-engine net equals the pricing `LineNet`.
  - `ExistingSnapshotHashUnchanged`.
- The existing `TaxEngineTests`, `PricingEngineTests` and `TaxRecognitionMatrixTests` stay green.

### Migration and compatibility
- No migration.
- Existing sealed documents that are stuck Pending because of this mismatch remain Pending. No approved recovery path exists yet (S4d-8, D-351). Add a read-only diagnostic and leave the recovery to that roadmap item.

**Dependencies:** 08a none. 08b after OD-FIN-E.

**Effort:** 08a S; 08b M.

**Parallel with:** all packages except PKG-FIN-09, which edits the same tax and commercial path.

---

## PKG-FIN-09: a line with no matching tax rule is silently untaxed (F-311)

**Classification:** needs **OWNER DECISION (OD-FIN-D)**.
- F-311 is classified as an improvement opportunity, Medium.
- The behaviour is intentional and pinned by `TaxResolverTests.cs:49-54`.
- It is a business rule in SRS 6.1/6.2.

### Evidence (re-verified)
`TaxResolver.cs:47-52,82` returns an empty component list when there is no candidate rule, and `TaxRecognitionMatrix.cs:83-84` accepts an all-empty snapshot as "untaxed".

### OWNER DECISION REQUIRED (OD-FIN-D)
- (a) Refuse submit with `no_tax_rule` for a line of a taxable document type when no rule applies. Untaxed supplies must then be configured explicitly with a NotApplicable, Exempt or ZeroRated override rule. **Recommended:** it matches the Phase 3.10 contract "every ambiguity is a refusal, never a guess".
- (b) Keep the behaviour, but seal an explicit `NotApplicable` marker and show a warning on the document and in the tax configuration.
- (c) Keep today's behaviour.

**Before the decision**, D-048 routine and optional (nonessential), with no change to tax behaviour: a read-only "tax rule coverage" diagnostic in the tax configuration screen. It lists the document types, operations and item or party classes that have no applicable rule on a chosen date. It is shared UI, AR and EN, and needs the QA gates.

### Implementation after (a)
- In `TaxResolver`, return a refusal for `candidates.Length == 0` when the document type is taxable.
- Migrate any companies that rely on silence: a pre-release diagnostic lists the document types and classes without rules. Before the change is enabled, each company must add explicit NotApplicable rules.
- Update the pinned `TaxResolverTests.cs:49-54` expectations to the owner-approved behaviour. This is a deliberate behaviour change recorded with the decision, not a weakening of tests. Keep the cases and assert the new refusal.

### Affected components
- `Taxes/TaxResolver.cs`
- `Taxes/TaxConfigService.cs`
- `CommercialAccounting/TaxRecognitionMatrix.cs`, for (b)
- the tax configuration page and `messages.*`

### Tests
- `Submit_RuleExpired_RefusedNoTaxRule`
- `Submit_ItemWithoutClass_RuleNarrowed_Refused`
- `Submit_ExplicitNotApplicableRule_Accepted`
- the coverage report test

**Migration:** none (a configuration and data-readiness step for each company).

**Dependencies:** OD-FIN-D. Run it after PKG-FIN-08a, which uses the same code path.

**Effort:** M.

**Parallel with:** packages outside G4.

---

## PKG-FIN-10: the statements' "agrees with the trial balance" checks are tautological (F-313)

**Classification:** a nonessential improvement (Low). No owner decision.

### Evidence (re-verified by reading `Statements.cs:209-210,233-234,272-278`)
- The source figures and the statement figures come from the same `current` dictionary (`FinancialStatements.cs:33`).
- `accounting_equation` is evaluated only for the current column.

### Implementation
- Compute the trial balance through `TrialBalanceCoreAsync` on the same date range and branch scope, in the same transaction or snapshot, and compare it per account with the statement rows. This makes the checks real.
- Add `accounting_equation_comparative`.
- If the cost is judged too high, rename the checks to what they verify ("every account with a balance is presented exactly once"). That is a UI text change, AR and EN.
- Partial independence: both paths still share `LinesCte`. Document that limit in the PR.

### Affected components
- `Reporting/Statements.cs`
- `Reporting/FinancialStatements.cs`
- `messages.statements.ts` (new check labels)

### Tests
`StatementUnitTests`:
- inject a divergent source and expect the check to fail;
- a comparative column that does not balance fails `accounting_equation_comparative`.

`FinancialStatementTests` stay green.

**Migration:** none.

**Dependencies:** none. Running it after PKG-FIN-03 gives a meaningful cross-check of the CTE fix.

**Effort:** S.

**Parallel with:** all packages except PKG-FIN-03 and F-182 (same reporting files).

---

## Owner decisions raised (none approved here)

| ID | Question | Recommendation | Blocks |
|---|---|---|---|
| OD-FIN-A | May a reversal be dated before its original (rule R3)? | Refuse it (`reversal_before_original`). | The R3 part of PKG-FIN-01 only. |
| OD-FIN-B | May users edit or cancel journals generated by the stock module? | (a) Refuse for the stock keys and the stock reversal drafts. Commercial COGS keeps D-421. | PKG-FIN-06 |
| OD-FIN-C | Group, reparent or mapping change with stock on hand: refuse, or reclassify automatically? | (a) Refuse now. Consider (c), a refusal plus an explicit reclassify action, later. | Only the optional reclassification. The refusal can ship under D-048, recorded. |
| OD-FIN-D | A line with no applicable tax rule: refuse or keep untaxed? | (a) Refuse (`no_tax_rule`), with explicit NotApplicable rules. | PKG-FIN-09 |
| OD-FIN-E | Which rounding governs the commercial line net, given the conflict between PHASE-3.10 and the pricing design? | (a) The pricing `LineNet` governs; the tax mode governs tax amounts only. | PKG-FIN-08b |
| (per company) | Repairing posted data found by the diagnostics of PKG-FIN-01, 02, 04, 06, 07 and 08 | An accountant's manual correction. The application never rewrites posted data. | none |

## Suggested order and parallelism

1. **Immediate, no owner decision:**
   - PKG-FIN-01, with R1 and R2. It carries a migration, so serialize it after S1b 0054.
   - In parallel: PKG-FIN-02, PKG-FIN-05a, PKG-FIN-07 and PKG-FIN-08a.
   - Run at most two implementation agents plus the lead (the CLAUDE.md agent limit).
2. **Next:**
   - PKG-FIN-03, after PKG-FIN-01. Do not run it alongside the F-182 work.
   - PKG-FIN-04, after S1b merges, because of the shared `CompanyInventoryService.cs`.
3. **After the owner answers:** the R3 part of PKG-FIN-01 (fold it into the same migration if the answer comes first), then PKG-FIN-06, PKG-FIN-08b and PKG-FIN-09.
4. **Nonessential:** PKG-FIN-10, PKG-FIN-05b (migration), the per-account inventory reconciliation report (PKG-FIN-04 step 6), and the tax coverage diagnostic (PKG-FIN-09).

Every package:
- needs an independent full-diff review;
- must run the PostgreSQL integration suite on 5433;
- must raise the expected test counts, never lower them;
- if it touches UI text, must also run the frontend typecheck, the build, the Tauri check, `check-qa.js` and the AR/EN screenshot QA.

## Findings re-checked: corrections and duplicates
- **F-120:** its "no owner approval" claim is wrong. Per V-F-120 and the S4d3-5 plan item 10, refusing edits is a recorded "workflow change, NOT adopted", so the owner must decide (OD-FIN-B). F-120 is also partly a known, retained behaviour for commercial COGS (D-421, INTEGRATION-STATUS:497(a)).
- **F-121:** under-scoped. V-F-121 adds trigger B, the group reparent. PKG-FIN-04 covers all three triggers.
- **F-352:** its "no owner" recommendation (a), refusing the cancel, is the same kind of change as F-120(a), so it is grouped under OD-FIN-B. Option (b) proceeds in PKG-FIN-07.
- **F-332:** the check has scope `"carry"`, so today it blocks only the carryforward, not the closing entry itself. The finding's wording "the closing and carryforward proceed" is accurate in effect. ROADMAP:609 already accepts the blocking, so no owner decision is needed.
- **F-310:** it exposes a conflict between two approved design documents (PHASE-3.10:19 and the pricing design). Per CLAUDE.md, it is reported as OD-FIN-E, not resolved here.
- No finding in this scope was found to be already fixed. No duplicates were found within this scope.
- F-312 and F-182 touch the same SQL, but they are different defects; coordinate the merge order.
