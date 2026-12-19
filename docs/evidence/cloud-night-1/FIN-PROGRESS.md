# FIN-PROGRESS (CLOUD-NIGHT-FIN, Agent A)

| Slice | Status | Files | Tests (real counts) | NOT VERIFIED / blocker |
|---|---|---|---|---|
| FIN-01 | EXISTING (not re-implemented) | Receivables/ReceivablesReadService.cs, OpenItemReader.cs, AllocationReadManagementService.cs | not re-run in isolation | endpoint wiring is a shared edit (lead slot) |
| FIN-02 | EXISTING / not re-done | Receivables/AllocationService.cs, Allocation/AuthorizedAllocationService.cs, Posting/ | not re-run | posting stays closed (D-214); no schema change |
| FIN-03 | VERIFIED EXISTING, citation finding | Receivables/ReceivableCreditLimitCheck.cs (OpenItemExposureSource) | not re-run | D-595 is the L4a LICENCE-limit decision, NOT a credit-limit decision (docs/DECISIONS.md line 585); the credit-limit rule is 3.17 Q-R6 warn-only. The Sales consumer docs (LB-NEXT N6-T2) cite the wrong decision: correction belongs to the lead/Local. Warning persistence needs a migration (not installed) |
| FIN-04 | EXISTING | Receivables/CreditNoteSkeleton.cs | not re-run | no production type registration (not mine) |
| FIN-05 | BLOCKED (already fail closed) | Reporting/ReceivablesReportDocuments.cs (IStatementEntrySource, NoStatementEntrySource, endpoint answers 501 `statement_source_not_registered`) | n/a | a real source needs the per-type sign convention and the dated-allocation rule (OA-23), both undecided; installed schema has no allocation date. A duplicate seam I wrote was removed (name clash, not mine to own: Reporting is Agent B's) |
| FIN-06 | EXISTING | Receivables/AgeingReport.cs, PartyStatement.cs, Reports/ | not re-run | none found |
| FIN-07 | BLOCKED | none | n/a | T-AR-005 owner-blocked (P11 governing record not confirmed; REMAINING-WORK-INVENTORY row T-AR-005) |
| FIN-08 | BLOCKED (posting closed) | InterBranch/ClearingBalanceReport.cs exists | n/a | T-AR-006 settlement posting behind gate; no new work |
| FIN-09 | PARTIAL / BLOCKED | Cheques/ChequeRegisterService.cs (party existence checked) | n/a | document/open-item links need schema 0083/0084 (migration agent); party role/active rule for cheques is not in any approved document, not invented |
| FIN-10 | EXISTING | Cheques/ChequeRegisterService.cs (idempotency, revision, FOR UPDATE, replay) | n/a | schema extensions are 0083/0084 |
| FIN-11 | EXISTING | Cheques/Register/AuthorizedChequeService.cs (ClosedChequeWriteGate) | n/a | route activation is a shared edit/gate |
| FIN-12 | DONE (unit) | BankReconciliationService.ListMatchesAsync, IReconciliationPort.ListMatchesAsync, BankReconciliationReportService (Matches, MatchesIncluded), Api/BankReconciliationReportEndpoints.cs (`matches`) | unit 3 new (ReconciliationReportMatchesTests); 345 passed in the filtered set Reopen/Reconciliation/Lw14/Lw25; PG assertion in ReconciliationReportEndpointTests updated (compiles) | PostgreSQL test NOT RUN (Cloud PG only through cloud-validate by the lead); SQL scoping (session + bank account in WHERE) only verified by that PG test |
| FIN-13 | EXISTING | BankReconciliation/Source/EncryptedStatementSourceStore.cs, StatementImportPipeline.cs | not re-run | production source-store registration is a shared edit |
| FIN-14 | PARTIAL (guard added) | BankReconciliation/ReconciliationReopenWorkflow.cs: `HasExecutedRequest` port member and `session_superseded` refusal (a closed session with an Executed reopen is Superseded per design section 3 and cannot spawn a second successor) | unit 2 new in ReconciliationReopenWorkflowTests; mutation-checked (guard disabled -> test fails); both in-memory ports updated | durable (PostgreSQL) port needs the S1/S2 migration request (not installed, not authored here); gate stays off, no DI/route |
| FIN-15 | NOT STARTED | - | - | time-boxed; V-36/37 boundaries unchanged |
| FIN-16 | REQUEST ONLY | see hand-back | - | PG run is lead-only (--trusted-ref) |

Builds: Hasm.Infrastructure.Tests, Hasm.Api and Hasm.Database.IntegrationTests built with 0 errors.


## Continuation 2 (claude/cloud-night-fin-2): production integration wiring (lead slot transferred to this agent)

Files: Hasm.Api/Program.cs (6 lines), Hasm.Api/Company/FinanceCompositionSetup.cs (new), Hasm.Api/Company/ChequeWriteEndpoints.cs (new), Hasm.Api/Company/CommercialEndpoints.cs (credit-limit param), ChequeReadEndpoints.cs (3 members private -> internal).

| Item | Wiring | Fail-closed state |
|---|---|---|
| FIN-01 receivables / allocation READ | already wired in Program (AddHasmReceivablesRead, AddHasmAllocationRead, Map...); added the LW-M17 open-items EXPORT (AddHasmOpenItemsExport, MapOpenItemsExportEndpoints): company.receivables.view, 403 before 400, current amounts only | no receivable type registered: empty |
| FIN-02 allocation WRITE routes | AddHasmAllocationWrites + MapAllocationEndpoints (4 POST) | ClosedAllocationWriteGate: 501 allocation_writes_not_enabled; UnavailableAllocationApprovalAuthority denies all |
| FIN-03 credit limit | ReceivableCreditLimitCheck registered as ICreditLimitCheck (WarnOnly, null sink, OpenItemExposureSource over IReceivableDocumentTypes.Receivable) and passed to CommercialDocumentService | outcome always NotEvaluated; Refuse never composed; cite 3.17 Q-R6 (D-595 is the L4a licence limit) |
| FIN-04 credit/debit note skeleton | NOT registered, by design: D-049 / FIN-04 definition forbid a production note-type registration; test pins registry.IsRegistered(credit_note|debit_note) == false | n/a |
| FIN-11 cheque WRITE routes | AddHasmChequeWrites + MapChequeWriteEndpoints (POST /cheques, POST /cheques/{id}/transitions) over AuthorizedChequeService, existing codes company.cheques.register / .transition | ClosedChequeWriteGate: 501 cheque_writes_not_enabled after 403/404 guard |
| FIN-13 statement source | AddHasmStatementSourceStore: EncryptedStatementSourceStore + StatementImportPipeline only when Reconciliation:StatementSourceDirectory is an absolute directory; else NoStatementSourceStore (501 statement_source_store_not_configured) | default (no config) = 501 |

Tests (executed): Hasm.Api.Tests FinanceWiringTests 7 passed; whole Hasm.Api.Tests before the last edit 478 passed, the 3 failures were my own new tests (fixed, now 7/7). AllocationEndpointsInertTests pin changed from "Program does not map" to "Program maps with the closed gate only" (no Fixed* gate/authority in Program).
PG facts written, compile OK, NOT RUN (lead via cloud-validate.sh): Hasm.Database.IntegrationTests.FinanceWiringEndpointTests (3 facts).

### FIN-14 / FIN-15 / FIN-16 (continuation 2)
- FIN-14 FINISHED (application level, in-memory port): found and fixed a real defect: Execute created the successor BEFORE the compare-and-set, so a lost race left an orphan successor. The port now has ONE atomic `TryExecute(requestId, closedSessionId)` (CAS Approved->Executed and successor creation in one unit; null = lost race, nothing created) replacing `CreateSuccessorSession`; Execute also refuses `session_superseded` when another request already executed. Tests: 2 new (superseded at execute; lost race creates no orphan and the retry creates exactly one), residual lost-CAS test strengthened (0 successors after the lost attempt, 1 after retry, still 1 after a second execute), both in-memory ports updated; 29 passed in the Reopen filter; mutation check: deleting the superseded guard in Execute fails Fin14_execute_refuses... (1 failed), restored. Durable (PostgreSQL) port + S1/S2/S3 tables remain a migration request (not installed); gate off, no DI/route.
- FIN-15 prepared (eligible part): `ReconciliationEvidenceAssembler` (pure) builds the evidence and seal of a session being closed from the existing read port data (D-648 section 4; V-36 conditions 4/5): refuses not closed / not reviewed / closer == reviewer / open flag / foreign or voided or duplicate match / bad hash / bad currency. 12 tests passed. NOT done, blocked: adjustment/write-off of differences (PHASE-3.20-3.26 package B: "separate approved documents are an open owner question"), seal persistence (S1 migration request), source-hash reader port (which statement files belong to a session is not in the port), PA-3/PA-4 SQL. No posting, no migration edit.
- FIN-16: class list and counts in docs/evidence/cloud-night-1/PG-REGISTRY-REQUEST-FIN-WIRING.md for the lead's cloud-validate run (NOT RUN here).

### Final runs of continuation 2 (head after this commit)
- Hasm.Infrastructure.Tests full: Passed 7589, Failed 0, Skipped 0. Hasm.Api.Tests full: Passed 481, Failed 0, Skipped 0. Hasm.Database.IntegrationTests builds with 0 errors (PostgreSQL facts NOT run).
- One pin had to change with the lead-ordered wiring: CreditLimitEvaluatorTests "the check is wired nowhere" now allows exactly FinanceCompositionSetup.cs and asserts WarnOnly + NullCreditLimitWarningSink + no Refuse there (any other wiring still fails; renamed ..._wired_only_in_the_warn_only_finance_composition).
- Mutation checks: composing an OPEN cheque gate (FixedChequeWriteGate(true)) fails FinanceWiringTests (1 failed), restored; Reopen Execute superseded guard removed fails 1 fact, restored.
- Blocked items unchanged: FIN-05 (OA-23 / dated allocation), FIN-07 (T-AR-005 P11), FIN-08 (posting gate), FIN-09 (0083/0084 authorization).

### Activation and handover notes (review fin-2, L-2)
- ACTIVATION: setting the configuration key `Reconciliation:StatementSourceDirectory` (absolute directory) opens the live statement import (the reconciliation codes are registered); without it the import is unconditionally 501. It is operator-controlled and must be listed in the owner-facing activation handover.
- Failure mode: a relative/invalid value, a path that is an existing file, or an existing directory the process cannot list now fails CLOSED at composition (NoStatementSourceStore, 501, nothing written). Before the fix an IOException/UnauthorizedAccessException was not caught at composition. A directory that lists fine but fails on first write still surfaces as an error at first use (nothing is retained).
- L-1: the 400s that precede the 403 in ChequeWriteEndpoints are syntax-only (null body, malformed id or If-Match) and leak nothing; documented in the endpoint comment.
- L-3: the durable port contract of TryExecute is per session (also refuses when the session already has an Executed request); in-memory ports pinned by a test.
