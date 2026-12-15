# LW-V3 state (continuous phase, base 078a9dea3)

Statuses: NOT-STARTED, IN-PROGRESS, BLOCKED-PARTIAL, BLOCKED, DELIVERED-VALIDATED, DONE. A delivered child slice never completes a parent. BLOCKED-PARTIAL = every locally runnable child examined and delivered (or shown to need nothing), the remainder gated by the named NEEDS item. Initial-tranche detail is preserved in INITIAL-DELIVERY.md and git history (I01..I05 unchanged).
Temporary Cloud reservation: tests/integration/Hasm.Api.Tests/Lw21/AllocationEndpointsInertTests.cs is NOT edited until the owner releases it.

## Parents (72)
| ID | Status | Completed child slices / blocker |
|---|---|---|
| T-CDF-004 | BLOCKED-PARTIAL | NegativeStockObligationAlertSource bound/scope/field tests (7/7); S8 open behavior needs Cloud routes (N-4) |
| T-CDF-001 | BLOCKED-PARTIAL | strict local PG facts, executed==expected, 0 skipped: CogsReclassEffectTests 12/12, CommercialDeliveryRevenueEffectTests 13/13, CogsReclassPostGuardTests 9/9, CommercialCogsPendingTests 4/4, RecoveryRecheckSeparateEffectsTests 3/3 (LOCAL EVIDENCE). Q-CDF-006/Q-ACC-013 gate activation |
| T-CDF-002, 005 | BLOCKED-PARTIAL | strict local PG facts: CommercialRevenueEffectTests 18/18, CommercialRevenueEffectAtomicityTests 11/11. R3-R7/OQ-A/D471 5k conditions gate more |
| T-CDF-003 | BLOCKED-PARTIAL | Pending 4/4; V3InvoiceRoundingSeamScaleTests 5/5 (D650 seam). Q-ACC-015/Q-TAX-002 mechanism gates activation |
| T-CDF-006 | BLOCKED | needs reviewed CDF-002 + PUR-002 + SAL-003 composition integrated by Cloud (N-11 family) |
| T-ACC-010 | BLOCKED-PARTIAL | examined: KeyRotationCheckTests (30) + KeyRotationDrillTests (7); no gap; real rotation external |
| T-INV-001 | BLOCKED-PARTIAL | no expiry-disposal source; needs DP-08/Q-INV-001 debit mapping (N-6) |
| T-INV-002 | BLOCKED-PARTIAL | TrackedReturnRule tests (Lw22 23/23, dd32e26be); remainder needs SAL-004/PUR-001 (N-11) |
| T-INV-003 | BLOCKED-PARTIAL | examined: reservation rule/guard (14) + service tests exist; 0079 not authorized; no gap |
| T-INV-010 | BLOCKED-PARTIAL | I03 slice delivered; remainder gated by Cloud wiring |
| T-PUR-001 | BLOCKED-PARTIAL | needs unauthorized company 0076 (N-11c); schema-free GRNI covered by existing tests |
| T-PUR-002 | BLOCKED-PARTIAL | V3PurchaseReturnLineageResidualTests 9/9; engines already covered |
| T-SAL-001 | BLOCKED | depends on PUR-001 (0076, N-11) and CDF-005 integration |
| T-SAL-002 | BLOCKED-PARTIAL | SalesReturnEligibility tests (Lw22 23/23, dd32e26be) |
| T-SAL-003 | BLOCKED-PARTIAL | examined: SalesFoundationUnitTests + SalesProductionGateTests pin composition; no gap |
| T-SAL-004 | BLOCKED | no sales tracked-line contract (N-11a) |
| T-AR-001, 003 | BLOCKED-PARTIAL | examined: AuthorizedAllocationService/AllocationSourceScope/StatementBuilder tests cover; wrapper edits Cloud |
| T-AR-002 | BLOCKED-PARTIAL | V3AllocationPostingCoordinatorResidualTests (coordinator filter 11/11); production coordinator Cloud |
| T-AR-004 | BLOCKED-PARTIAL | open-items export tests 10/10 (c7b467cc3) |
| T-AR-005, T-AR-007 | BLOCKED | N-13: no approved DP-07/Q-ACC-009 rule or mapping source |
| T-AR-006 | BLOCKED-PARTIAL | examined: FxSettlementGate/planner tests cover inert interface; settlement persistence needs 0082/mapping |
| T-FX-001 | BLOCKED-PARTIAL | examined: no gap; persistence unauthorized |
| T-FX-002 | BLOCKED-PARTIAL | planner tests 17/17 (aaf1e1a66) |
| T-CASH-002 | BLOCKED | PA1/4/8 exact-SQL approvals absent (N-11b) |
| T-CASH-003 | BLOCKED | N-13: AR-003 + link schema |
| T-CASH-004, 005 | BLOCKED-PARTIAL | ChequeStateMachineTests exist; ChequePolicyGate.ActivationAuthorized=false (R-01) |
| T-CASH-006 | BLOCKED-PARTIAL | V3BankReopenWorkflowResidualTests 7/7; close storage needs exact schema |
| T-MIG-001, 002, 006, 007, 008 | BLOCKED-PARTIAL | examined: stage/analysis/encryption/trial counter tests cover schema-free surface; persistence needs 0084/0051 |
| T-MIG-003, 004 | BLOCKED-PARTIAL | V3MigrationReconciliationResidualTests 6/6; persistence gated |
| T-MIG-005 | BLOCKED | no reference-history contract/SQL (N-12) |
| T-MIG-009 | BLOCKED | revision-3 stage contract absent (N-12) |
| T-ADM-004, 006 | BLOCKED-PARTIAL | Lw15 conformance 12/12, no delta; ADM-006 needs WIN-002 |
| T-ADM-005 | BLOCKED-PARTIAL | existing diagnostics tests cover migration-free surface; S2/S8 needs Cloud paths + Q-ADM-006/007 (N-13) |
| T-RPT-001, 007 | BLOCKED | 001 needs AR-004/SAL-001 source; 007 needs D-634 gate |
| T-RPT-002 | BLOCKED-PARTIAL | V3OperationalReportDefinitionsTests 7/7; no contract for more definitions |
| T-RPT-005, 006 | BLOCKED-PARTIAL | design engine refuses mixed currency (existing tests); persistence 0078 unauthorized |
| T-PRT-001 | BLOCKED-PARTIAL | V3PrintLabelResolverFailClosedTests 9/9; Cloud wiring/P20 review |
| T-PRT-002 | BLOCKED-PARTIAL | I02 slice delivered; review fix: SweepAsync null element reported Failed (RecurringSchedulerTests 17/17); starvation = caller re-offers Deferred per approved contract, no durable cursor (Cloud lease/table); remainder Cloud |
| T-PRT-003 | BLOCKED-PARTIAL | V3PrintDictionaryCoverageTests 12/12; Lw26 print-library/report-designs pages and tests already pass in the full web run; no further feature-local contract in repo; Cloud preview/permission registration pending |
| T-QA-001, 002, 003 | BLOCKED | N-13 |
| T-QA-005, 006 | BLOCKED | N-10 |
| T-QA-007 | BLOCKED-PARTIAL | I05 drafts exist; independent signoff external |
| T-QA-008 | BLOCKED-PARTIAL | evidence kept current per commit; canonical traceability doc is Cloud-owned |
| T-IDN-004 | BLOCKED-PARTIAL | KeyRetireAndRestoreApprovalTests cover claim-once/payload binding/stale; no gap |
| T-SEC-005 | BLOCKED-PARTIAL | encryption tests mutation-grade; no gap; security signoff external |
| T-UPD-003 | BLOCKED | needs UPD-002 contract (N-9) |
| T-LNX-001 | BLOCKED-PARTIAL | I01 slice delivered; native host evidence external (N-5) |
| T-LNX-002 | BLOCKED-PARTIAL | `server_tokens off` + V3LinuxTlsEdgeNegativeTests (Lw20 38/38); real TLS external |
| T-LNX-003 | BLOCKED-PARTIAL | every local child done (secret-scan fixtures, backslash refusal, manifest tests, runbook, smoke hardening + ~30 negative checks). test-linux-package.sh owner-run passed=44 failed=0. V3-health-smoke-test.sh owner-run passed=39 failed=0 (stub only); N-8 closed. Only dependency left: native Linux host validation (N-5). Earlier 11-check suite owner-observed 11/0 (stub only). No runnable child remains. |
| T-LNX-004 | BLOCKED-PARTIAL | V3LinuxBackupUnitsPinTests 7/7; real backup/restore external |
| T-LNX-005 | BLOCKED | needs update contract (N-9) |
| T-UI-002, 003, 004, 006 | BLOCKED-PARTIAL | I04 slice delivered; EntityFilter now bounded (50 options/50 selections, client-side; Cloud to confirm number; no-message UX needs a Cloud-registered key); full web run 3020 passed / 3 failed (3 failures, baseline comparison pending, so NOT yet shown to be pre-existing: messages.test lwb1.* keys incl. 5 lwb1.entity.*, errorCodes x2: Cloud catalog/error-code registration), api-client 118/118, ui 445/445; entity lookup adapters and catalog registration are Cloud (N-4) |
| T-UI-005 | BLOCKED | N-13 |
| T-WIN-001 | BLOCKED (external, Cloud-reserved) | no local work permitted |

## Notes
Sweep sources and per-area findings are recorded in the commit history and NEEDS.md (N-1..N-13). No NOT-STARTED or IN-PROGRESS rows remain (T-LNX-003 reclassified after the review-fix pass: all local work done, owner run pending). Whole assignment is NOT complete: BLOCKED-PARTIAL/BLOCKED parents await NEEDS N-1..N-13.
