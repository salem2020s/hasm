# Q-L31 STATUS: Lows of the reviews of Q-L23 and Q-L28 (and Q-L29 item 4)
- Status: ACTIVE. Branch `local/q-l31-c2-lows`. At claim time the integration head did not yet contain Q-L23 (49a2cb728a26), Q-L28 (7afc7c3cb284) nor `local/q-l14-fix-dotseg`; I merged those three branches (identical commits, so the later integration merge is a no-op; one conflict in `lw/index.ts` resolved as the union of both export sets).
## Expected PG counts (written BEFORE the run)
BankReconciliationEndpointTests 9, BankReconciliationTests 40, StatementSourceDatabaseTests 5, ReconciliationIsolationTests 4, ReconciliationReportEndpointTests 3, ReconciliationReportIsolationTests 1, ReconciliationSessionManagerIntegrationTests 5 (registry), ReconciliationC2ContractTests 6 (explicit) = 73, skipped 0.
## Done (Status: DELIVERED)
1. `Map`: only `BankStatementImport.UqFile` -> `statement_file_already_imported`; any other unique violation -> the existing generic `bank_reconciliation_refused` (no new code). Unit test class `BankReconciliationUniqueMappingTests` (5 cases incl. UqOpen).
2. The three new `IReconciliationPort` members are ABSTRACT like every other member (codebase convention is no defaults); the three test doubles implement them explicitly; a unit test pins `IsAbstract`.
3. `conflictRefFromResponse` THROWS `ConflictBodyConsumedError` when the body was already consumed (documented: call it before `errorFromResponse`); `ndate` rejects impossible dates (2026-02-30, 2025-02-29, month 13/00) while 2024-02-29 passes; also `statementLines[].amount` now needs an exact decimal string (review L3).
4. OpsTransport guard clause (whitespace, backslash, `#`): dedicated test (15 hostile paths, plus the clean path still passes). Needed `local/q-l14-fix-dotseg` (merged here, see above).
## Executed
- PG (LOCAL EVIDENCE) 73/73 passed, skipped 0, expected as written above.
- Full Hasm.Infrastructure.Tests 8430 passed, 0 failed, 2 skipped; full Hasm.Api.Tests 494/494 passed.
- api-client vitest `src/lw`: 9 files, 97 tests passed. typecheck 0 errors, build OK, check-qa OK.
- Mutation: frontend (consumed-body check, real-date check, amount decimal check, guard clause removal) 5 tests failed, all killed; backend (generic fallback reverted to the old code) 3 failed, killed. Restored.
## NOT RUN
- Full web vitest; hosted CI.
