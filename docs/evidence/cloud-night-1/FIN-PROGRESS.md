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
