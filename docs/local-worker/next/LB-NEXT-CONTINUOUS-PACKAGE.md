# Local continuous backend package LB-NEXT — ChatGPT allocation proposal

Numbering update (Cloud D-668 proposal, integration evidence acf491e09250b84b47e0a44cca5d2a220d8344b2): 0077 report designer, 0078 reservations, 0079 recurring templates, 0080 PA-3, 0081 FX rates, 0082 audit index. The former numbers in historical source document filenames may remain; identify migrations by semantic identity and final reviewed hashes. Renumbering and header cleanup are not migration authorization. Await regenerated r5, independent equivalence review, required validation and exact owner approvals. No old hashes carry forward.

Assessment base: 70d0b3fc98ec2a7827289588e0e4da7087d1b221 (feature/batch-1-2-cloud, observed 2026-12-15).
Previous Local delivery: local/lb-launch @ 3a9ee7f01521c1ef096f66258133485b8319a067.
Status: PREPARED BACKLOG, NOT A LAUNCH PIN. No owner migration authorization, exclusive reservation, final executable allowlist, or protected-file permission is granted by this document. Cloud retains the lead confirmation/review/merge authority in docs/LOCAL-WORKER-ALLOCATION.md. ChatGPT prepares the work package and runtime; Cloud only confirms reservation conflicts and records the final admission. Do not assign the lead a second planning project.

## Objective
One consolidated, production-first assignment, not a series of per-phase launches. Include all independently runnable production slices in the final admission. The worker plans, implements, tests, commits, fixes defects and advances to the next eligible slice without routine owner prompts. No repetition of LB-1/2/3: Cloud independently reviews and integrates that delivered code. No new UI/UX design, frontend work only if separately approved design and exact screen scope are admitted.

## Phase queue (conditional; estimates from BATCH-1-PLAN, not runtime promises)
| ID | Production scope | Admission dependencies | Reference estimate |
|---|---|---|---:|
| P-REC | 3.21 T-PRT-002 durable recurring template service, scheduler/run ledger, pause/skip, retry, approval policy | 0079 authorized and available on trusted development base; D-634 D4/D-637/D-663 decisions reconciled; hosting and activation Cloud | 20 h |
| P-RPT | 3.25 T-RPT-006 durable report designer store, validation, versioning and read/write service | 0077 authorized and available on trusted development base; approved catalog/contract; route mapping Cloud | 24 h |
| P-RES | 3.8C T-INV-003 reservation store and remaining service components | 0078 and applicable R-CAT-1 exact authorizations, D-662/D-665/D-667; no overlap with already delivered Q-R7 SQL store; protected posting guard Cloud | 10 h |
| P-FXS | 3.18 T-FX-001 rate source, confirmation and classification services | 0081 authorized and available; final accounting and DB review; OA-21 codes only if separately approved; unsupported exchangeability remains fail-closed | 12 h |
| P-PUR | 3.15 T-PUR-001/002 remaining S6-S12 supplier-invoice clearing, matching, return/landed-cost components | 0076 delta-8 exact authorization and validated base, approved purchasing rules, legal/tax dependencies and exact remaining slices verified; no posting activation | 54 h |
| P-SAL | 3.16 T-SAL-001/002/004 remaining delivery/invoice/return and tracked-line components | P-PUR dependencies and approved type registration/sign/side, CW-5 contract, D-634/D-640; no posting activation | 46 h |
| P-QA | T-QA-003 uncovered SRS 19 invariants with concurrency | no migration needed for existing schema; final exact test path reservation and gap audit; never invent production activation | 24 h |

Reference total = 190 human-equivalent backlog hours before subtracting delivered or Cloud-owned work. Do not present as actual remaining hours or AI duration. None of the gated rows is currently READY by this document. P-QA is the known migration-free reserve, not a substitute for a large production package.

