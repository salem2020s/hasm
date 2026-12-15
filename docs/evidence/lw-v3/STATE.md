# LW-V3 state (continuous phase, base 078a9dea3)

Statuses: NOT-STARTED, IN-PROGRESS, BLOCKED-PARTIAL, BLOCKED, DELIVERED-VALIDATED, DONE. A delivered child slice never completes a parent. Initial-tranche detail is preserved in INITIAL-DELIVERY.md and git history (I01..I05 unchanged).
Temporary Cloud reservation: tests/integration/Hasm.Api.Tests/Lw21/AllocationEndpointsInertTests.cs is NOT edited until the owner releases it.

## Parents (72)
| ID | Status | Completed child slices / note |
|---|---|---|
| T-CDF-004 | IN-PROGRESS | child: NegativeStockObligationAlertSource bound/scope/field tests (7/7); S8 open behavior blocked (Cloud routes) |
| T-CDF-001 | IN-PROGRESS | child: strict local PG facts on existing reviewed classes, all PASS with executed==expected, 0 skipped: CogsReclassEffectTests 12/12, CommercialDeliveryRevenueEffectTests 13/13, CogsReclassPostGuardTests 9/9, CommercialCogsPendingTests 4/4 (Pending refusal facts, CDF-003), RecoveryRecheckSeparateEffectsTests 3/3 (LOCAL EVIDENCE, not Cloud validation). Q-CDF-006 authorization/Q-ACC-013 still gate activation; no new test needed so far |
| T-CDF-002, 005 | IN-PROGRESS | strict local PG facts on existing classes: CommercialRevenueEffectTests 18/18, CommercialRevenueEffectAtomicityTests 11/11 (effect set, atomicity, no registration change). R3-R7 criteria / OQ-A/D471 5k conditions still gate more; no new test written yet |
| T-CDF-003 | IN-PROGRESS | Pending 4/4 (see CDF-001). D650 seam located: InvoiceRoundingToleranceOptions in SupplierInvoiceClearing.cs, existing tests in D214TestCompositionIsolationTests; child added: V3InvoiceRoundingSeamScaleTests 5/5 (one-minor-unit band at scales 0/2/3 both directions, closed/null accept nothing, exact clearing, single switch). Q-ACC-015/Q-TAX-002 mechanism still gates activation |
| T-CDF-006 | BLOCKED | needs reviewed CDF-002 + PUR-002 + SAL-003 composition integrated by Cloud (N-11 family); no independent child |
| T-ACC-010 | IN-PROGRESS | examined earlier: no gap found in existing tests |
| T-INV-001 | BLOCKED-PARTIAL | examined: no expiry-disposal source exists in src/backend (only ExpiryCorrection, a different feature); disposal needs DP-08/Q-INV-001 debit mapping, so nothing runnable without inventing mapping (see NEEDS N-6) |
| T-INV-002 | IN-PROGRESS | child: TrackedReturnRule precedence/trim/boundary/expiry/null tests (Lw22 23/23, commit dd32e26be) |
| T-INV-003 | IN-PROGRESS | examined earlier: no gap found |
| T-INV-010 | IN-PROGRESS | I03 slice delivered earlier |
| T-PUR-001 | BLOCKED-PARTIAL | persistence needs unauthorized 0076 (no GRNI journal-link schema in CompanyDatabase); schema-free GRNI register/clearing already covered by GrniRegisterTests (15 refs), SupplierInvoiceClearingServiceTests (14); NEEDS N-11c |
| T-PUR-002 | IN-PROGRESS | child: return-lineage pool exhaustion/boundary/no-split tests (V3PurchaseReturnLineageResidualTests 9/9, fe0e34322); pure matching/landed-cost engines already well covered by existing tests |
| T-SAL-001 | BLOCKED | depends on PUR-001 (company 0076 not authorized, N-11) and CDF-005 integration; no independent child beyond existing tests |
| T-SAL-003 | IN-PROGRESS | examined: SalesComposition/types/links/gate pinned by SalesFoundationUnitTests (role 0, prefixes, no production registration) and SalesProductionGateTests; no gap found |
| T-SAL-004 | BLOCKED | no tracked-line contract for sales documents; NEEDS N-11a |
| T-SAL-002 | IN-PROGRESS | child: SalesReturnEligibility precedence/sequential/replay tests (Lw22 23/23, dd32e26be) |
| T-SAL-004 | BLOCKED | N-11: no sales tracked-line contract |
| T-AR-002 | IN-PROGRESS | child: coordinator company isolation/malformed plan/mapping-not-asked/concurrent replay (V3AllocationPostingCoordinatorResidualTests; coordinator filter 11/11) |
| T-AR-001, 003 | IN-PROGRESS | examined earlier: no gap found in existing tests |
| T-AR-004 | IN-PROGRESS | child: open-items export totals/order/scope/cancel tests (10/10, c7b467cc3) |
| T-AR-005, T-AR-007 | BLOCKED | N-13: no approved DP-07/Q-ACC-009 rule, no mapping source; AR-007 depends on AR-005 |
| T-AR-006 | IN-PROGRESS | examined earlier: no gap found |
| T-FX-001 | IN-PROGRESS | examined earlier: no gap found |
| T-FX-002 | IN-PROGRESS | child: planner rounding/balance/exact-residual/refusal tests (17/17, aaf1e1a66) |
| T-CASH-002 | BLOCKED | PA1/4/8 exact-SQL approvals absent and no PA test class exists; NEEDS N-11b |
| T-CASH-006 | IN-PROGRESS | child: D-648 reopen workflow residuals (V3BankReopenWorkflowResidualTests 7/7: empty principal, note/permission per step, expiry at instant, lost CAS, evidence untouched, seal sensitivity). Close storage/persistence needs exact schema (not authorized) |
| T-CASH-004, 005 | IN-PROGRESS | examined: ChequeStateMachineTests (11 refs) + ChequePolicyGate.ActivationAuthorized=false (R-01 evidence pending); no gap found |
| T-CASH-003 | BLOCKED | N-13: needs AR-003 and dedicated link schema; no reviewed exact link contract |
| T-MIG-003, T-MIG-004 | IN-PROGRESS | child: opening validators/reconciliation residual refusals (V3MigrationReconciliationResidualTests 6/6) |
| T-MIG-001, 002, 006, 007, 008 | IN-PROGRESS | examined: existing stage (110+20 refs), analysis runner (7), encryption (60+), trial counter (53) tests cover the schema-free surface; persistence/real apply blocked on 0084/0051 |
| T-MIG-005 | BLOCKED | no reference-history contract or SQL (NEEDS N-12) |
| T-MIG-009 | BLOCKED | revision-3 stage contract absent; Cloud review/wiring (NEEDS N-12) |
| T-ADM-004, 006 | IN-PROGRESS | examined earlier: no gap found; ADM-006 needs WIN-002 |
| T-ADM-005 | BLOCKED-PARTIAL | existing SupportBundle/LogRedactor/OperationsEvidence tests (29 refs) cover migration-free diagnostics; S2/S8 operations needs Cloud service paths and open Q-ADM-006/007 (not in repo) |
| T-RPT-002 | IN-PROGRESS | child: operational report definition coverage (V3OperationalReportDefinitionsTests 7/7: unique ids, real catalog permission codes, required date range, bilingual titles/columns, parameter sets, Find). No contract for further definitions found |
| T-RPT-005, 006 | IN-PROGRESS | examined: design engine refuses design_mixed_currency (existing tests); persistence 0078 not authorized |
| T-RPT-001, 007 | BLOCKED | 001 needs AR-004/SAL-001 statement source; 007 needs specialist/D-634 gate |
| T-PRT-001 | IN-PROGRESS | child: print label resolver fail-closed tests (V3PrintLabelResolverFailClosedTests 9/9); permitted-name paths are PG facts (CommercialPrintSourceTests); P20 review/Cloud wiring pending |
| T-PRT-003 | IN-PROGRESS | child slice delivered: V3PrintDictionaryCoverageTests (12/12; builders fill exactly the dictionary allow-lists, lifecycle status/finality, unknown type null); designer/preview UI children still unexamined |
| T-PRT-002 | IN-PROGRESS | I02 slice delivered earlier |
| T-QA-005, T-QA-006 | BLOCKED | no reserved e2e path and no Cloud real-backend runner; NEEDS N-10 (restore itself external per ledger) |
| T-QA-001, 002, 003 | BLOCKED | N-13: Cloud registry/real routes, ACC-008 test composition, approved Q-QA-004 matrix all absent (strict local PG facts already recorded under CDF rows) |
| T-QA-008 | IN-PROGRESS | evidence rows in STATE/METRICS kept current per commit; canonical traceability doc is Cloud-owned |
| T-QA-007 | IN-PROGRESS | I05 drafts exist |
| T-IDN-004 | IN-PROGRESS | examined: KeyRetireAndRestoreApprovalTests cover claim-once/payload binding/stale; no gap found yet; runbook gap unexamined |
| T-SEC-005 | IN-PROGRESS | examined: encryption tests mutation-grade; no gap found |
| T-UPD-003 | BLOCKED | every child needs the UPD-002 contract, which does not exist (searched docs/api-contracts and src/backend); NEEDS N-9 |
| T-LNX-001 | IN-PROGRESS | I01 slice delivered earlier |
| T-LNX-004 | IN-PROGRESS | I01 slice + child: backup units least-privilege/tmpfiles-ownership/single-schedule pins (V3LinuxBackupUnitsPinTests 7/7) |
| T-LNX-002 | IN-PROGRESS | child: nginx template `server_tokens off` + 12 offline negative TLS/proxy pins (V3LinuxTlsEdgeNegativeTests; Lw20 filter 38/38); real TLS on a host external |
| T-LNX-003 | IN-PROGRESS | child written, UNVERIFIED: loopback-only health/readiness smoke consumer + stub-server test (exit 0/2/3/4, body never echoed); owner run N-8. Routes are Cloud's and exist (/api/v1/health, /api/v1/health/ready) |
| T-LNX-005 | BLOCKED | needs the UPD-002/LNX-002 update contract (none exists); NEEDS N-9 |
| T-UI-002, 003, 004, 006 | IN-PROGRESS | I04 slice delivered earlier |
| T-UI-005 | BLOCKED | N-13: depends on SAL-004 (N-11 blocked) and CASH-005 composition; no stable contracts |
| T-WIN-001 | BLOCKED (external, Cloud-reserved) | no local work permitted |

