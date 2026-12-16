# REQUEST (Local to Cloud): wiring and registry items - LOCAL EVIDENCE, no code

## W1 sales-return adapter - VERIFIED, no change requested
`SalesReturnFactsSource.ReadAlreadyReturned` returns `null` (never an authoritative `new(0,0,0)`) unless the loader PROVED no earlier return exists (then proven zero amounts); another company/document/line also gives null. The consumer refuses `sales_return_cost_not_provable` on null before the plan (tests in A2-A6.md). Local never edited the adapter.

## W2 clearing-tax adapter
Any Cloud adapter that implements `IClearingFactsReader` for `MasterSupplierClearingApplication` must implement `IClearingTaxFactsStatus` and report `ExpectedTaxKnown == true` ONLY when it reads the sealed expected tax and answers unknown (never zero) for NULL/unreadable tax. `EstablishedTaxFacts` now refuses an inner reader that reports unknown (the raw `SqlSupplierInvoiceClearingReader` keeps reporting false and cannot be wrapped). Residual: a plain decorator that hides the status can still be wrapped; the composer must not do that around the SQL reader.

## W3 registry expected counts (R-M2-03)
| class | expected | evidence |
|---|---|---|
| MasterRecurringTemplateSqlTests | 11 | m1b/A1.md (strict gate PASS, 0 skipped) |
| MasterRecurringLifecyclePgTests | 7 | m1b/A7.md (PASS, 0 skipped) |
| MasterRecurringPersistenceInvariantTests | 4 | m1b/A7.md (PASS, 0 skipped) |

Guard-test allow-list REQUESTs found so far: none for the new files (the designer, purchasing and engine-caller guards passed with `SqlRecurringTemplateStore` present; filter runs of `ReportDesign` and `Purchasing` classes green).
Wiring calls of Part B adapters (R-M2-02): written after S1 when Part B starts.

## Other Cloud/owner notes
- `SqlRecurringTemplateStore(resolver, companyId, clock)`: Cloud wiring constructs it per company; `RecurringTemplateService` must be given THIS store and the ledger-backed `IRecurringRunStore`; edits must use `UpdateAsync(actor, companyId, ...)`.
- N-11: existing evidence records are not editable by the runtime; see TEXT-CORRECTIONS.md and LEDGER.md.
