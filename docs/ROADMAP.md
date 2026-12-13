# HASM — Release 1 implementation roadmap (authoritative phase sequence)

Status of this file: authoritative, dependency-ordered plan for all remaining approved Release 1 work, rebuilt by the roadmap audit (see `docs/RELEASE1-TRACEABILITY.md`, `docs/RELEASE1-DEPENDENCIES.md`, `docs/RELEASE1-ACCEPTANCE.md`). It adds phases and statuses; it does not change the approved SRS, ARCHITECTURE or DECISIONS, and it introduces no requirement outside them. Phases not listed under "Delivered" are **not implemented**.

Status words: *merged* = on `main` with CI green on the pull request head (checked against GitHub); *built* = on a branch only; *planned* = nothing exists. "Accepted" (final release acceptance) is reserved for Phase 5.3; "Verified but not activated" below means merged under the merge gates but unreachable in production.

**Progress reading 2026-12-13 refresh (main `152851e2`, Batch D PR #796 merged; per-phase table, source-code corrections, diff and forecasts in [ROADMAP-RECONCILIATION-2026-12-13.md](ROADMAP-RECONCILIATION-2026-12-13.md) section 16; earlier readings kept as history):** slice basis over 29 incomplete coding phases (estimates, equal weights, T = 328: 165 merged, 1 implemented unmerged (3.12 Q3=B branch), 162 remaining): implementation about 50.6 percent, integration about 50.3 percent, activation about 7.6 percent (aggregation endpoint reachable), release readiness 0 of 7 gates. Phases by mechanical threshold: complete 24, nearly complete (>= 80 percent) 1 (4.3), partial 27, unstarted 3 (3.25, 4.7, 5.3). Remaining coding about 405 / 745 / 1,685 agent-hours (optimistic / realistic / conservative; plus or minus 50 percent). Most merged-since-12-11 engines are code-complete but UNWIRED (no HTTP surface, no activation); LW-M6 (active, nothing delivered) and LW-M4 (not on origin) are not counted. 

**Progress reading 2026-12-13 late (main `1ecefbaa`; per-phase table, method and forecasts in [ROADMAP-RECONCILIATION-2026-12-13.md](ROADMAP-RECONCILIATION-2026-12-13.md) sections 12-15; supersedes the 2026-12-13 early reading below, older readings kept as history):** slice basis over 29 incomplete coding phases (estimates, equal weights, T = 325: 152 merged, 9 implemented unmerged in Batch D PR #796 or on a branch, 164 remaining): implementation about 49.5 percent, integration about 46.8 percent, activation about 7.4 percent, release readiness 0 of 7 gates. Phases by mechanical threshold: complete 24, nearly complete (implementation >= 80 percent) 1 (4.3), partial 27, unstarted 3 (3.25, 4.7, 5.3). Remaining coding about 410 / 754 / 1,706 agent-hours (optimistic / realistic / conservative; plus or minus 50 percent). Code-complete but awaiting CI/merge/activation (PR #796, LW-M4 locally, Local SDK broker and multi-agent launcher) is distinguished from genuinely unimplemented slices in the reconciliation section 12.1. 

**Progress reading 2026-12-13 (main `65bcf3e6`; full detail in [ROADMAP-RECONCILIATION-2026-12-13.md](ROADMAP-RECONCILIATION-2026-12-13.md); the 2026-12-04 and 2026-12-11 readings below and in `PROGRESS-REPORT-2026-12-11.md` are kept as history):** four separate slice-level metrics over the 29 incomplete coding phases (estimates, equal slice weights, T = 325 slices: 149 merged, 11 implemented in open PRs #791-#794, 165 remaining): implementation about 49 percent, integration (merged) about 46 percent, activation about 7 percent, release readiness 0 of 7 gates. Phase-level "24 of 55 fully activated" is NOT a coding-progress measure. Remaining coding about 410 / 760 / 1700 agent-hours (optimistic / realistic / conservative; basis and limits in the reconciliation section 10). Phase classes (M1): F 24, P 10, MI 18, RU 0, B 0, U 3. Phase 3.26 moved to merged-inert (migration 0075 on main via PR #787); migrations 0072-0075 are on main, activation not authorized.

**Reconciled status (2026-12-04):** the status shown after each phase title in "Remaining phases" below is the evidence-based reconciliation of 2026-12-04 against `main` `631ddc60` and GitHub, using exactly one of: Not started, In progress, Implemented but not independently verified, Verified but not activated, Activated (reachable in the production composition; nothing is released), Accepted (Phase 5.3 only), Blocked (open owner decision). Evidence, sub-slices, critical path and activation gates: [ROADMAP-RECONCILIATION-2026-12-04.md](ROADMAP-RECONCILIATION-2026-12-04.md); forecast: [RELEASE-FORECAST-2026-12-04.md](RELEASE-FORECAST-2026-12-04.md). The "Delivered" table below is the historical record of 2026-11-17 and is not complete after Phase 3.9A.

## Delivered (merged to main; reconciled against GitHub on 2026-11-17)
| Phase | Content | PR / merge commit |
|---|---|---|
| 2.1-2.3C | System database, provisioning, identity, RBAC, security hardening, cryptographic audit | #4-#9 |
| 3.1A-1, 3.1A-2 | Company runtime foundation; company profile, settings, currencies; first frontend | #10 (runtime), #11 (`31a2b9c`) |
| UI-1 | Visual design and UX foundation | #12 (`8fbd161`) |
| 3.1B | Branch management | #13 (`20e3e30`) |
| 3.1C | Warehouse management | #14 (`9f3cf69`) |
| 3.1D | Fiscal years and periods | #15 (`83e8113`) |
| 3.2A | Chart of accounts foundation | #16 (`f145f00`) |
| 3.2A-2 | Business-type chart templates (Service 54, Retail 66, Wholesale 64 accounts) | #20 (`2d50ada`) |
| 3.2B | General ledger and journal posting | #17 (`d2d2a11`) |
| 3.2C | General ledger completion (cost-center policy, approval policies, year-end close) | #18 (`b23013d`) |
| 3.2D / 3.2A-3 | Import framework and chart Excel import | #19 (`c34f99c`) |
| 3.3 | Excel/PDF export, financial statements, ledger and trial balance completion | #21 (`85035d1`) |
| 3.4 / 3.4B | Inventory master data and tabs standard; inventory master-data import | #24 (`d4038ed`), #25 (`5f194d6`) |
| 3.5 | Stock movement documents up to approval (non-posting) | #26 (`4ffc4ec`) |
| 3.6 | Inventory costing engine foundation (wired to documents by Phase 3.7B) | #27 (`2d2f187`, head `e212a49`, 861 PostgreSQL tests) |
| 3.7A-3.7D | Inventory accounting configuration, atomic posting, reversal/close protection, shared posting UI | #31, #33, #35, #37 |
| 3.8A | Stock balances and item ledger | #40 (9c43fc9) |
| 3.8B | Stocktakes, adjustments, negative-stock exception and settlement | #42 (84dbb4e), #43 (981e991), #45 (4b79030) |
| 3.9A | Shared party identity, local records, central approval, outbox and reconciliation | #46 (bd56a25; reviewed head 6f57651) |
| 4.0 | Verification infrastructure; full-stack E2E and desktop smoke coverage remain open | #32 (7e05052) |
| policy docs | GitHub persistence/PR/CI-repair policies; autonomous tracker | #22, #23, #28 |

All phases through 3.8B and Phase 3.9A listed above are merged. PR #46 passed all ten manifest-required checks on exact head 6f57651 and was independently reviewed before merge. Phase 3.8C starts with its independently reviewed design proposal (OD-11 was decided by the owner on 2026-11-21, D-219); Phase 3.8D is the next dependency-ready inventory phase. The four Medium party-registry follow-ups are scheduled before 3.9B. No Release 1 completion or production-readiness claim is made.

## Remaining phases (summary)
Execution order is in `docs/RELEASE1-DEPENDENCIES.md`. Risk is the accounting and security risk of the phase.

| Phase | Title | Risk | Prerequisites | Migration implications |
|---|---|---|---|---|
| 3.7A | Inventory accounting configuration (first slice of 3.7) — **MERGED; Activated (PR #31, merge commit 1b27ad2; company 0015, system 0017)** | High | 3.6 | company 0015, system 0017 |
| 3.7B | Atomic inventory posting (core) — **MERGED; Activated (PR #33, merge commit 5e4d627)** | Critical | 3.7A | company (posting links, state, receipt cost input), system (post permission) |
| 3.7C | Reversal, cancellation and period-close protection — **MERGED; Activated (PR #35, merge commit 484b4be)** | Critical | 3.7B | company (if state transitions need columns) |
| 3.7D | Posting UI and capabilities — **MERGED; Activated (PR #37, merge commit ab60b55)** | Medium | 3.7C | none |
| 3.8A | Stock balances and item ledger — **MERGED; Activated (PR #40, merge commit 9c43fc9)** | High | 3.7D, 4.0 | none or read models only |
| 3.8B | Stocktaking, adjustments and the negative-stock exception — **MERGED; Activated: 3.8B-1 stocktaking (PR #42, 84dbb4e), 3.8B-2 adjustments (PR #43, 981e991), 3.8B-3 negative-stock exception (PR #45, 4b79030)** | Critical | 3.8A | company, system |
| 3.8C | Lots, serial numbers, expiry and reservations — **In progress (source-verified 2026-12-13 at 152851e2: S1a, S1b (0054), S2.0, S2a/S2b (0056/0057), S2c-S2e, S3a, S4a (0063), S3b (0059), S4b (0061) and S5 (trace reads, settings, shared screens) are merged; tracked posting stays behind the per-company gate, default OFF, activated only by the offline Hasm.Admin tool; S3b expiry correction and S4b reassignment have no route yet; open: S3c disposal exit (OQ-1), S6 returns (OQ-5), reservations R (D-257); the implementation plan docs/PHASE-3.8C-IMPLEMENTATION-PLAN.md is historical; design PR #197; CQ-1..17 decided D-256)** | High | 3.8A | company |
| 3.8D | Back-dated movements, impact preview, recalculation, method change and revaluation — **In progress (PR #48 company 0036, executor E1/E1b PRs #219/#221, T2 A1-A3 PRs #233/#236/#238; replay, revaluation and conversion closed by code gates; source-verified 2026-12-13: E1, E1b, E2a, E2b, E2c and E3 (internal CompensationPlanExecutor, unregistered, no endpoint) are merged but unwired; CompensationJournalWriter (CI), close-probe extension (P), E4/E5 wiring, revaluation Q3 and conversion Q4 are not built)** | Critical | 3.7C, 3.8A | company |
| 3.8E | Inventory reports and cost-of-sales statement — **In progress (PRs #356, #368, #384: movement report RR-1; valuation and cost-of-sales statement open)** | Medium | 3.8A, 3.8D | none |
| 3.9A | Party registry (shared identity and company-local record) — **MERGED; Activated (PR #46, merge commit bd56a25; exact head 6f57651, all ten required checks green, independent review recorded; follow-ups PR #53)** | Critical | 3.7D | system, company |
| 3.9B | Customers and suppliers (company-local accounts) — **MERGED; Activated (PR #56; company 0023, system 0025)** | Medium | 3.9A | company, system |
| 3.9C | Party import adapter and reusable mapping templates — **MERGED; Activated (PRs #63, #64; company 0025)** | Medium | 3.9B | company |
| 3.10 | Tax engine — **MERGED; Activated (PR #54; company 0022, system 0024; document tax wiring is 3.13 S4d-7)** | Critical | 3.2B | company, system |
| 3.11 | Pricing and discount engine — **MERGED; Activated (PRs #58, #65, #68, #69, #75 and follow-ups; company 0026, 0027; margin control moved to 3.13 S5b, D-207)** | High | 3.4, 3.9B | company, system |
| 3.12 | Attachments and key management — **In progress (PRs #57, #66 and Phase R #131, #139; purge disabled; quota and malware slice D-223 open; 2026-12-11: 0072 rev8 (quota/scan) pending owner SQL authorization, independently approved, branch only; 2026-12-13: 0072 rev8 AUTHORIZED by the owner (D-586), Q3 = B code is merged on main (attachment_quarantined for unscanned legacy files, verified 2026-12-13), activation not authorized)** | High | 3.2A | company |
| 3.13 | Commercial document framework — **In progress (55 code PRs; 40 sub-slices merged but not activated, 1 activated (PR #200 duplicate-policy rule, also for journal policies), S4d-6d merged as PR #471 on 2026-12-04, 11 not started, S4d3-5k blocked on OQ-A (owner 2026-12-07 D-471: no advance authorization, request when 5k is ready; ODP-10 D-529: build and review the guard replacement, do not merge until all prerequisites and the exact owner authorization are met); P1-1..P1-3 answered 2026-12-07 (P1-1R reconciliation CONFIRMED 2026-12-09 by ODP-02 D-527: revenue at transfer of control, the 5i revenue-date design may proceed, cross-period cases stay Pending; 5j re-creation code and S4d-5b design unblocked, rounding reconciliation required before Release 1 acceptance V-12); production registers only purchase_order with no effect; 2026-12-11: Notification Center S1-S3 backend (D-576) merged inert in PR #749, not activated; the Notification Center shell UI (NotificationCenter.tsx, inbox API, E2E-015) exists on main, verified 2026-12-13)** | Critical | 3.7C, 3.9B, 3.10, 3.11 | company |
| 3.14 | Cash and bank accounts, vouchers and transfers — **In progress (accounts PR #206 and presets PR #229 activated; draft vouchers PR #247, transfers PR #250 and screens PR #252 verified but not activated, codes in no preset; posting closed by D-214; 2026-12-11: PA-2 (PR #732), PA-5 (PR #736) and PA-7 cash-approver preset (system 0046, PR #745) merged inert; D-214 still closed)** | High | 3.13 | company, system |
| 3.15 | Purchasing — **In progress (PRs #301 company 0046, #314: verified but not activated, purchasing codes in no preset; S3-S12 not started; 2026-12-11: S5 receipt valuation (company 0067, PR #745) merged inert; S6-S10 pure components merged inert, unwired, no migration, in PR #750 on 2026-12-12; S11 UI, S12, S6 register and activation open; 2026-12-13: owner answered Q-S6-1..7, Q-NEW-A/B and V-17 (D-601 to D-608); a NEW S6 design revision with its exact SQL hash is required, rev5 draft not authorized)** | Critical | 3.13, 3.14 | company, system |
| 3.16 | Sales — **In progress (2026-12-11: S1 sales foundation company 0068 and sales service code merged inert in PR #745; no sales type registered, permissions in no preset; remaining slices open)** | Critical | 3.13, 3.14, 3.11 | company, system |
| 3.17 | Receivables and payables — **In progress (2026-12-11: R1/R2 open items, ageing, party statement and R3 allocation records company 0069/0070 merged inert in PR #745; no posting; remaining slices open)** | Critical | 3.15, 3.16 | company |
| 3.18 | Foreign-exchange differences — **In progress (2026-12-11: pure FX arithmetic and central rate validator merged inert in PR #740; posting, revaluation and accounting policy open, Q-FX decisions)** | Critical | 3.17 | company |
| 3.19 | Cheques — **In progress (2026-12-11: cheque state machine PR #740 and cheque register company 0071 PR #745 merged inert; no entries, policy cannot be enabled, R-01/D-550 evidence pending)** | Critical | 3.14, 3.17 | company, system |
| 3.20 | Bank reconciliation — **In progress (2026-12-11: pure matching logic merged inert in PR #740; bank reconciliation 0074 rev5 pending owner SQL authorization; 2026-12-13: 0074 rev5 AUTHORIZED by the owner (D-587) with the five B.8 activation conditions; activation not authorized)** | High | 3.14, 3.17, 3.19, 3.9C | company |
| 3.21 | Recurring documents and scheduler — **In progress (2026-12-11: pure recurring logic merged inert in PR #740; run ledger 0073 authorized but cannot integrate before 0072; 2026-12-13: 0072 authorized (D-586), integration 0072 -> 0073 -> 0074 -> 0075 unblocked subject to the C-1 protected step)** | High | 3.15, 3.16, 3.17 | company |
| 3.22 | Inter-branch settlements — **In progress (2026-12-11: pure inter-branch settlement logic merged inert in PR #740; posting and mapping open)** | High | 3.17 | company |
| 3.23 | Operational reports — **In progress (2026-12-11: branch, cost-centre and tax report engines merged inert in PR #740; remaining reports follow 3.17)** | Medium | 3.17, 3.14, 3.8E | none |
| 3.24 | Multi-company aggregation reports — **In progress (2026-12-11: same-currency aggregation engine merged inert in PR #740; mixed-currency refused fail-closed)** | High | 3.18, 3.23 | none |
| 3.25 | Visual report designer — **Not started** | High | 3.23 | company |
| 3.26 | Document and print designer — **Not started on main (2026-12-11: print template versions 0075 draft reviewed on branch, authorized but cannot integrate before 0072/0074; 2026-12-13: 0072 and 0074 authorized (D-586, D-587), 0075 integrates after them)** | Medium | 3.15, 3.16, 3.12 | company |
| 3.27 | Opening balances and legacy migration — **In progress, M1 merged inert (2026-12-11: owner decisions D-578 recorded; data migration M1 and duty profiles merged in PR #749, inert, no financial writing slice; opening-balance SQL not authorized; accounting items PENDING-EVIDENCE)** | Critical | 3.17, 3.8B, 3.9C | company |
| 4.0 | Verification infrastructure — **In progress (PR #32; e2e-fullstack (E2E-001..016), ui-geometry and desktop-build are required checks in .github/required-checks.json, verified 2026-12-13; ruleset ProtectMain since 2026-11-16; V-7 preferences and assistance-guide scenarios open)** | Medium | 3.7A | none |
| 4.1 | Identity completion — **In progress (S0-S3b merged: PRs #72, #133, #157, #166, #172, #181, #185, identity integrity #227-#239; S4-S8 not started; 2026-12-11: S5/S6 security notice and emergency flag (system 0047/0048) and S7 DR-token verifier merged inert in PR #745/#746; 2026-12-13: S5 mark-read approved in principle, exact GRANT separate (D-597))** | High | 3.7D | system |
| 4.2 | Licensing and Trial — **In progress (2026-12-11: inert licence verifier, identity and central-service code merged in PR #746, service outside the solution and not wired; licence state service L4a merged inert in PR #749; ACTIVATION BLOCKED by D-569 until all High/Medium findings are resolved and an independent exact-head security re-review exists; 2026-12-13: L4a over-limit = option A (D-595) for L4b; activation still blocked)** | Critical | 3.17 | system |
| 4.3 | Backup and restore — **In progress (slices 1-6 and 8a-8d1 merged; slice 7 cutover not built; owner items 4.3-ACT and CUTOVER-ACT open)** | Critical | 3.12, 3.9A | none |
| 4.4 | Signed manual updates — **In progress (2026-12-11: update preflight and live-facts reader merged inert in PR #740; plan PR #152; signing and install steps not started)** | High | 4.3 | none |
| 4.5 | Installer and deployment models — **In progress (early-preview items E1 PR #272 and E3 PR #372, unsigned internal package; source-verified 2026-12-13: E2 Windows Service host (WindowsServiceHost, inert outside the Service Control Manager) and the E4 layout-check logic are also merged; E5-E11 not started)** | High | 4.1, 4.4 | none |
| 4.6 | Diagnostics, operations and audit retention — **In progress (2026-12-11: log redaction S1 and audit export S3 merged inert in PR #746; S4 audit retention report and copy (Hasm.Admin) also merged, verified 2026-12-13; S2 and S8 open)** | Medium | 4.5 | none |
| 4.7 | Desktop offline drafts — **Not started** | Medium | 3.17 | none |
| 4.8 | Localization and UX completion — **In progress (UI specification v1.0 slices, Revision 4 R4-1..R4-7d, Revision 5 R5-1a..2b and B1-B2, workspace W1-W4 merged)** | Low | 3.26 | none |
| 5.1 | Performance and load validation — **In progress (source-verified 2026-12-13: harness stage 1 PR #154, perf command with one baseline on a development machine, and the stage 2 soak harness are merged; the 60-minute run and reference-environment results are NOT VERIFIED)** | Medium | 4.8, 3.7A, 3.7B, 3.7C, 3.7D, 3.8A, 3.8B, 3.8C, 3.8D, 3.8E, 3.9A, 3.9B, 3.9C, 3.10, 3.11, 3.12, 3.13, 3.14, 3.15, 3.16, 3.17, 3.18, 3.19, 3.20, 3.21, 3.22, 3.23, 3.24, 3.25, 3.26, 3.27, 4.0, 4.1, 4.2, 4.3, 4.4, 4.5, 4.6, 4.7 | none |
| 5.2 | Security review and hardening — **In progress (2026-12-11: audit findings SA-01/02/03 and SA-06..SA-12 hardening merged in PR #746, SA-08 CSP is an HTTP header via preview and a hosting sidecar file (verified 2026-12-13); independent security review, SA-04 and SA-05 (protected workflow diffs) open; 2026-12-13: 5.2 M-1 = B, M-2 = A, M-3 = B, L-2 decided (D-596))** | High | 4.6, 3.7A, 3.7B, 3.7C, 3.7D, 3.8A, 3.8B, 3.8C, 3.8D, 3.8E, 3.9A, 3.9B, 3.9C, 3.10, 3.11, 3.12, 3.13, 3.14, 3.15, 3.16, 3.17, 3.18, 3.19, 3.20, 3.21, 3.22, 3.23, 3.24, 3.25, 3.26, 3.27, 4.0, 4.1, 4.2, 4.3, 4.4, 4.5, 4.7, 4.8 | none |
| 5.3 | Final validation and Release 1 acceptance — **Not started** | Critical | 5.1, 5.2, 3.7A, 3.7B, 3.7C, 3.7D, 3.8A, 3.8B, 3.8C, 3.8D, 3.8E, 3.9A, 3.9B, 3.9C, 3.10, 3.11, 3.12, 3.13, 3.14, 3.15, 3.16, 3.17, 3.18, 3.19, 3.20, 3.21, 3.22, 3.23, 3.24, 3.25, 3.26, 3.27, 4.0, 4.1, 4.2, 4.3, 4.4, 4.5, 4.6, 4.7, 4.8 | none |

## Definition of Done (applies to every phase)
1. Scope exactly as listed; nothing outside the approved SRS; OPEN decisions (OD-n) that block it decided or explicitly deferred before the slice that needs them.
2. One shared React frontend delivered to Web and Tauri (no platform gap); Arabic RTL and English LTR; tabs standard where applicable.
3. Server-side authorization, company/branch/warehouse scoping, audit, optimistic concurrency, validation; no frontend-only security.
4. Migrations: fresh creation and upgrade tested; opaque physical names; append-only/immutability where the data is historical; nothing destructive on non-test databases; destructive tests only on the disposable cluster.
5. Automated tests for the acceptance criteria (accounting and inventory invariants, concurrency, authorization, idempotency); CI expected test counts updated, never reduced.
6. Frontend typecheck, production build and Tauri build check pass; documentation (phase document, roadmap, traceability) updated.
7. Pull request with exact-head CI green, adversarial self-review and independent review recorded, merge only under the master directive gates; checkpoint recorded.

## Phase definitions

### Phase 3.7A — Inventory accounting configuration (first slice of 3.7)
* **Exact approved scope:** SRS 7.5, 9.3, 17.4; ARCHITECTURE 7
* **Prerequisites:** 3.6
* **Deliverables:** Versioned immutable mapping of inventory accounts per item group and receipt/issue counter accounts; permissions; API; shared UI. Posts nothing.
* **Acceptance criteria:** Accounts validated against the chart (active, postable, asset, no foreign-currency-only); history immutable; unconfigured company cannot post later; unchanged save creates no version.
* **Mandatory tests:** PostgreSQL (7), web (6), unit fixtures; CI expected count updated.
* **Database migration implications:** company 0015, system 0017
* **Security and accounting risk:** High
* **Definition of Done:** the common Definition of Done above, plus the acceptance criteria and tests of this phase
* **Notes:** Historical checkpoint, superseded by the merged status above: BUILT; in review as PR #31 on branch feature/phase-3-7a-inventory-accounting. Evidence: CI on head 1df50aa passed (Backend 868 PostgreSQL tests all passed, Frontend, Desktop); two local full runs on the disposable cluster: the first had 2 failures (a test-order flaw in the new concurrent-save test, fixed, and one failure of JournalAccessTests.Every_journal_operation_is_a_separate_permission_and_posting_and_approval_are_never_implied that was NOT reproduced in 12 isolated runs, nor in the second full run (912 of 912 passed), nor in CI; cause still unknown and the test stays under observation, not declared fixed). Local total 912 = 868 counted by CI + 44 SafetyGateTests excluded by the registry. Independent review (separate agent) found no Blocker/High; Medium/Low findings fixed (group error row index, note-only change recorded, configure implies view); CI count now 869.

### Phase 3.7B — Atomic inventory posting (core)
* **Exact approved scope:** SRS 4.4, 7.4, 9.3, 9.6, 9.7, 17.4, 19.2, 19.5; ARCHITECTURE 5, 7, 8
* **Prerequisites:** 3.7A
* **Deliverables:** Posted state and link tables (posting record, cost operation, journal, explicit accounting state); authorized warehouse-scoped post permission and action; revalidation (items, units, active warehouses, open fiscal period, configured accounts); authorized per-line receipt cost input; costing through the costing service with key stock_document:<id>; balanced draft journal through the automatic journal path; one company transaction; idempotency; audit; API.
* **Acceptance criteria:** Quantity, cost and accounting state commit together or not at all; a document posts at most once under concurrent attempts; no quantity-only posting; no posting into Final Closed periods; journal total equals the cost operation total; nothing is hard-coded.
* **Mandatory tests:** PostgreSQL: atomicity with fault injection, concurrent double post, receipt/issue/transfer, FIFO and average, period gate, unconfigured accounts, permission and warehouse scope, audit, transaction vs recording date, fresh and upgrade migration; unit: allocation arithmetic.
* **Database migration implications:** company (posting links, state, receipt cost input), system (post permission)
* **Security and accounting risk:** Critical
* **Definition of Done:** the common Definition of Done above, plus the acceptance criteria and tests of this phase
* **Notes:** Terminology: the stock event may be 'posted' while the journal is still a pending draft; the document state names must not claim an accounting posting that has not happened (ARCHITECTURE 7).

### Phase 3.7C — Reversal, cancellation and period-close protection
* **Exact approved scope:** SRS 5.5, 9.6, 19.3; Scenario 21.4
* **Prerequisites:** 3.7B
* **Deliverables:** Reversal/cancellation of posted stock documents through reversal cost operations and reversing journals with reference chains; resolution of the accounting-pending state when the journal is approved, posted or rejected; real replacement of the inventory_valuation_differences close probe; period close refuses while pending states exist.
* **Acceptance criteria:** Posted documents are never edited; a reversal posts once; a period with pending inventory accounting cannot close; closing probe is real, not 'not applicable'.
* **Mandatory tests:** PostgreSQL: reversal idempotency and concurrency, pending-state transitions, close refusal, reversal in closed period refused, audit; scenario 21.4.
* **Database migration implications:** company (if state transitions need columns)
* **Security and accounting risk:** Critical
* **Definition of Done:** the common Definition of Done above, plus the acceptance criteria and tests of this phase

### Phase 3.7D — Posting UI and capabilities
* **Exact approved scope:** SRS 13.5; UI standard
* **Prerequisites:** 3.7C
* **Deliverables:** Shared Web/Tauri screens: post action, receipt cost input, accounting-state display, reversal, links to journal; tabs standard; Arabic/English.
* **Acceptance criteria:** Same behaviour on Web and Tauri; permission-driven controls; errors mapped to messages; keyboard accessible.
* **Mandatory tests:** Shared component tests, typecheck, production build, Tauri build check, backend integration regression.
* **Database migration implications:** none
* **Security and accounting risk:** Medium
* **Definition of Done:** the common Definition of Done above, plus the acceptance criteria and tests of this phase

### Phase 3.8A — Stock balances and item ledger
* **Exact approved scope:** SRS 9.1, 9.3, 13.1
* **Prerequisites:** 3.7D, 4.0
* **Deliverables:** Quantity and value on hand per item x warehouse, item ledger (movement history), authorization applied before pagination and totals, reconciliation to costing positions and to the inventory ledger accounts, screens.
* **Acceptance criteria:** Opening + incoming - outgoing = closing; balances reconcile to the General Ledger inventory accounts; unauthorized warehouses contribute nothing.
* **Mandatory tests:** PostgreSQL reconciliation and authorization tests; web tests.
* **Database migration implications:** none or read models only
* **Security and accounting risk:** High
* **Definition of Done:** the common Definition of Done above, plus the acceptance criteria and tests of this phase

### Phase 3.8B — Stocktaking, adjustments and the negative-stock exception
* **Exact approved scope:** SRS 9.1, 9.4
* **Prerequisites:** 3.8A
* **Deliverables:** Stocktake documents, variance, adjustment documents posted through the 3.7 machinery; limited authorized negative-stock exception for moving-average items with provisional cost and later settlement; never for FIFO, lot or serial items.
* **Acceptance criteria:** Adjustments post once with accounting state; exception refused for ineligible items and without permission; settlement restores exact cost.
* **Mandatory tests:** PostgreSQL: variance posting, exception eligibility, provisional cost settlement, concurrency.
* **Database migration implications:** company, system
* **Security and accounting risk:** Critical
* **Definition of Done:** the common Definition of Done above, plus the acceptance criteria and tests of this phase

### Phase 3.8C — Lots, serial numbers, expiry and reservations
* **Exact approved scope:** SRS 9.1, 9.4
* **Prerequisites:** 3.8A
* **Deliverables:** Tracking by lot, serial and expiry through documents, costing and balances; reservations.
* **Acceptance criteria:** Quantities per lot/serial reconcile to item x warehouse positions; expired stock identifiable; reservations never exceed available stock.
* **Mandatory tests:** PostgreSQL consistency and concurrency tests; web tests.
* **Database migration implications:** company
* **Security and accounting risk:** High
* **Definition of Done:** the common Definition of Done above, plus the acceptance criteria and tests of this phase
* **Notes:** Needs a design proposal first: the approved costing scope is item x warehouse (D-018); lot/serial dimensions must not break it (OD-11: costing rule already approved). Owner decision 2026-11-22 (D-256, D-257): the CQ-1 to CQ-17 conservative defaults are approved with the owner's interpretations (no expired-stock sale or delivery override; lots and serials stay tracking dimensions under the two approved costing methods; no specific-identification costing; no invented cost entries for relabeling; a dedicated expiry-disposal mapping is preferred and posting is refused until it and its tests exist); no tracked-item posting is activated before the applicable migration, reconciliation and tests pass. Reservations remain in Release 1 scope as a later, independently designed stock-allocation contract (RESERVATIONS-SCOPE); they are not part of the lot/serial implementation and do not block it.

### Phase 3.8D — Back-dated movements, impact preview, recalculation, method change and revaluation
* **Exact approved scope:** SRS 9.2, 9.5, 9.7; Scenario 21.5
* **Prerequisites:** 3.7C, 3.8A
* **Deliverables:** Impact analysis and cost preview for back-dated documents, recalculation of affected FIFO layers/averages across chained warehouses, separate adjustment documents, controls for changing the valuation method with revaluation, closed-period barriers.
* **Acceptance criteria:** Original entries untouched; adjustments are separate documents approved before posting; Final Closed periods refused.
* **Mandatory tests:** PostgreSQL: scenario 21.5, chained transfers, FIFO and average, closed-period refusal, reproducibility.
* **Database migration implications:** company
* **Security and accounting risk:** Critical
* **Definition of Done:** the common Definition of Done above, plus the acceptance criteria and tests of this phase
* **Notes:** Owner decisions 2026-11-22: the revaluation contract directions RQ-1 to RQ-16 are approved (D-255): write-down only in the first implementation, per item/warehouse position, the lineage-preserving approach RQ-9 only after the outstanding independent database-safety review and reader-regression evidence; revaluation execution stays DISABLED until its accounting contract, database representation, tests and independent review are accepted. The replay authorization (threat T2) is decided as D1 to D6 (D-248 to D-253): the offline signer model; replay activation stays CLOSED until the authorization design, cryptographic checks, independent security review, full replay/ledger test matrix, production caller and all required permissions are verified. The preset roles of X4-PRESET-ROLE (Inventory Cost Approver, short-close) are approved as Option A (D-254), after the migration guard is merged and the implementation is independently verified.

### Phase 3.8E — Inventory reports and cost-of-sales statement
* **Exact approved scope:** RR-1, RR-2, RR-10, SRS 13.1
* **Prerequisites:** 3.8A, 3.8D
* **Deliverables:** Inventory movement report; stocktaking and valuation as of a date (official value separate from informational prices); inventory and cost reports of SRS 13.1; cost-of-sales statement activated; Excel/PDF through the shared export engine.
* **Acceptance criteria:** Acceptance criteria 1 and 2 of docs/REPORTING-REQUIREMENTS.md; a report run changes no stored cost.
* **Mandatory tests:** PostgreSQL correctness and authorization; export content equals screen; web tests in both languages.
* **Database migration implications:** none
* **Security and accounting risk:** Medium
* **Definition of Done:** the common Definition of Done above, plus the acceptance criteria and tests of this phase
* **Notes:** Price definitions: default in OD-4.

### Phase 3.9A — Party registry (shared identity and company-local record)
* **Exact approved scope:** SRS 3.3, 3.4, 17.4, 19.4; Scenario 21.3
* **Prerequisites:** 3.7D
* **Deliverables:** GlobalPartyId in the system database, LocalPartyId in the company database, central proposal and approval of shared master data, reliable request log (outbox) and reconciliation for cross-database operations.
* **Acceptance criteria:** No cross-company visibility; shared identity never exposes balances; retry after a failure creates no duplicate.
* **Mandatory tests:** PostgreSQL: isolation, outbox retry and reconciliation, approval workflow, audit.
* **Database migration implications:** system, company
* **Security and accounting risk:** Critical
* **Definition of Done:** the common Definition of Done above, plus the acceptance criteria and tests of this phase

### Phase 3.9B — Customers and suppliers (company-local accounts)
* **Exact approved scope:** SRS 7.1, 10.1
* **Prerequisites:** 3.9A
* **Deliverables:** Customer and supplier roles, terms, credit-limit data, control-account mapping, sales-representative model, screens.
* **Acceptance criteria:** Control accounts validated against the chart; permissions; audit.
* **Mandatory tests:** PostgreSQL and web tests.
* **Database migration implications:** company, system
* **Security and accounting risk:** Medium
* **Definition of Done:** the common Definition of Done above, plus the acceptance criteria and tests of this phase
* **Notes:** Representative model: default in OD-3.

### Phase 3.9C — Party import adapter and reusable mapping templates
* **Exact approved scope:** SRS 14.1; RR-11
* **Prerequisites:** 3.9B
* **Deliverables:** Parties adapter on the 3.2D framework; reusable mapping templates saved per company and adapter, versioned, never bypassing validation, dry run or approval.
* **Acceptance criteria:** Acceptance criterion 11 of docs/REPORTING-REQUIREMENTS.md (import part).
* **Mandatory tests:** PostgreSQL import tests; web tests.
* **Database migration implications:** company
* **Security and accounting risk:** Medium
* **Definition of Done:** the common Definition of Done above, plus the acceptance criteria and tests of this phase
* **Notes:** Template scope: approved in OD-9.

### Phase 3.10 — Tax engine
* **Exact approved scope:** SRS 6.1-6.4, 19.8
* **Prerequisites:** 3.2B
* **Deliverables:** Dated rates, classifications of operations/items/parties, several taxes, exemption and zero rate, inclusive/exclusive, base, rounding and priority rules, immutable snapshot model, extension point for national localization.
* **Acceptance criteria:** Deterministic exact decimal results; snapshot never changes when rules change; no country-specific compliance.
* **Mandatory tests:** Unit (arithmetic matrix) and PostgreSQL tests.
* **Database migration implications:** company, system
* **Security and accounting risk:** Critical
* **Definition of Done:** the common Definition of Done above, plus the acceptance criteria and tests of this phase

### Phase 3.11 — Pricing and discount engine
* **Exact approved scope:** SRS 8.1-8.4, 4.2
* **Prerequisites:** 3.4, 3.9B
* **Deliverables:** Price lists, deterministic priority by customer, group, quantity, unit, currency, date; rule trace; authorized overrides with reason; margin policy; snapshot contract.
* **Acceptance criteria:** Same inputs always give the same price and a recorded rule; override permissions enforced.
* **Mandatory tests:** Unit (priority matrix) and PostgreSQL tests; web tests.
* **Database migration implications:** company, system
* **Security and accounting risk:** High
* **Definition of Done:** the common Definition of Done above, plus the acceptance criteria and tests of this phase

### Phase 3.12 — Attachments and key management
* **Exact approved scope:** SRS 14.3, 14.4, 17.1, 17.2
* **Prerequisites:** 3.2A
* **Deliverables:** Server-side file storage (disk/SMB/NFS), metadata in the company database, hash integrity, backend-only access with authorization, application-level encryption for sensitive files; production key provisioning, rotation and recovery for attachments and import-file encryption (open item of Phase 3.2D).
* **Acceptance criteria:** No path traversal; company isolation; encrypted files unreadable without keys; key rotation and recovery proven.
* **Mandatory tests:** Security tests (traversal, isolation, tampering), PostgreSQL metadata tests, key rotation drill.
* **Database migration implications:** company
* **Security and accounting risk:** High
* **Definition of Done:** the common Definition of Done above, plus the acceptance criteria and tests of this phase

### Phase 3.13 — Commercial document framework
* **Exact approved scope:** SRS 4.3, 4.4, 4.6, 7.2, 7.3, 7.6, 19.2, 19.3, 19.7, 21.1
* **Prerequisites:** 3.7C, 3.9B, 3.10, 3.11
* **Deliverables:** Shared life cycle with three independent tracks (commercial status, physical delivery/receipt, accounting posting), links between documents, partial fulfilment, numbering per type/branch/year, approval and re-approval, snapshot storage, idempotency keys, reuse of the 3.7 accounting-pending mechanism; a shared posted-business-transaction counting hook (a no-op until Phase 4.2 gives it the Trial definition of OD-12) that every later posting phase calls; document-level foreign-currency rule: documents may be created and posted at their dated document rate, while settling or allocating them across currencies or rates is refused (fail closed) until Phase 3.18.
* **Acceptance criteria:** A business event creates exactly one stock and one ledger effect; separate and direct modes both supported.
* **Mandatory tests:** PostgreSQL: duplicate prevention under concurrency, state-machine, numbering, approval.
* **Database migration implications:** company
* **Security and accounting risk:** Critical
* **Definition of Done:** the common Definition of Done above, plus the acceptance criteria and tests of this phase
* **Notes:** Sub-track 3.13-NC (owner 2026-12-11, D-576, SRS 4.6): Notification, Approval and Document Communication Center, docs/PHASE-NOTIFICATION-CENTER.md. Core slices S1-S3 (Claude) and S5-S6 (Codex, UI-MOD E1-E3) are migration-free; S4 (security notices) ships with 4.1 S5 (system 0047, authorized); S7 alert adapters ship with 3.17/3.19/3.21; optional S8 needs new SQL and separate authorization. Not a new phase (55-phase baseline unchanged).

### Phase 3.14 — Cash and bank accounts, vouchers and transfers
* **Exact approved scope:** SRS 3.5, 10.1; RR-4 source
* **Prerequisites:** 3.13
* **Deliverables:** Cashboxes and bank accounts per branch, receipt and payment vouchers (initially unallocated), transfers between cash/bank accounts, ledger integration, approval.
* **Acceptance criteria:** Voucher posts once; balances reconcile to the ledger; branch authorization.
* **Mandatory tests:** PostgreSQL and web tests.
* **Database migration implications:** company, system
* **Security and accounting risk:** High
* **Definition of Done:** the common Definition of Done above, plus the acceptance criteria and tests of this phase
* **Notes:** Owner decision 2026-11-22 (D-259, D-254): only the safely masked tail of an account number is stored outside the encrypted full number; during the configuration-only stage deactivation is a master-data operation without a balance check, and before cash or bank posting is activated deactivation must be refused when a nonzero balance, unsettled documents or unresolved dependent transactions exist; D-211 to D-214 are not reopened and financial posting is not activated early. The cash-account preset (X4-PRESET-ROLE, Option A) may proceed only after the migration guard is merged and the implementation is independently verified.

### Phase 3.15 — Purchasing
* **Exact approved scope:** SRS 7.1, 7.2, 7.5, 6.3, 8.4
* **Prerequisites:** 3.13, 3.14
* **Deliverables:** Purchase orders, goods receipts (posting through 3.7), supplier invoices (direct and separate modes), purchase returns, GRNI, tax and price snapshots.
* **Acceptance criteria:** Scenario 21.1 for purchases; receipts cost from the invoice or receipt input; GRNI clears exactly; foreign-currency settlement refused (fail closed) until 3.18; counting hook called on posting.
* **Mandatory tests:** PostgreSQL end-to-end scenarios and concurrency; web tests.
* **Database migration implications:** company, system
* **Security and accounting risk:** Critical
* **Definition of Done:** the common Definition of Done above, plus the acceptance criteria and tests of this phase
* **Notes:** Purchase-cost composition is decided (OD-2, D-218): a versioned landed-cost allocation contract, designed and independently reviewed before it is built. Owner decisions 2026-12-01 (D-313): the Phase 3.15 package is answered (P1-A, P3-A refuse for Release 1, P4-a1/b1/c1, P7-A all invoices credit, P8-B receipt without PO in separate mode, P11-2 receipt-correction document, P13-a-A/b-A/c-A, SC-Q1-A, SC-Q2-A, PW-A); future enhancements recorded: invoice variance and revaluation support, configurable rounding-difference handling; nothing is activated and Block B stays blocked until Phase 3.13 S3 and S4 are safe and reviewed. Owner decision 2026-11-22 (D-258): the reviewed conservative directions of docs/PHASE-3.15-LANDED-COST-CONTRACT.md (LQ-1 to LQ-19) are approved: late capitalization (LQ-8) needs a separately reviewed amendment of the revaluation mechanism and may not be enabled early; late freight is never silently expensed while claiming complete inventory costs; unsupported foreign-currency charges are refused until Phase 3.18; unsupported tax-recoverability capitalization is refused; unsupported financial posting paths stay disabled and the purchasing and landed-cost feature is not production-ready before its reconciliation and review gates pass.

### Phase 3.16 — Sales
* **Exact approved scope:** SRS 7.1, 7.2, 8.3, 8.4, 6.3
* **Prerequisites:** 3.13, 3.14, 3.11
* **Deliverables:** Quotations, sales orders, delivery documents, invoices, returns, cash/credit/mixed payment, discounts, taxes, currencies, sales representatives, price snapshots, cost of goods sold through posted costing, credit-limit hook.
* **Acceptance criteria:** Scenario 21.1; no duplicate stock/ledger effect; historic prices never recomputed; foreign-currency settlement refused (fail closed) until 3.18; counting hook called on posting.
* **Mandatory tests:** PostgreSQL end-to-end scenarios and concurrency; web tests.
* **Database migration implications:** company, system
* **Security and accounting risk:** Critical
* **Definition of Done:** the common Definition of Done above, plus the acceptance criteria and tests of this phase

### Phase 3.17 — Receivables and payables
* **Exact approved scope:** SRS 10.1-10.4, 5.5, 7.1; Scenario 21.6
* **Prerequisites:** 3.15, 3.16
* **Deliverables:** Customer and supplier ledgers, allocation of vouchers to invoices (manual and suggested), advances, unallocated amounts, un-allocation with audit, credit/debit notes, ageing, statements, credit-limit enforcement, reconciliation of control accounts to subledgers, close probes.
* **Acceptance criteria:** Linking never creates a second entry; subledger equals control account; ageing correct; allocation across different currencies or rates refused (fail closed) until 3.18; counting hook called on posting.
* **Mandatory tests:** PostgreSQL: allocation, duplicate prevention, retry, reconciliation, authorization.
* **Database migration implications:** company
* **Security and accounting risk:** Critical
* **Definition of Done:** the common Definition of Done above, plus the acceptance criteria and tests of this phase

### Phase 3.18 — Foreign-exchange differences
* **Exact approved scope:** SRS 5.7, 10.3, 5.6, 19.8
* **Prerequisites:** 3.17
* **Deliverables:** Realized and unrealized difference accounting, revaluation, rate source recorded, year-end close and opening balances for companies holding foreign-currency balances.
* **Acceptance criteria:** Foreign-currency companies can close a year; exact base amounts; differences documented.
* **Mandatory tests:** PostgreSQL and unit arithmetic tests.
* **Database migration implications:** company
* **Security and accounting risk:** Critical
* **Definition of Done:** the common Definition of Done above, plus the acceptance criteria and tests of this phase

### Phase 3.19 — Cheques
* **Exact approved scope:** SRS 11.1, 11.2
* **Prerequisites:** 3.14, 3.17
* **Deliverables:** Incoming and outgoing cheque life cycle, entries, links to parties/invoices/receivables, due dates, notices, reports.
* **Acceptance criteria:** Every state change creates at most one entry; reports reconcile.
* **Mandatory tests:** PostgreSQL state-machine and reconciliation tests.
* **Database migration implications:** company, system
* **Security and accounting risk:** Critical
* **Definition of Done:** the common Definition of Done above, plus the acceptance criteria and tests of this phase
* **Notes:** Per-company policy settings (OD-13).

### Phase 3.20 — Bank reconciliation
* **Exact approved scope:** SRS 11.3, 11.4; Scenario 21.6
* **Prerequisites:** 3.14, 3.17, 3.19, 3.9C
* **Deliverables:** Manual and smart reconciliation from CSV/Excel through the import framework, matching suggestions, partial/multiple matches, separate adjustment documents for fees and differences, approval.
* **Acceptance criteria:** Matching never duplicates a recorded receipt entry; differences are separate approved documents.
* **Mandatory tests:** PostgreSQL matching and duplicate tests.
* **Database migration implications:** company
* **Security and accounting risk:** High
* **Definition of Done:** the common Definition of Done above, plus the acceptance criteria and tests of this phase

### Phase 3.21 — Recurring documents and scheduler
* **Exact approved scope:** SRS 12.1-12.4, 19.5; Scenario 21.7
* **Prerequisites:** 3.15, 3.16, 3.17
* **Deliverables:** Templates and schedules, drafts by default, conditional auto approval/posting honouring permissions, separation of duties and periods, idempotent runs, history, pause, alerts.
* **Acceptance criteria:** A run never creates the same cycle document twice; failures kept with reason; no bank transfers.
* **Mandatory tests:** PostgreSQL idempotency and gate tests.
* **Database migration implications:** company
* **Security and accounting risk:** High
* **Definition of Done:** the common Definition of Done above, plus the acceptance criteria and tests of this phase

### Phase 3.22 — Inter-branch settlements
* **Exact approved scope:** SRS 3.6
* **Prerequisites:** 3.17
* **Deliverables:** Accounting settlements between branches of one company; branch financial reports.
* **Acceptance criteria:** Entries balance per branch and in total; authorization by branch.
* **Mandatory tests:** PostgreSQL tests.
* **Database migration implications:** company
* **Security and accounting risk:** High
* **Definition of Done:** the common Definition of Done above, plus the acceptance criteria and tests of this phase

### Phase 3.23 — Operational reports
* **Exact approved scope:** RR-3 to RR-7, RR-12, SRS 13.1, 13.2
* **Prerequisites:** 3.17, 3.14, 3.8E
* **Deliverables:** Customer statement, cash movement, invoice movement, daily transactions, profitability (gross), ageing, sales, purchases, tax, bank, cheque, branch and cost-centre reports on the shared export engine.
* **Acceptance criteria:** Acceptance criteria 3 to 7 and 12 of docs/REPORTING-REQUIREMENTS.md.
* **Mandatory tests:** PostgreSQL correctness/authorization; export equals screen; both languages.
* **Database migration implications:** none
* **Security and accounting risk:** Medium
* **Definition of Done:** the common Definition of Done above, plus the acceptance criteria and tests of this phase
* **Notes:** Uses the defaults of OD-3, OD-4 and OD-8.

### Phase 3.24 — Multi-company aggregation reports
* **Exact approved scope:** SRS 3.7, 3.8
* **Prerequisites:** 3.18, 3.23
* **Deliverables:** Backend aggregation across authorized companies with currency conversion; formal consolidation is deferred beyond Release 1 (OD-1, D-217) and aggregation is never presented as formal consolidated statements.
* **Acceptance criteria:** No cross-database SQL; each company authorized separately.
* **Mandatory tests:** Integration tests across several company databases.
* **Database migration implications:** none
* **Security and accounting risk:** High
* **Definition of Done:** the common Definition of Done above, plus the acceptance criteria and tests of this phase
* **Notes:** OD-1 is decided (D-217): simple aggregation only; formal consolidation is deferred beyond Release 1.

### Phase 3.25 — Visual report designer
* **Exact approved scope:** SRS 13.3
* **Prerequisites:** 3.23
* **Deliverables:** Designer reusing the stable report definitions: fields, filters, grouping, formulas, charts, PDF/XLSX, authorization-safe execution.
* **Acceptance criteria:** Cannot bypass database permissions or company isolation.
* **Mandatory tests:** Security tests, designer tests, both languages.
* **Database migration implications:** company
* **Security and accounting risk:** High
* **Definition of Done:** the common Definition of Done above, plus the acceptance criteria and tests of this phase

### Phase 3.26 — Document and print designer
* **Exact approved scope:** SRS 13.4
* **Prerequisites:** 3.15, 3.16, 3.12
* **Deliverables:** Templates for invoices and documents, A4/A5/thermal, barcode, languages, historical template versions.
* **Acceptance criteria:** A printed historic document reproduces its original template.
* **Mandatory tests:** Rendering tests and visual checks.
* **Database migration implications:** company
* **Security and accounting risk:** Medium
* **Definition of Done:** the common Definition of Done above, plus the acceptance criteria and tests of this phase

### Phase 3.27 — Opening balances and legacy migration
* **Exact approved scope:** SRS 14.1, 14.2
* **Prerequisites:** 3.17, 3.8B, 3.9C
* **Deliverables:** Opening-balance adapter (draft journals through normal approval), opening receivables/payables, opening stock, optional full-history import, reusable templates, final import approval.
* **Acceptance criteria:** No duplicate documents or balances on re-run; reconciliation to source totals.
* **Mandatory tests:** PostgreSQL import tests with reconciliation.
* **Database migration implications:** company
* **Security and accounting risk:** Critical
* **Definition of Done:** the common Definition of Done above, plus the acceptance criteria and tests of this phase

### Phase 4.0 — Verification infrastructure
* **Exact approved scope:** SRS 18.4, 18.5, 18.6; policy: CLAUDE.md autonomous CI repair
* **Prerequisites:** 3.7A
* **Deliverables:** STATUS (PR #32, in review): BUILT and covered by tools/verify self-tests: (1) always-on documentation/traceability check, (3 partly) Playwright browser smoke tests of the Web bundle, (4) dependency and secret scanning, (5) review-record validator, (6) CI-weakening guard (registry counts, weakening patterns by occurrence, paths filters, renames/deletions, test-inventory decreases, skipped tests, protected files), (7) head-SHA verifier (paginated, GitHub Actions app only). NOT BUILT: Desktop smoke test, full-stack E2E with a real API and PostgreSQL, the seeded reference-data generator skeleton, a GitHub ruleset that enforces these checks (needs a plan with that API), and any binding of the owner approval label to a commit. Original scope follows. (1) Always-on documentation and traceability workflow: regenerates docs from tools/roadmap and fails on drift (node tools/roadmap/generate.js --check), validates links, required files and that every SRS requirement id is present exactly once. (2) Backend and PostgreSQL regression: the existing build-test and postgres-integration jobs stay and are covered by the required-check manifest. (3) Frontend and Desktop verification: existing typecheck, tests, production build and Tauri build stay; Web end-to-end tests (browser) and a Desktop smoke test are added. (4) Dependency vulnerability scanning and secret scanning on every PR. (5) Independent code-review support: a review-record template bound to the PR head SHA and a checklist script; it supports a separate reviewing context but cannot create one. (6) Protection against weakened CI: a guard that fails a PR which lowers the expected PostgreSQL test count, removes or skips tests, deletes or disables a required job, or edits the required-check manifest without an owner-labelled approval. (7) Head-SHA verification: a script that lists the required checks from the manifest and proves each is green on the exact PR head SHA before any merge, refusing when checks are pending, missing or stale. (8) Seeded reference-data generator skeleton and test-count registry.
* **Acceptance criteria:** Each control demonstrably fails on a deliberately broken sample (lowered count, skipped test, drifted doc, planted fake secret, red check on an older SHA) and passes on a clean PR; a docs-only PR is checked; no mandatory check is weakened.
* **Mandatory tests:** Self-tests of every guard with negative cases; workflow dry runs on a throwaway branch; recorded evidence in the PR.
* **Database migration implications:** none
* **Security and accounting risk:** Medium
* **Definition of Done:** the common Definition of Done above, plus the acceptance criteria and tests of this phase
* **Notes:** Must precede 3.8; the independent-review control remains a process gate that the tooling can only support (G-4, G-5).

### Phase 4.1 — Identity completion
* **Exact approved scope:** SRS 4.1, 4.5
* **Prerequisites:** 3.7D
* **Deliverables:** TOTP MFA, optional Active Directory/Kerberos, protected emergency account, second approval for sensitive administrative operations.
* **Acceptance criteria:** MFA enforced where configured; emergency account audited.
* **Mandatory tests:** PostgreSQL, security and web tests.
* **Database migration implications:** system
* **Security and accounting risk:** High
* **Definition of Done:** the common Definition of Done above, plus the acceptance criteria and tests of this phase
* **Notes:** Owner decision 2026-11-22 (D-240 to D-247, docs/IDENTITY-INTEGRITY-PLAN.md section 13): the identity-integrity protection (register item SEC-RT-SESSION) is approved in all eight points: key custody on the existing protected key ring, one controlled maintenance window with forced re-login and no compatibility mode, the existing-identity reconciliation by a named security operator designated by each installation owner (production rollout of a real installation stays blocked until that appointment), the append-only IdentityAnchor, the documented residual boundaries, rotation with a 12-hour session grace, cost-center assignments in scope, and neutral refusal responses. It is the first priority of the autonomous continuation.

### Phase 4.2 — Licensing and Trial
* **Exact approved scope:** SRS 15.1-15.7, 19.6
* **Prerequisites:** 3.17
* **Deliverables:** Signed licences, named/concurrent seats with heartbeat and lease, annual/perpetual entitlement, read-only on expiry, Trial limits, support-window metadata, activation online/offline; Trial restrictions of SRS 15.6 (basic modules only: no designers, multi-currency, cheques or company aggregation; read and export after the limit; upgrade preserves data); one count per session regardless of browser tabs (SRS 15.2); the Trial transaction counter wired to the hook of 3.13 and the counted-document contract of OD-12 for every later posting phase (3.19, 3.20, 3.21, 3.22, 3.27 integrate with it in their own PRs).
* **Acceptance criteria:** Trial limits and module restrictions cannot be bypassed from either client; drafts are kept after expiry; tabs of one session are not double counted; upgrading a Trial company keeps its data.
* **Mandatory tests:** PostgreSQL concurrency and security tests.
* **Database migration implications:** system
* **Security and accounting risk:** Critical
* **Definition of Done:** the common Definition of Done above, plus the acceptance criteria and tests of this phase
* **Notes:** Counted unit is decided (OD-12 and T-2, D-215).

### Phase 4.3 — Backup and restore
* **Exact approved scope:** SRS 14.4, 16.1, 16.2, 16.4; Scenarios 21.8, 21.10
* **Prerequisites:** 3.12, 3.9A
* **Deliverables:** Manual and scheduled backups, retention, destinations, encryption, monitoring, single-company and full restore with attachments, trial restore, measured RPO/RTO.
* **Acceptance criteria:** Restore drill passes on a disposable cluster; other companies and the system database are untouched.
* **Mandatory tests:** Restore drills in CI where feasible; recorded manual drills otherwise.
* **Database migration implications:** none
* **Security and accounting risk:** Critical
* **Definition of Done:** the common Definition of Done above, plus the acceptance criteria and tests of this phase

### Phase 4.4 — Signed manual updates
* **Exact approved scope:** SRS 16.5
* **Prerequisites:** 4.3
* **Deliverables:** Signed packages, compatibility and migration preflight, backup requirement, safe rollback, client compatibility.
* **Acceptance criteria:** Tampered package refused; failed upgrade rolls back.
* **Mandatory tests:** Upgrade tests across versions.
* **Database migration implications:** none
* **Security and accounting risk:** High
* **Definition of Done:** the common Definition of Done above, plus the acceptance criteria and tests of this phase

### Phase 4.5 — Installer and deployment models
* **Exact approved scope:** SRS 2.2, 2.4-2.7, 17.1
* **Prerequisites:** 4.1, 4.4
* **Deliverables:** Installer and first-run wizard for the three deployment models, PostgreSQL local or external, certificates and secrets, first administrator and company, health checks, signed desktop package.
* **Acceptance criteria:** Clean install and upgrade succeed on each model.
* **Mandatory tests:** Install and upgrade tests on clean machines or virtual machines.
* **Database migration implications:** none
* **Security and accounting risk:** High
* **Definition of Done:** the common Definition of Done above, plus the acceptance criteria and tests of this phase
* **Notes:** Execution-sequence note (2026-11-29, TEAM PROPOSAL, changes nothing above): only the independent, dependency-ready build slices (self-contained backend publish, Windows Service hosting, existing-PostgreSQL preflight) and the installer architecture decision may precede this phase, as an INTERNAL PREVIEW, per docs/PHASE-4.5-EARLY-PREVIEW-PLAN.md. The wizard, licensing/Trial, key custody, signed updates and upgrade/rollback stay at this position behind their prerequisites (4.1, 4.4; licensing is 4.2 scope). Owner decision 2026-11-29 (D-273): the final wizard must support keyless Trial initialization, commercial activation, the perpetual and subscription models and secure online and offline workflows, and Phase 4.2 is a prerequisite of the licensing-dependent portions of this phase only; it does not block independent early slices (self-contained publish, Windows Service preparation, read-only PostgreSQL preflight); no temporary licensing bypass or placeholder.

### Phase 4.6 — Diagnostics, operations and audit retention
* **Exact approved scope:** SRS 17.3, 17.6; D-041
* **Prerequisites:** 4.5
* **Deliverables:** Redacted logs, health, alerts, support bundle, audit export/retention and protected external copy, key rotation runbook.
* **Acceptance criteria:** No secret in any log or bundle.
* **Mandatory tests:** Redaction tests, audit-chain verification after export.
* **Database migration implications:** none
* **Security and accounting risk:** Medium
* **Definition of Done:** the common Definition of Done above, plus the acceptance criteria and tests of this phase

### Phase 4.7 — Desktop offline drafts
* **Exact approved scope:** SRS 19.6; ARCHITECTURE 11; D-040
* **Prerequisites:** 3.17
* **Deliverables:** Secure local draft storage in the Tauri client, resubmission with server revalidation; no offline posting.
* **Acceptance criteria:** No ledger or stock effect without the server.
* **Mandatory tests:** Desktop adapter tests and shared interaction tests.
* **Database migration implications:** none
* **Security and accounting risk:** Medium
* **Definition of Done:** the common Definition of Done above, plus the acceptance criteria and tests of this phase

### Phase 4.8 — Localization and UX completion
* **Exact approved scope:** SRS 13.5-13.7, 2.1; Scenario 21.9
* **Prerequisites:** 3.26
* **Deliverables:** Complete Arabic/English audit, shortcuts, menu completeness, Web/Desktop parity audit.
* **Acceptance criteria:** No untranslated string; identical behaviour on Web and Desktop.
* **Mandatory tests:** Automated translation-key and parity checks.
* **Database migration implications:** none
* **Security and accounting risk:** Low
* **Definition of Done:** the common Definition of Done above, plus the acceptance criteria and tests of this phase

### Phase 5.1 — Performance and load validation
* **Exact approved scope:** SRS 18.1-18.3, 16.4
* **Prerequisites:** 4.8, 3.7A, 3.7B, 3.7C, 3.7D, 3.8A, 3.8B, 3.8C, 3.8D, 3.8E, 3.9A, 3.9B, 3.9C, 3.10, 3.11, 3.12, 3.13, 3.14, 3.15, 3.16, 3.17, 3.18, 3.19, 3.20, 3.21, 3.22, 3.23, 3.24, 3.25, 3.26, 3.27, 4.0, 4.1, 4.2, 4.3, 4.4, 4.5, 4.6, 4.7
* **Deliverables:** Reference environment, reference data, 60-minute load, P95 measurement.
* **Acceptance criteria:** Measured against SRS targets; anything not run is recorded as NOT VERIFIED.
* **Mandatory tests:** Load scripts and recorded results.
* **Database migration implications:** none
* **Security and accounting risk:** Medium
* **Definition of Done:** the common Definition of Done above, plus the acceptance criteria and tests of this phase

### Phase 5.2 — Security review and hardening
* **Exact approved scope:** SRS 17, 4.5
* **Prerequisites:** 4.6, 3.7A, 3.7B, 3.7C, 3.7D, 3.8A, 3.8B, 3.8C, 3.8D, 3.8E, 3.9A, 3.9B, 3.9C, 3.10, 3.11, 3.12, 3.13, 3.14, 3.15, 3.16, 3.17, 3.18, 3.19, 3.20, 3.21, 3.22, 3.23, 3.24, 3.25, 3.26, 3.27, 4.0, 4.1, 4.2, 4.3, 4.4, 4.5, 4.7, 4.8
* **Deliverables:** Security review of authentication, authorization, isolation, uploads, reports, designers, licence and updates; fixes.
* **Acceptance criteria:** No open Critical/High finding.
* **Mandatory tests:** Security test suite and review record.
* **Database migration implications:** none
* **Security and accounting risk:** High
* **Definition of Done:** the common Definition of Done above, plus the acceptance criteria and tests of this phase

### Phase 5.3 — Final validation and Release 1 acceptance
* **Exact approved scope:** SRS 18.4, 18.5; docs/RELEASE1-ACCEPTANCE.md
* **Prerequisites:** 5.1, 5.2, 3.7A, 3.7B, 3.7C, 3.7D, 3.8A, 3.8B, 3.8C, 3.8D, 3.8E, 3.9A, 3.9B, 3.9C, 3.10, 3.11, 3.12, 3.13, 3.14, 3.15, 3.16, 3.17, 3.18, 3.19, 3.20, 3.21, 3.22, 3.23, 3.24, 3.25, 3.26, 3.27, 4.0, 4.1, 4.2, 4.3, 4.4, 4.5, 4.6, 4.7, 4.8
* **Deliverables:** Full regression, scenario suite 21.1-21.10, traceability closure, visual review, recorded open items.
* **Acceptance criteria:** docs/RELEASE1-ACCEPTANCE.md satisfied; unverified items marked NOT VERIFIED.
* **Mandatory tests:** Everything above.
* **Database migration implications:** none
* **Security and accounting risk:** Critical
* **Definition of Done:** the common Definition of Done above, plus the acceptance criteria and tests of this phase

## Workspace and contextual assistance (W1-W4)
Owner-approved direction of 2026-11-30 (register OWNER-2026-11-30-WORKSPACE-LEARNING, D-285; plan and slice list in `docs/WORKSPACE-AND-LEARNING-PLAN.md`). W1-W4 are organisational labels of a UI workstream that runs alongside the numbered phases; they are not phases, do not renumber anything, and neither block nor depend on 3.15-3.27 or 4.x. Prerequisite: UI-1 (merged). Slices are written `W<n>-S<m>`.

| Workstream | Title | Release 1 | Risk | Migration implications |
|---|---|---|---|---|
| W1 | Workspace and design-system foundation (layout regions, Focus Mode, View menu, compact filters, optional columns, per-user preferences, tokens) | In | Medium | system 0043 for the per-user preference store (owner item P1 approved, D-296; backend in PR 326, D-297); the W1-S6 frontend adapter needs none; all other W1 slices none |
| W2 | Workspace utilities (status bar, Information Panel, widgets, presets, favorites/recents, calculator, personal notes) | Progressive | Medium (permission leakage, figure integrity) | none, except personal notes (owner item P2) and a low-stock threshold (owner item P3) |
| W3 | Contextual Learning Mode (offline, versioned AR/EN content for implemented modules) | In | Low (content correctness reviewed) | none |
| W4 | Lightweight guided walkthroughs (never execute sensitive operations) | After W3 is stable | Low | none |

* **Rules:** values shown in panels and widgets come only from authorized services; presets are presentation only; Learning Mode is fully offline (no external AI or API); one shared frontend for Web and Tauri; the Definition of Done above applies to every slice.
* **Excluded permanently (no phase, task, table or route):** HASM Academy, courses, curricula, exams/quizzes, progress tracking, student/instructor management, certifications, Training Sandbox, training companies, simulations, separate educational databases, learning-management functionality. There are no W5/W6 workstreams.
* **Follow-up (D-286), done by W1-S2 (D-288):** the interim Learning Mode header toggle was moved into the View menu entry "Learning Mode" and the header button removed.
* **W1-S3 compact filters and optional columns (D-292):** done on the journal list, trial balance, general ledger and financial statements. Shared `CollapsibleFilters`, `useColumnVisibility` and `ColumnChooser` in `packages/ui`; required columns, totals rows and reconciliation lines can never be hidden; hiding never changes queries, amounts or totals, and trial balance/general ledger exports keep following the visible-column choice (required columns always exported); choices persist through the interim device-local `PreferenceStore` (owner decision P1 server store not built) and are cleared at sign-out. W1-S4 (D-295) extends it to the chart of accounts, statement classification, inventory items, stock documents list, stock balances and the commercial documents list.
* **W1-S6 server per-user preferences, frontend (D-301):** done (backend: PR 326 merged, system 0043 and `/api/v1/me/preferences`, D-297). One shared server-backed `PreferenceStore` adapter (device-local write-through cache, per-key debounce, If-Match revisions with conflict reload and re-apply, fallback to device-local on 401/403/5xx/network, one-time import of device-local values, sign-out clears the device cache but never the server rows) behind the unchanged W1-S2 interface; Focus Mode, status bar, collapsed filters and hidden columns follow the user across sign-outs and devices (secondary/bottom regions and panels stay device-local: no registry key). Per-user language with the precedence saved preference, company default language, installer default, and the one-time import of `hasm.locale`. Unblocks W2-S4 favorites/recents and W2-S6 widgets (which also need their own slices).
* **W2-S1 status bar (D-289):** done. View menu checkbox "Status bar"; connection readiness (focus/visibility/network error only, no polling), company, base currency, edition, fiscal period and API version, each permission-gated; no backend change. Frontend build version and branch are intentionally not shown.
* **W2-S2 Information Panel framework and providers (D-294):** done (journal and chart of accounts). View menu checkbox "Information panel"; provider registry keyed by page id, permission-gated, values only from data the screen already holds (published by the screen; nothing recomputed; typed-line totals labelled draft) or one existing authorized read (fiscal period, only with the fiscal permission); no backend change. Shares the secondary region with Learning Mode through the single shared `Tabs` component only when both are on (no placeholder tab); persisted in the PreferenceStore key `workspace.panels`, cleared at sign-out, hidden by Focus Mode. W2-S3 adds the other providers.
* **W2-S5 calculator (D-291):** done. View menu checkbox "Calculator" (bottom region); exact BigInt decimal arithmetic, no floating point; division to 20 digits, half away from zero; display precision 0-10 (default 4); keyboard and keypad; copy result only; no API call, reads and creates nothing. Status bar and calculator share no state.
* **W2-S6 bottom panel, widget framework and low-stock widget (D-307):** done (frontend only, no backend change). The bottom region is shared by the Calculator and a Widgets panel (shared `Tabs` only when both are on); closed widget registry, permission-filtered, add/remove/reorder/reset per user (device-local keys `workspace.bottom` and `workspace.widgets`, wiped at sign-out and user switch); low-stock widget over `/company/min-stock/low-stock` shows the available quantity as 'not tracked (no reservations yet)' while reservations do not exist. Other widgets and presets (W2-S7) are later slices.
* **W3-S3 learning content (D-290):** done, merged (PR 317, 2026-11-30) with the recorded independent accounting-content review (A29) (journal entries, chart of accounts, trial balance, financial statements, fiscal calendar; AR/EN, glossary).
* **W3-S4 learning content (D-293):** done, merged (PR 320, 2026-11-30) with the recorded independent accounting-content review (A29) (currencies, exchange rates, cost centers, parties, statement classification, cash accounts, vouchers and transfers, inventory items/groups/units, stock documents, general ledger tab; AR/EN, glossary).
* **W4 implementation plan (D-316):** `docs/WORKSPACE-W4-PLAN.md` defines W4-S1 (engine, frontend only, no preference key) and W4-S2 (two tours) from the approved text only; the W3 gate is met, so W4-S1 is dependency-ready; tour content scope and any "dismissed" marker are open owner questions (Q1-Q2 there). Nothing is built yet.
* **UI design baseline (owner directive 2026-12-02, D-362):** `docs/UI-UX-DESIGN-SPECIFICATION-v1.0.md` is the canonical UI/UX specification (Revision 3 package as design reference only); `docs/UI-DESIGN-IMPLEMENTATION-ROADMAP.md` lists the bounded slices (design tokens and terminology, adaptive workspace, shared components, pagination, calculator, learning preferences and content, interactive assistant, adoption, production Visual QA). Runs alongside the numbered phases, does not change the accounting critical path; slices 1a, 1b and 2 are dependency-ready; learning-preference defaults and page sizes are owner items O-3 and O-5 (O-1 and O-2 decided autonomously under D-048, D-368; the owner may override).

## Roadmap ambiguities: resolutions and open decisions
Every ambiguity found by the audit was checked against the approved SRS, DECISIONS, ARCHITECTURE, REPORTING-REQUIREMENTS and the merged phase documents. **APPROVED** = an approved document already answers it (nothing is reopened). **DEFAULT** = minor implementation ambiguity, documented default adopted. **OPEN** = material accounting, inventory, security or licensing question: a proposal and its consequences are recorded, the owner decides, and the blocked phases are named. **DECIDED** = a formerly OPEN item that the owner has decided: the decision record in `docs/DECISIONS.md` is cited and the owner's text is quoted. No requirement is changed by this section.

| ID | Status | Topic | Question | Basis in approved documents | Resolution / proposal and consequence | Blocks |
|---|---|---|---|---|---|---|
| OD-1 | DECIDED | Formal consolidation | SRS 3.8 separates simple aggregation of companies from formal consolidation (account maps, intercompany, eliminations, FX adjustments). Is formal consolidation a Release 1 deliverable? | SRS 3.7 (aggregation in the backend) is mandatory. SRS 3.8 describes what formal consolidation would require but no SRS section, decision (D-001..D-043) or acceptance scenario lists it as a deliverable. ARCHITECTURE 5 mentions account maps only 'where needed'. | DECIDED by the owner on 2026-11-21 (D-217 in docs/DECISIONS.md). Owner text: Simple cross-company aggregation remains part of Release 1. Formal consolidation involving eliminations, intercompany adjustments and advanced FX consolidation is deferred beyond Release 1, consistently with the original optional future consolidation scope. Do not represent simple aggregation as formal consolidated financial statements. Note: Consistent with the earlier proposal as far as scope goes (aggregation in Release 1; no eliminations or intercompany processing). The optional account map of that proposal is not in the owner's text and stays a design question of Phase 3.24. | none (3.24 delivers simple aggregation; formal consolidation is outside Release 1) |
| OD-2 | DECIDED | Composition of purchase cost | Are freight-in, rebates and purchase discounts capitalized into inventory cost? | The SRS never mentions landed cost or cost allocation of charges; SRS 7.1 lists discounts and taxes on documents; D-017/D-018 approve only the two valuation methods at item x warehouse. The engine (3.6) takes an exact receipt amount per line. | DECIDED by the owner on 2026-11-21 (D-218 in docs/DECISIONS.md). Owner text: Support documented directly attributable purchase costs, such as inbound freight and approved purchase discounts/rebates, through a versioned landed-cost allocation contract. Allocation must be deterministic and reconcilable. Do not capitalize unrelated operating expenses or invent missing amounts. Note: Phase 3.7B keeps taking the exact receipt amount per line; the allocation contract (rules, accounts, what happens to charges after the goods were sold) is designed and independently reviewed in Phase 3.15. | none as a decision; 3.15 designs and has reviewed the versioned landed-cost allocation contract before it builds anything; 3.7B is unchanged |
| OD-3 | DEFAULT | Sales representative model | Is a sales representative a user, an employee or a party? | SRS 7.1 names representatives; payroll/HR are out of scope (SRS 1); nothing defines the entity. | Default: a company-local representative record (code, Arabic/English name, active flag, optional link to a user); no commission calculation. Documents reference it; reports filter by it. | none (3.9B builds it; 3.16 and 3.23 consume it) |
| OD-4 | DEFAULT | Historical selling price and last purchase price | Definitions for 'consumer selling price' and 'last purchase price' as of a past date. | REPORTING-REQUIREMENTS 5.1 leaves them to implementation; both are informational (acceptance criterion 2). | Default: selling price = the default price list price in force on the as-of date for the item base unit in base currency (3.11); last purchase price = unit cost of the latest posted purchase line dated on or before the as-of date, company-wide, in base currency. Every displayed value is labelled with its date and basis; neither changes any stored cost. | none (3.8E) |
| OD-5 | APPROVED | Trading / cost-of-sales statement | Layout and classification of the Trading account for service companies. | Phase 3.3 (merged, PR #21) already built the Trading Account/Profit and Loss with a company-level versioned statement classification (company migration 0011); REPORTING-REQUIREMENTS 1 row 10 says it is 'not applicable' without inventory, never zero. | No new decision: the existing classification decides; 3.8E only activates the cost-of-sales figures from posted inventory data and keeps 'not applicable' for companies without inventory. | none |
| OD-6 | DEFAULT | Comparison basis and presentation | Comparison basis (previous year, period, budget) and rounding of statements. | docs/PHASE-3.3.md: comparatives are the previous fiscal period and previous fiscal year, actual values only, in the company's own calendar. SRS contains no budget requirement. | Default: the built comparatives (previous period, previous year) are kept; no budget comparison is scheduled because the SRS contains no budget requirement (REPORTING-REQUIREMENTS section 5 item 3 leaves the basis open). New operational reports reuse the same period resolution. | none |
| OD-7 | DEFAULT | Export limits and background export | Export size limits and background jobs. | docs/PHASE-3.3.md: XLSX/CSV default maximum 500,000 rows (Hasm:Reports:MaxExportRows), PDF 50,000 (MaxPdfRows), refused before a file is produced; the export is synchronous. | The limits are decided and built (3.3). Default for the rest: exports stay synchronous because 3.3 built them that way and nothing in the SRS asks for background jobs; if a reference-data export exceeds the limit it fails with a clear message. Revisit after the 5.1 measurements. | none |
| OD-8 | DEFAULT | Net sales excluding tax | Treatment of tax-inclusive prices in 'net sales excluding tax components'. | SRS 6.1 (inclusive/exclusive) and 6.3 (immutable snapshot of base, rates and results on the final document). | Default: net sales = the net (pre-tax) amount stored in each document's tax snapshot (SRS 6.3), after discounts and returns; no recomputation from today's rules. REPORTING-REQUIREMENTS section 5 item 6 keeps the tax-setup detail open until 3.10 defines the snapshot. | none (3.10 defines the snapshot, 3.23 reads it) |
| OD-9 | DEFAULT | Scope of import mapping templates | Are reusable mapping templates per company or per user? | REPORTING-REQUIREMENTS 3 item 11 requires reusable mapping templates that never bypass validation, dry run or approval; section 5 item 8 lists company-versus-user storage as undecided. | Default: templates are saved per company and per import adapter, versioned and audited, and applying one never skips validation, dry run or approval; per-user templates are not built. Changeable by a normal decision record. | none |
| OD-10 | APPROVED | Trial attachment quota | Numeric Trial attachment quota. | SRS 15.7 and 20, DECISIONS 'configurable details': a licence-policy value whose default the implementation chooses and publishes; it does not block approval. | Not a decision: 4.2 picks, documents and tests a default; it stays configurable. | none |
| OD-11 | DECIDED | Lot/serial tracking versus item x warehouse costing | How lots and serial numbers coexist with the approved costing scope. | D-017 approves only FIFO and weighted moving average; D-018 fixes the scope at item x warehouse; D-019 forbids negative stock for lot/serial items; SRS 9.1 requires lots, serials and expiry. | DECIDED by the owner on 2026-11-21 (D-219 in docs/DECISIONS.md). Owner text: Proceed with the approved Release 1 inventory scope using strict defaults: serial uniqueness, traceable lot movements, no unsupported negative stock for serial/lot items, refusal of expired-stock dispatch by default, and full source-document lineage. Do not invent reservation behavior or loosen FIFO safeguards. Use independently reviewed implementation slices. Note: The owner approves no specific-identification costing, so cost stays per item x warehouse under D-017/D-018 and a lot or serial is a quantity-tracking dimension that reconciles to that position; D-019 (no negative stock for FIFO, serial or lot items) is unchanged. Reservations are not invented: they need an approved stock-allocation contract (D-200). | none as a decision; 3.8C starts with a written, independently reviewed design proposal |
| OD-12 | DECIDED | Definition of a posted business transaction for the Trial limit | What counts toward the 100 posted business transactions? | SRS 15.6: 100 posted business transactions; automatic entries are not counted as additional transactions. The unit is not defined; importing opening balances and reversals are not mentioned. | DECIDED by the owner on 2026-11-21 (D-215 in docs/DECISIONS.md). Owner text: APPROVED: Count each unique, user-originated posted business transaction once at its first successful posting. Draft, submitted and unposted documents do not count. Internal replay epochs, automatic compensation journals, system-generated accounting entries and internal technical operations do not count separately. Cancellation does not refund an already consumed Trial transaction. A separate, user-originated posted reversal or adjustment counts if it is itself an independent business transaction. Enforce the 100-transaction limit atomically under concurrency. Never double count the same transaction through its stock, invoice and ledger effects. Keep this consistent with the previously approved Phase 3.8D X8 decision. Note: Consistent with SRS 15.6 and with X8 of Phase 3.8D (D-191). Imports of opening data are not named by the owner; the Phase 4.2 plan states its reading for review. | none as a decision; 4.2 implements the counter |
| OD-13 | APPROVED | Cheque intermediate entries and legislation | Which intermediate entries and returned-cheque settlements apply? | SRS 11.2: 'according to company policy and applicable legislation'. | The rule is a per-company configurable policy (intermediate accounts, return handling) validated against the chart, with a default set of accounts; no legislation-specific rule is hard-coded. Chart templates already reserve cheque accounts for the Cheques module. | none (3.19 designs the policy settings) |
| OD-14 | DEFAULT | Risk classes for approval policies | Which risk classifications may conditions use? | SRS 4.3 (type, value, branch, risk); the conditions already built in 3.2C (type, amount, branch, manual rate override, soft-closed period, year-end class); risk events named elsewhere in the SRS: price/discount override (8.2), margin below minimum (8.3), negative-stock exception (9.4), back-dated posting (9.5), credit limit exceeded (7.1). | Default (an interpretation of SRS 4.3): each module adds the risk conditions its SRS clauses name, using the existing ordered-stage policy engine; other classes are added only by a decision record. | none |
| T-1 | DECIDED | State naming when stock is done but the journal is a pending draft | ARCHITECTURE 7 forbids writing 'Posted' on an entry that is not posted, while SRS 7.4 allows an explicit accounting-pending state. | SRS 7.4, 19.7; ARCHITECTURE 7 (document state, stock effect and accounting effect are separate states). | DECIDED by the owner on 2026-11-21 (D-216 in docs/DECISIONS.md). Owner text: Use separate document execution and accounting states. Never label an operation financially posted while its journal is pending. Note: The exact state names are a technical choice under D-048; the word "posted" belongs to the journal and the accounting state only. | none |
| T-2 | DECIDED | Counted unit of the Trial limit | Same question as OD-12 seen from SRS 15.6 versus the separated state tracks. | See OD-12. | DECIDED by the owner on 2026-11-21 (D-215 in docs/DECISIONS.md). Owner text: APPROVED: Count each unique, user-originated posted business transaction once at its first successful posting. Draft, submitted and unposted documents do not count. Internal replay epochs, automatic compensation journals, system-generated accounting entries and internal technical operations do not count separately. Cancellation does not refund an already consumed Trial transaction. A separate, user-originated posted reversal or adjustment counts if it is itself an independent business transaction. Enforce the 100-transaction limit atomically under concurrency. Never double count the same transaction through its stock, invoice and ledger effects. Keep this consistent with the previously approved Phase 3.8D X8 decision. Note: Decided together with OD-12. | none as a decision; 4.2 implements the counter |
| T-3 | APPROVED | Production key provisioning for import files | Open item recorded after Phase 3.2D. | docs/ROADMAP.md (previous) and docs/PHASE-3.2D.md. | Scheduled in Phase 3.12 (shared key management with attachments) and must be complete before production use of imports. | 3.12 |
| T-4 | APPROVED | Cost-of-sales statement before inventory data | Statement availability. | REPORTING-REQUIREMENTS 1 row 10. | Reported as 'not applicable', never zero, until inventory data exists; activated in 3.8E. | none |

Until an OPEN item is decided, only the blocked slice waits; unaffected work continues and the blocker is reported with the work preserved. No two approved requirements were found that contradict each other.

## Autonomous-development readiness
See `docs/RELEASE1-DEPENDENCIES.md` ("Autonomous workflow readiness") for the gaps found, the added verification milestones (VM-1 to VM-8) and Phase 4.0.

---

# Appendix A — carried-over notes recorded before this audit
The text below is preserved from the previous roadmap so that no earlier decision is lost. Its status columns are superseded by "Delivered" above and by `docs/RELEASE1-TRACEABILITY.md`; the notes themselves still apply.

## Owner-approved reporting and Excel requirements (2026-11-14)
Twelve mandatory Release 1 reporting requirements (inventory movement, stocktaking/valuation as of a date, customer statement, cash movement, invoice movement, daily transactions, profitability, General Ledger and Trial Balance completion, financial statements, flexible Excel import/export, shared standards) are recorded, scheduled by existing phase or source module, and given acceptance criteria in `docs/REPORTING-REQUIREMENTS.md`. Ledger-based reports and the shared export engine belong to Phase 3.3; operational reports are delivered with the phase of their source module (inventory, sales, purchases, receivables/payables, cash); reusable import mapping templates are delivered with the first operational import adapter. None is implemented by this entry; existing basic reports (CSV trial balance and general ledger) are not counted as complete.

## Remaining Release 1 requirements after Phase 3.2C (NOT complete; none is implemented in 3.2B or 3.2C)
| Item | State |
|---|---|
| Cost-center allocation policy: per-account requirement, optional branch eligibility, cost-center-scoped access and the exact carry of cost-center balances into opening balances are DONE in 3.2C; a role-assignment screen for cost-center scope remains open | partly done (3.2C) |
| Risk-based and ordered multi-level approval policies | done in 3.2C S2 (conditions: type, amount, branch, manual rate override, soft-closed period, year-end class; ordered stages; other risk classifications need an owner decision) |
| Year-end closing entries and opening-balance carryforward | done in 3.2C S3 and the final review for base-currency balances (mandatory independent approval, no line limit, exact dimension carry); **NOT complete for companies holding foreign-currency balances**: they stay blocked (fail closed) until the FX revaluation / realized and unrealized difference accounting below exists |
| Realized and unrealized foreign-exchange differences | not started (with receivables, payables and banking) |
| Business-type Chart of Accounts templates (3.2A-2) | DONE (merged, PR #20). Remaining dependencies: inventory account mappings and the capitalization of freight-in, purchase returns, rebates and discounts are decided by the Inventory module; customer and supplier control accounts must reconcile with their subledgers and bank accounts with the banking module; cheque accounts and an optional account-extension workflow for existing charts belong to the Cheques module; realized/unrealized FX accounts belong to the FX phase |
| Excel Chart of Accounts import (3.2A-3) | DONE (merged with 3.2D, PR #19) |
| Excel and PDF export of the ledger reports and statements | DONE in Phase 3.3 (pending merge) |
| Visual Report Designer (SRS section 13) | not started (Phase 3.3 provides stable report definitions only) |
| Operational reports in `docs/REPORTING-REQUIREMENTS.md` (inventory, customer statement, cash, invoices, daily transactions, profitability) | not started (need their source modules) |
| Reusable import mapping templates and the opening-balance import adapter (Draft journals through the normal journal approval; import approval never replaces it) | not started (3.2D delivers the framework and the Chart adapter only) |
| Secure production key provisioning for import-file encryption, key rotation (a rewrap procedure exists; the operational runbook and key-directory provisioning on production do not), and backup/recovery of keys and encrypted originals | not started; must be done before production use of imports |
| Report designer (SRS section 13) and PDF export | not started |
| Taxes, sales and purchases, inventory and costing, receivables and payables, cheques, bank reconciliation, recurring documents, legacy migration, licensing, backup and the remaining operational modules (SRS sections 6 to 16) | not started |

Inventory close check: `inventory_valuation_differences` is "not applicable" only while no inventory posting capability or data exists; the inventory phase MUST replace it with a real probe before inventory history can be closed. Posting limitation to respect (3.2C): year-end closing and opening balances refuse any foreign-currency balance-sheet position or foreign-currency-tied account (no FX revaluation or realized/unrealized difference exists yet); a company holding such balances cannot close the year in the application until the FX policy of the receivables, payables and banking phases exists. Cost centers and other analytic dimensions are not carried into opening balances. Business-type templates, Excel imports and Excel/PDF exports are not available.

Rules: one phase at a time; no Warehouse or Fiscal-Period work inside 3.1B; no inter-branch accounting entries or branch financial reports before their accounting modules exist (the branch model must leave room for them).
