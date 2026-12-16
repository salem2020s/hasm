# P-PUR progress (LOCAL EVIDENCE)

| slice | status | evidence |
|---|---|---|
| M2-PUR-01a | DONE (unit); pending-entry fact BLOCKED: N-22 | `Master2GrniLedgerFactsReader` (delegates `GrniAccountIdentityRead`, `GrniTrialBalanceRead` = `LedgerReportService.TrialBalanceAsync(companyId, scope, includeZero, ct)`, `GrniPendingEntriesRead`); Master2GrniLedgerFactsReaderTests 7/7 plus the protected PurchasingNoPostingScanTests (12 together) green. Balance = -ClosingBalance (credit positive); absent row refuses `grni_account_not_in_ledger` (includeZero so a postless account is a real zero); no pending-entry source refuses `grni_pending_entries_unknown`, never zero. Mutation: sign inversion and zero substitution for an absent row each failed 2 tests; reverted. |
