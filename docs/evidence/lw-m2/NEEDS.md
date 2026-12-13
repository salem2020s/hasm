# LW-M2 NEEDS (blockers and requests to Cloud)

## 3.17 R4 (credit-limit seam)
1. **Refuse mapping.** `CommercialDocumentService` (not in my scope) refuses any outcome other than `NotEvaluated` and an existing test pins `CreditLimitOutcome == [NotEvaluated]`. So `Refuse` can only abort via `CreditLimitExceededException`; a 409 `credit_limit_exceeded` mapping needs a Cloud change of the call site and of the pinned test, only when the owner answers Q-R6 other than warn-only. Done instead: seam contract untouched, warn-only default.
2. **Persistent warning record** needs a company table: `phase-3.17/MIGRATION-REQUEST-1.md`. Done instead: null sink.
3. **Permission code** for reading warnings: none added (no endpoint exists); the lead allocates the name with the migration.
4. **Production composition** `ReceivableCreditLimitCheck` is not registered (no DI edit allowed). Cloud wires it when R4 is activated.
