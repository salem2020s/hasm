# Phase 3.20 PLAN (bank reconciliation service layer, V-36 conditions; inert, no posting, D-214 closed)

Finding: V-57 and the code show conditions 4 (frozen reviewed session, PostgreSQL) and 5 (scan at review and close) are already enforced inside `BankReconciliationService`/0074; conditions 1 to 3 are caller-supplied there. Existing files are NOT edited: a new layer wraps the service through a port.

Tasks
1. `ReconciliationSessionRules.cs`: permission codes (own class, not PermissionCatalog), state machine (Open/Reviewed/Closed, default deny, no Open->Closed edge), exact-decimal per-currency difference.
2. `ReconciliationSessionManager.cs`: principal seam (C1), source hash+retention seam and statement number from source only (C2, C3), review/close with scan and open-flag gate and no force path (C4, C5), manual match/unmatch, suggestions via `StatementMatcher`; `IReconciliationPort` (+ adapter, no posting operation).
3. `ReconciliationSessionManagerTests.cs`: a group per condition, matrix, difference, reflection guards.
4. Mutation check, whole-project run, commit.
