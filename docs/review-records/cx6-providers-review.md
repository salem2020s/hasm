# Independent review record

* **Pull request:** none (branch origin/claude/cx6-providers, local integration review vs origin/feature/batch-1-2-cloud)
* **Head SHA reviewed (full 40 characters):** 20e16c201a545c9e9172f90dfe467dd68ff10fc8
* **Reviewer context:** separate Sonnet 5.5 subagent (Claude family), not the author's context; prompt: independently review CX-6 full diff, check read-only/fail-closed, entitlement and D-578 default, documented signatures vs Local's port, honest NOT RUN list.
* **Scope read:** full diff origin/feature/batch-1-2-cloud...head (4 files: CompanyMigrationContextReader.cs, CompanyMigrationContextReaderTests.cs, D-643 in docs/DECISIONS.md, docs/local-worker/CX6-PROVIDERS.md); ConfigurationPolicies.cs (IEntitlementPolicy, TrialEntitlementPolicy, MaxEnabledCurrencies), CompanyConfigurationService.cs:409, CompanySchema.Configuration.cs, CashVoucherService.cs:233, MigrationReconciliation.cs (MigrationContext); D-578; read-only git show of origin/local/LW-BATCH1-pre-refresh MigrationAnalysisRunner.cs.
* **Checks run (commands and results):** `nice -n 10 dotnet test --filter CompanyMigrationContextReaderTests` in tests/unit/Hasm.Infrastructure.Tests: 3 passed, 0 failed. Source greps confirm identical SQL columns and GetInt16 usage as CashVoucherService (existing production). No PostgreSQL run.
* **Findings:** (1) Low, CompanyMigrationContextReader.cs GetAsync: the SQL/reader path has no executed test (acknowledged in NOT RUN); Build is pure and covered. Accepted; add a PostgreSQL fact via the sanctioned entry at intake. (2) Low, class is not yet `: IMigrationContextProvider`; documented, one token at intake. (3) Info: the context joins enabled currencies only and returns null on zero or two bases, null/negative units or duplicates, so every missing fact fails closed; read-only SELECT, no SQL/migration/schema change, no gate opened, no protected file touched. Entitlement `MaxEnabledCurrencies > 1` matches the gate in CompanyConfigurationService:409 and TrialEntitlementPolicy returns 1 (false, fail closed). Duty default FourPerson matches D-578 (default). Documented port signature `Task<MigrationContext?> GetAsync(Guid, DateOnly, CancellationToken)` matches Local's interface line 17 and the reader exactly; MigrationContext record matches on branch. D-643 numbering follows D-640 (D-639 on another branch, noted).
* **Blocker or High findings open:** none
* **NOT VERIFIED:** the SQL against real PostgreSQL (no run, per brief); behaviour after Local intake and DI wiring; that the DP-04/D-322 reasoning for leaving IAllocatableDocumentTypes unregistered is the owner's intent (a conservative, fail-closed choice).
* **Verdict:** approve

## Design fidelity
no UI effect: backend and documentation only.
