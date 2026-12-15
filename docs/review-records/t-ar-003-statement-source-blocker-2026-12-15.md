# T-AR-003 statement entry source: blocker record (2026-12-15)

Status: NOT IMPLEMENTED (fail-closed). No code, SQL, migration, permission or preset change was made.

## Evidence consulted (answer register first)
- Q-AR-006 (`docs/strategy/batch0/supplement/EXECUTION-ANSWER-REGISTER.md` section Q-AR-006; `QUESTION-REGISTER.md`; `RESIDUAL-QUESTIONS-RESOLUTION.md`): Answer = "sign and side declared by each type registration (3.15/3.16), base totals at the sealed document rate; register the sources in the type activation PRs". Reconciled condition: lead confirms compatibility with current code before implementation.
- `docs/PHASE-3.17.md` Q-PT-4 (line 188) and Q-PT-3 (line 187); `docs/api-contracts/receivables-statement.md`.
- Code: `NoStatementEntrySource` / `IStatementEntrySource` (`Reporting/ReceivablesReportDocuments.cs`), `ReceivablesReadService` (production `Receivable` and `Payable` type lists are `[]`), `AllocationService` (`IAllocatableDocumentTypes`; production composes `NoAllocatableDocumentTypes`, empty), `PartyStatement.cs` (takes a SIGNED amount from the caller).

## Why nothing can be implemented without inventing a rule
1. The approved answer places sign and side in each type registration and the source registration in the type activation PRs. Production has no type registration with a sign or side: the receivable/payable type lists are empty and `NoAllocatableDocumentTypes` is the production composition (sales invoice 3.16 S1 and supplier invoice 3.15 S6 are not registered; credit/debit notes, returns stay unclassified). A production source today would have no approved sign or classification to read; any hard-coded one would be a guess (forbidden by Q-PT-4).
2. The answer says "base totals at the sealed document rate"; the contract says base-currency totals are not delivered. Neither is in scope without the rate, and both need the type activation.
3. Q-PT-3: allocations (settlements) are undated, so a period statement (opening balance, settlements inside the period) cannot be derived exactly from existing data; open-item readers return open items only, not settled documents. A dated settlement source is an unapproved schema/data dependency (migration needed).
4. Posted documents exist only when D-214 posting gates open; until then an empty result is the only honest data, and registering a source before types are classified would turn the explicit 501 into a silently empty statement that cannot be distinguished from "no activity".

## Open question(s) for the lead/owner
- Q1: Which type registration PR (3.15 S6 supplier invoice, 3.16 S1 sales invoice) is the first to declare sign/side so the statement source is registered with it? (Answer says "register the sources in the type activation PRs"; this task is therefore sequenced after SAL-001 per BATCH-1-PLAN T-AR-003 "L2 AFTER: SAL-001".)
- Q2: How are period settlements dated (Q-PT-3)? A statement needs dated allocation movements; this needs the R3 allocation date or a dated source (migration/protected SQL, owner-reserved).
- Q3: Is 501 until activation the accepted production behaviour (recommended: yes, keep fail-closed)?

Recommendation: keep `NoStatementEntrySource`; implement the source inside the first type-activation PR with unit tests (sign, currency isolation, opening balance, voided) and PG facts then.