## Sweep notes (source examined, no further runnable child found yet)
- T-AR-006/T-FX-001 area: FxSettlementGate (7 tests incl. null/blank/rate cases) and RealizedFxSettlementPlanner already cover the inert interface; settlement persistence needs 0082/mapping (not authorized).
- T-CASH-005: ChequeStateMachineTests exist (11 refs); ChequePolicyGate.ActivationAuthorized=false (R-01 evidence pending): no activation work possible.
- T-RPT-005/006: ReportDesignEngine already refuses design_mixed_currency (ReportDesignerServiceTests 7 refs, Formula tests 4); persistence 0078 not authorized.
- T-INV-001: see NEEDS N-6.
- T-AR-001/003: AuthorizedAllocationService (13 refs) + AllocationSourceScope (12) tests, StatementBuilder (19 refs), AllocationSuggester (7), CreditNoteSkeleton (3) already covered; authority/wrapper edits are Cloud.
- T-INV-003: ReservationPostingRule/guard (14 tests incl. precision, fail-closed privilege, detail cap, source-scan pins) and ReservationService tests exist; 0079 not authorized; no gap.
- T-ADM-004: Lw15 reference conformance tests run 12/12 passed (ReferenceConformanceTests filter), no delta found.
- T-MIG-007: TrialCounterModel/Rules/Chain/EffectiveCount covered by ~53 references in LicenceStateTests (opening-data criteria, idempotency, concurrency, floors, chain tamper); no gap. T-MIG-001/002: DataMigrationStageTests (110 refs) + invariant tests (20) + MigrationAnalysisRunnerTests (7) exist; persistence needs 0084/0051 (not authorized). T-ACC-010: KeyRotationCheckTests (30) + KeyRotationDrillTests (7) exist.
- T-SEC-005/T-MIG-006: FileEncryptionTests (every-byte tamper flip, context binding, rotation/rewrap, fail-closed key ring, no path leak) and EncryptionKeyRetirementTests (60 refs) already give regression/mutation-grade evidence; no security redesign allowed; no gap.
Still to examine (NOT-STARTED rows above): remaining CDF, ACC-010, INV-003, PUR-001, SAL-001/003/004, AR-001/003/005/007, CASH-002/003/004/006, MIG-001/002/005..009, ADM-004..006, RPT-001/002/007, PRT-001/003, QA-*, IDN-004, SEC-005, UPD-003, LNX-003/005, UI-005.

Count: 71 eligible-to-examine + WIN-001 = 72. No parent is BLOCKED except WIN-001; NOT-STARTED rows are examined in order of readiness (see METRICS for the running sweep).