## Acceptance and scope templates
P-REC: candidate source family Hasm.Infrastructure/Recurring; exact files and tests to be verified against final base. Build durable version/concurrency checks, tenant isolation, restart/retry idempotency, lease exclusivity, pause vs skip, run outcome and approval behaviour from approved requirements. Tests cover two workers competing for the same occurrence, retries and failure atomicity; no automatic posting without separately admitted authority. Host registration stays Cloud.
P-RPT: candidate source family Hasm.Infrastructure/Reporting/Designer; exact files and tests to be verified. Approved 0077 saved-design/version lifecycle; tenant and role boundaries, optimistic revision, immutable historical versions, fail closed on unsupported query/design features. Test validation, concurrent revision, isolation, no unauthorized report data. No arbitrary SQL, new permission codes, presets, or UI design.
P-RES: candidate source family Hasm.Infrastructure/Inventory (exact subset NOT YET VERIFIED); do not duplicate existing reservation-resolution code. Follow D-667 atomicity and 0078 contract, expiry, branch/warehouse scope, existing position-lock convention, idempotency and stale selection. Real PostgreSQL facts and mutation tests; no protected costing guard modification, no new accounting semantics.
P-FXS: candidate source family Hasm.Infrastructure/Ledger (exact subset NOT YET VERIFIED). Implement only rate-source/confirmation/classification slices specified in docs/PHASE-3.18.md and approved 0081. Test actor separation, immutable decision evidence, supersede lineage, kind rules, missing or unconfirmed rate refusal and company isolation. Realized settlement/remeasurement/aggregation remain separate gated follow-ons, not assumed in scope.
P-PUR/P-SAL: exact production file lists depend on final authorized chain and the gap audit, not whole directories by default. Implement remaining approved components, tests, explicit requests for integration and unknown legal/accounting rules. Preserve inventory and accounting gates, no new type registration unless separately admitted, no invented fixture or source. Test lineage, retry/idempotency and no duplicate effect, scope and atomicity where supported. Do not claim completion of the full sales/purchasing phase where prerequisites prevent it.
P-QA: candidate new test family tests/integration/Hasm.Database.IntegrationTests/Invariants/** (new); verify existing coverage before assigning. SRS 19 and RELEASE1-ACCEPTANCE C: unique financial/stock effect, immutability, company isolation, closed-period refusal, no approval bypass by scheduler, draft preservation, distinct sales/purchase states, source traceability. Add missing real concurrency facts only on available schema and existing authorized paths. Record production defects instead of changing accounting logic outside reservation. Cloud owns registry and traceability integration.

## Admission checklist (ChatGPT completes before launch)
1. Select exact final reviewed development base and record it; no placeholder migrations in real development base, no unapproved SQL application.
2. Read latest integration, owner approval and review records; bind each executable phase to requirements and exact authorized dependencies. The proposed dense renumbering removes the earlier gap dependency; verify final contiguous 0076–0082 chain, never introduce placeholder production migrations.
3. Reconcile delivered files and active Cloud/Codex work; produce exact write scope, new-only rules, protected exclusions, per-phase acceptance, all test projects/classes. Cloud confirms no overlap and records exclusive reservation/pin. Do not launch merely because a candidate is listed.
4. Prefer a large production queue of the admitted phases; if only QA is admitted, report that honestly and do not call it a full backend package.
5. Owner-side preparation: fetch exact base into Windows as well as WSL, prefetch NuGet, validate test runner and actual available disk/RAM; verify bridge can import a bundle against the base.
6. Runtime contract: one session, unlimited auto-continue, no arbitrary duration/budget cap, no new local subagents or network/push authority. Clean commits and owner-side intake publication; no auto merge/rebase. All review and activation requirements preserved.
7. Completion ledger explicitly uses one row per admitted phase in STATE.md and machine-readable dependency rows in NEEDS.md: | N-1 | exact external blocker | evidence | owner | next action |. BLOCKED-PARTIAL rows cite N-IDs, not prose alone; every request and owner question mapped. Validate before requesting terminal markers. Distinguish locally delivered components from Cloud integration/activation. Never stop solely for routine review if another eligible slice exists; do not loop when all genuinely blocked. Resume only on approved dependency events; if a new base or scope is required, owner prepares a verified workspace transition, never silently merges a live integration branch into the worker.
8. Tests: unit/API via allowed projects; PostgreSQL only scripts/test-pg/local-pg-test.sh with class-exact strict TRX and --expect for new classes; no skip; evidence LOCAL EVIDENCE; Cloud review, registry, hosted CI and merge remain mandatory.

## Source and gate references
- docs/strategy/v4/LOCAL-BACKEND-PHASE-CANDIDATES-2026-12-15.md A/B/C
- docs/strategy/OWNER-UNLOCK-REGISTER-2026-12-15.md G-01..07/OA-01..08/OA-20..21
- docs/strategy/mig/final/company/INDEX.md; CHAIN-ANCHOR-CHECK-2026-12-15.md in same folder
- docs/strategy/BATCH-1-PLAN.md; REMAINING-WORK-INVENTORY.md
- docs/RELEASE1-ACCEPTANCE.md C/D; docs/LOCAL-WORKER-ALLOCATION.md; docs/COORDINATION.md
- docs/PHASE-3.18.md; docs/strategy/v4/CLOUD-V4-FULL-PHASE-RECONCILIATION-2026-12-15.md (frontend excluded unless separately admitted)

No code, migrations, activation, policy or protected files modified. Final allowlist and launch SHA intentionally not issued: outstanding owner gates and current Cloud integration need reconciliation.
