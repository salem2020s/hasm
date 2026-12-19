# MASTER-05 PART A: rejected or redirected candidates (2026-12-16)

Head checked: `origin/feature/batch-1-2-cloud` @ `3318aadd2`. R = rejected for Local; X = redirected (Cloud action, MASTER-04 or Part B); P = partly kept (see PART-A.md). The blocker column cites the register row, decision id or file evidence. Nothing here is an owner decision.

| # | Candidate | Verdict | Blocker and evidence |
|---|---|---|---|
| 1 | P-M4-4 as written in MASTER-04 analysis (new `RecurringSchedulerTick.cs`) | P | STALE: `Recurring/Scheduler/RecurringScheduler.cs` already has `TickAsync` (paused skip, deferral order); the hosted service is "Cloud B-5" (`docs/evidence/lw-batch1/CLOUD-DEPENDENCIES-CONSOLIDATED.md`). Kept as A2 (requeue, lease, driver). D-663 (`docs/DECISIONS.md` l.654) answers N-321-1/2 and AR-34 |
| 2 | Report catalogue families receivables-ageing and payables-ageing | X | `export_permission_unknown` in the catalogue lint (`docs/evidence/m3-wiring/WIRING-NOTES.md` section 1). Needs a lead-decided permission code (precedent D-638) in `PermissionCatalog.cs` (Cloud/protected). A Cloud action that unlocks Part B screens |
| 3 | Cheque-register family | X | same: cheque export code missing; route exports with the view code plus the shared export gate |
| 4 | Aggregation trial-balance family | X | `view_permission_unknown` and `export_permission_unknown`; DP-01/D-638 line "aggregation and LW-M14 codes" resolved as catalogue-only by D-638 but the aggregation codes are not in the catalogue (`git grep aggregation` in `PermissionCatalog.cs`: none) |
| 5 | Receivables/payables statement and open-items families | R | statement answers 501 until a source is registered (Q-PT-4, T-AR-003); open items have no listable route; D-214 type registration |
| 6 | Print preview endpoint (B-3) | X | contract decision needed (who may preview, dictionary, sample data, rate limits, permission): WIRING-NOTES section 4; T-PRT-003 |
| 7 | N-1 caller of `ToAlertSnapshot` | R | the caller must live in `Licensing/**` (pinned scans `LicenceCountedActionGateTests`, `EntitlementVerifierTests`), D-569 licensing blocker, Opus security review |
| 8 | Cheque print source finality (`IsFinal`) | R | lead decision plus Opus label-rule review (Q-PRT-005); WIRING-NOTES section 3 |
| 9 | Production `IGrniLedgerReadSession` wiring and GRNI composition | P | the session class is kept as S-2; registration, GRNI account identity and N-22 (meaning of "pending entries") are Cloud (`docs/evidence/lb-next/NEEDS.md` N-22, N-23; M2-PUR-05 BLOCKED) |
| 10 | R-M2-01 payload source and scheduled-draft actor | R | Cloud decision (payload shape, numbering rule, stable actor, review L-03) |
| 11 | R-M2-02 wiring calls (Program.cs, DI, endpoint matrix) | R | Cloud-owned wiring; endpoint-matrix tests are pins |
| 12 | R-M2-03 registry expected counts | R | `.github/workflows/backend.yml` is protected (DP-02 bookkeeping by Cloud only) |
| 13 | 4.0 V-7 remainder (T-QA-005) and cascading menu scenarios (21.9) | X | taken by MASTER-04 P-M4-3 (`docs/evidence/lb-master-04-analysis/ANALYSIS.md` 3.3); G-8 is frontend |
| 14 | 3.12 attachments (T-ACC-010) | R | key-rotation drill already exists (`AttachmentTests`, `docs/PHASE-3.12.md` lines 28 and 37); remaining = 0072 activation instruction and purge enablement (D-600 retention basis, Q-SEC-003) |
| 15 | 4.6 S2 residue and SMTP/bundle wiring | R | S2 edits existing `Hasm.Api` logging files under a pin (`LogRedactorTests.Only_the_adopting_sinks_use_the_redactor_S2_S5`) and needs 4.5 service paths (TR-4.6-BUNDLE-*, `docs/PHASE-4.6*.md`); the alert poller part is kept as S-3 |
| 16 | Real race probes for cheque and allocation ROUTES | R | routes are mapped but CLOSED: `Program.cs` lines 63-67 and 160-215 (`cheque_writes_not_enabled`, `allocation_writes_not_enabled`, approval authority denies everyone); route-level races are meaningless until D-214 gates open. Service-level concurrency already exists (`ChequeRegisterTests` 7 markers, `AllocationRecordTests` 14). Retry/race coverage at gate-open composition is A1 item 3 |
| 17 | Bulk "mutation-survivor fixes" | P | only scattered historical survivors found (PR-636 L-1, PR-471 M3/M11 old, PR-668 M3/M6 old); the recent Local deliveries had all probes killed (M3 review: 6 of 6). Kept as S-1 only for findings named in review records |
| 18 | T-AR-004 payables views | R | no payables permission code exists (`grep payables PermissionCatalog.cs`: none); receivables ageing/statement/open-items routes are already wired (`ReceivablesReadEndpoints.cs`, `ReceivablesStatementEndpoints.cs`, `OpenItemsExportEndpoints.cs`) |
| 19 | T-ADM-004 LW-M15 API/CLI reference | R | delivered (`docs/api-reference/**`, `docs/admin-guide/cli-reference.md`, lw-m15 COVERAGE 397/488, R-3 39/39) |
| 20 | T-CDF-005 / 3.13 remaining sub-slices, S4d3-5k, V-12, effects registration | R | OQ-A, D-471, D-529, 5k prerequisites, D-214; rows 19-28 of the 28 not determinable (`CDF-ENUMERATION.md`); Cloud Opus accounting |
| 21 | T-INV-002 3.8C S6 returns of tracked goods | R | BLOCKED on commercial-return slice (OQ-5; `docs/PHASE-3.8C-IMPLEMENTATION-PLAN.md` l.51, l.184); only `TrackedReturnRule.cs` exists |
| 22 | LW-M22 M-A/M-B, LW-M23 M-B/M-F, LW-M24 | R | D-3 receivable control mapping (DP-04 OQ-1, DP-07), T-TAX-001, cheque-to-invoice link storage needs a migration, 3.27 stage persistence 0083+ unauthorized (`CLOUD-DEPENDENCIES-CONSOLIDATED.md` C-2, C-5, D-1..D-3) |
| 23 | T-MIG-002..008 (M4b..M10) | R | company 0083+ and system 0049 unauthorized; OWNER-DECISIONS rank 2 and 5 |
| 24 | T-IDN-004 S8 approvals, T-IDN-001 | R | 4.1 security, `ApprovalRouting.AdminCommands` classification is Cloud/Opus, protected diff PC-1 |
| 25 | Licensing 4.2 (T-LIC-*) | R | D-569 blocker, system migrations, hosting and key custody (owner) |
| 26 | T-LNX-003 health/readiness endpoints | R | route and `Program.cs` are Cloud; health endpoints exist (`HealthEndpointTests.cs`, `V3-health-smoke.sh` targets them); A3 validates, does not add routes |
| 27 | Screen B bank workbench non-visual adapters | X | frontend (Part B or MASTER-04 stretch F-06) |
| 28 | Real `IAllocationApprovalAuthority` (B-3), credit-limit check registration (B-4), allocation posting coordinator registration | R | accounting approval and journal mapping undecided (D-3), D-214 gate, Cloud wiring |
| 29 | T-UPD-002 update apply integration | R | apply ports come from 4.5 (installer, Part B/Windows); `UpdateApplyReadiness` already delivered |
| 30 | T-INV-010 cost-of-sales statement | R | needs posted COGS (D-214, T-ACC-002); derivation `Inventory/CostOfSales/CostOfSalesDerivation.cs` exists, the statement route answers 501 |
| 31 | T-RPT-006 designer routes (remove 501) | R | `IReportDesignStore`/`IReportDesignAudit` registrations are Cloud (B-9), audit event ids 1114..1117 unallocated (N-14, N-24); catalogue codes per D-663 are Cloud |
| 32 | T-SEC-005 "CT-4 residual hardening V-55, V-58, V-19, launcher lows" | R | not determinable from the repository today (inventory row cites PROGRESS-AUDIT B-42 only); NOT VERIFIED whether still open; add to S-1 only if a review row is named |
| 33 | A1 gaps G-3, G-4, G-5, G-6, G-7 | R | G-3 needs a fault-injection seam (product), G-4 is an open policy, G-5 needs a COGS read model (N-2), G-6 production writer refused by design, G-7 no key-based replay in `ReconciliationSessionManager` (product gap): listed as findings for Cloud |
| 34 | T-QA-009/010, T-QA-011, T-WIN-009, T-LNX-006 as "validated" | R | owner acts (final acceptance, owner VM, human sign-offs); A3 produces WSL evidence only and never claims them |
| 35 | Hasm.Admin / hosting wiring of the recurring worker | R | "hosted service is Cloud's" (B-5) |
| 36 | New documentation sets (user guide, runbooks beyond Linux) | R | no demonstrated need beyond T-QA-007 (dependency-blocked, human review); padding rejected |
