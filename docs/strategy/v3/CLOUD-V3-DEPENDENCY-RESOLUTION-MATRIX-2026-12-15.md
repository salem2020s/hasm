# Cloud V3 dependency resolution matrix (2026-12-15)

Status: Cloud-owned, documentation only. This is Cloud's dependency resolution, NOT V3 planning (ChatGPT owns V3 scope). No V3 document, allowlist or assignment is changed; nothing here authorizes SQL, a protected-file change or an accounting decision. Base: `origin/feature/batch-1-2-cloud` @ 245816c6d5df (non-PR integration branch).

Sources actually read: `origin/local/LW-V3:docs/evidence/lw-v3/NEEDS.md` (N-1..N-5 only), `origin/feature/local-v3-continuous:docs/local-worker/v3/V3-CLOUD-REQUIREMENTS.md` and `V3-DEPENDENCY-MATRIX.md`, `docs/strategy/v3/CLOUD-V3-RECONCILIATION-2026-12-15.md`, `docs/strategy/BATCH-2-PLAN.md`, the repository tree. Local commit d4813953c is not pushed and was not used. Statuses: EXISTS / EXISTS-INERT / CAN-IMPLEMENT-INDEPENDENTLY (CIND) / NEEDS-OWNER-APPROVAL (NOA) / BLOCKED-ON-OTHER (BOO).

## A. NEEDS items

| Dependency | What Local needs | Current state on the integration branch (evidence) | Status | Decision | Proposed Cloud work item (files) |
|---|---|---|---|---|---|
| N-1, N-2, N-3 | Restore, shell suite, npm ci | Cleared by the owner per NEEDS.md (pushed file). Not a Cloud dependency. | CLEARED | - | none |
| N-5 | Human AR review, native evidence | Owner/human only; NOT VERIFIED anywhere. | BOO (owner) | - | none |
| N-4a bounded/paged lookup routes per kind + `EntityLookup` adapter | 12 kinds: bankAccount, bankSession, party, branch, warehouse, item, itemGroup, account, costCenter, fiscalYear, document, recurringTemplate | Grep: bounded pages (`search/offset/limit/ids`, default 50, max 500) exist only in `src/backend/Hasm.Api/Company/{PartyEndpoints,PartyRoleEndpoints,InventoryEndpoints,PricingEndpoints,StockBalanceEndpoints,StockDocumentEndpoints,StocktakeEndpoints}.cs` + `ListParameters.cs`. Partly covered: party, item, itemGroup, warehouse (verify per route). No hit for bankAccount, bankSession, branch, account, costCenter, fiscalYear, document, recurringTemplate. `EntityLookup` and `lookupScope` do not occur in `src/frontend` on this branch (Local-side type, not integrated). | PARTIAL: 4 kinds EXISTS (to verify), 8 kinds CIND | none | CW-1: per-kind read-only `GET .../lookup?search&offset&limit&ids` using existing list permissions, in a NEW file `src/backend/Hasm.Api/Company/EntityLookupEndpoints.cs` + tests `tests/integration/Hasm.Api.Tests/Lookup/*`; route registration is a shared file (check `docs/COORDINATION.md` reservations first). New permission codes would need the catalogue (NOA); reuse existing view codes only. Needs the `EntityLookup` contract text from Local. |
| N-4b authorized display labels in row DTOs (flow edges, workbench flags, allocations, clearing byBranch) | Labels in DTOs | DTOs live in LW-V3 reserved or inert code (Lw21 allocation seam, inert, 4 unmapped routes); no check possible for clearing byBranch without Local's DTO list. | BOO (CW-1 contract + Local DTO list) | none | After CW-1: label-resolution helper applying the same per-kind permission; one file per DTO owner. |
| N-4c transport sets `lookupScope` | Frontend transport | Frontend only; `lookupScope` absent on base. | Local-side (reserved path); Cloud supplies the server contract in CW-1 | - | none |
| N-7 reservation release of `tests/integration/Hasm.Api.Tests/Lw21/AllocationEndpointsInertTests.cs` | Release for editing | RELEASED. `17b1bdefa` Merge claude/local-v2-lows2-delta and `58b09f48a` Merge claude/local-v2-lows2 are on the branch; file history `87f2a9df6`, `c65d74c16`, `923fc61d9` (Cloud edits, inert, no routes mapped). Cloud-edited and quiescent. The allowlist row (COORDINATION row 251) lists it as the one overlap. | EXISTS (released) | lead 2026-12-15 | Local must merge the integration branch before touching it; no Cloud item. |
| N-9 UPD-002 contract | Contract for 4.4 install integration | Original NEEDS text unavailable. Verifiable: T-UPD-002 is in `docs/strategy/BATCH-2-PLAN.md` line 84: Batch 2, wave L5, AFTER T-WIN-005, answer Q-UPD-004 (ACCEPTED-APPROVED, D-232/D-233, `batch0/ANSWER-REGISTER.md:218`), unbuilt. Gate: `src/backend/Hasm.Infrastructure/Updates/UpdateApplyReadiness.cs` refuses `Hasm__Update__ApplyEnabled=true` with `update_apply_prerequisites_unbuilt`; exact missing pieces (9): trial_migration_on_copies, preflight_rerun_at_apply, run_retention_restore_provisioning_locks, update_open_marker_in_other_commands, full_health_check, forward_resume_command, rollback_failure_audit, runtime_grants_after_migration, update_commit_and_release. Also "apply ports supplied by 4.5" (T-WIN-005: signed packages, certificate, owner/real-Windows). | EXISTS-INERT (gate) ; contract pieces unbuilt | Q-UPD-004, D-232/233, D-173/175 | Of the 9, items touching only the Updates namespace may be CIND later (tests-first, still gated); T-UPD-002 as a whole BOO T-WIN-005 (needs owner certificate/VM). T-UPD-003 UI contracts BOO T-UPD-002. Local's text of N-9 is "definition not available to Cloud; Local must supply NEEDS.md". |
| N-10 exact non-overlapping E2E paths + approved real-backend runner contract | Paths and runner | Runner as it exists: `scripts/e2e-fullstack/run.sh` (builds backend and bundle, private netns PostgreSQL via `new-test-cluster.sh`, one worker, serial, `--grep`), orchestrator `src/frontend/e2e-fullstack/harness/orchestrate.mjs`, config `src/frontend/playwright.fullstack.config.ts` with `testDir ./e2e-fullstack/specs`, flat files `e2e-001..019-*.spec.ts`, helpers `support.ts`, docs `docs/E2E-FULLSTACK.md`, CI `.github/workflows/e2e-fullstack.yml` (protected, required). | EXISTS (runner); paths CIND | needs owner for any protected change | Proposed new paths (not existing, not on Cloud edit list): `src/frontend/e2e-fullstack/specs/e2e-lwv3-NNN-<topic>.spec.ts`. NOTE: `testDir` is flat and no subdirectory pattern is configured; a `specs/lwv3/` subfolder is picked up by Playwright recursively (default testMatch) so it works without a config change, but then numbering/order by path is `lwv3/` after files at root; confirm with `--list` before adopting. Use only `support.ts` seeding; no new runner, no protected file, no use of PG outside `run.sh`. On the Cloud VM execution only via the wrapper policy (cloud-validate/local-ci). Local's own N-10 text: not available to Cloud. |
| N-11, N-12, N-13 | unknown | Not in any pushed file. | definition not available to Cloud; Local must supply NEEDS.md | - | none |

## B. Cloud prerequisites named in V3-CLOUD-REQUIREMENTS / V3-DEPENDENCY-MATRIX

| Dependency | State (evidence: reconciliation record, branch) | Status | Decision | Proposed Cloud item |
|---|---|---|---|---|
| P0 Local V2 intake | Not started: owner confirmation of refresh missing. | BOO owner | - | Intake review after confirmation. |
| P0 S6 company 0076 | Candidate 8effeff3; delta-4 static APPROVE; validation branch `validation/s6-0076-delta4`; 9 PG case failures being fixed; count reconcile pending. | NOA (exact-hash SQL, D-254 class) | owner SQL authorization | CW-2: fix authored tests, new patch hash, FULL SUITE PASS via cloud-validate. |
| 0077/0083 cheque, 0084 stage, 0085 evidence | Design stubs only. | BOO design input | - | none (not to be invented). |
| 0078 report designer, 0080 recurring | Candidates reviewed; rest on unanswered defaults DP-03, Q-RPT-003/4/5, N-321-1/2, AR-34. | NOA + BOO answers | owner | none until answers. |
| 0079 reservation | Reworked (D3-M1); new Opus delta review running; prior READY void. | NOA | owner exact hash | CW-3: review closure, authorization package r2. |
| 0081 PA3, 0082 FX | FxRateKind delivered (D-646); FXQ-6 code choice open. | NOA | FXQ-6, owner | none. |
| System 0049/0052/0053 | Candidates approved; 0053 needs protected MigrationGuard path (D-661). 0050/0051/0054 stubs; 0055 licence blocked. | NOA (protected) | D-661 | none. |
| 0086 audit index | PREP | NOA | owner | none. |
| 0087 Trial | Blocked | NOA | D-569 | none. |
| Runtime grants (C# `CompanyRuntimePrivileges`) | Not drafted; catalogue work. | NOA (protected/catalogue) | owner | Draft after SQL authorizations. |
| SP-1..8 UI/API contract registration audit | Not done by Cloud. | CIND (read-only audit) | - | CW-4: audit table of actual route/transport/nav/message registrations vs Local's assumptions, `docs/strategy/v3/CLOUD-V3-SP-AUDIT-<date>.md`, docs only. |
| Console RCA | Reliability fix merged `0ed35a524`; cause of IDLE results unverified; needs deployed bytes/transcripts. | BOO owner | - | none. |
| Q-R7 posting guard | Merged `61449c99b`; Opus delta running; `.resolve` permission code needs owner catalogue authorization. | NOA (catalogue) | D-662 | none. |
| Q-ACC-010/011, T-TAX-001, control accounts | Per Batch 0 answers; not reopened. | accounting policy: not Cloud-decidable here | owner | none. |
| D-214 COGS / cash posting (M17, M28/M29) | Per-gate owner approval. | NOA | D-214 | none. |
| D-569 Trial counter (M24) | Blocked. | NOA | D-569 | none. |
| N-27 | `57e33504a` ancestor of integration (verified). | EXISTS | - | none. |
| DF-04 | Not reproducible on Cloud (24/24). | BOO Local measurements | - | none. |
| Linux/update/QA six scope IDs | Needs precise subtask list. | BOO lead/ChatGPT | - | none. |
| Final base build | After P0 closure. | BOO | - | last. |

## C. Recommended order
1. CW-4 SP-1..8 registration audit (docs only; unblocks Local contract choices).
2. CW-1 lookup routes for the 8 missing kinds (new file + tests; needs the `EntityLookup` contract from Local; verify the 4 existing ones first).
3. CW-2 S6 0076 test fixes and FULL SUITE PASS, then CW-3 0079 review closure; the SQL authorizations stay with the owner.
4. N-10: adopt the `src/frontend/e2e-fullstack/specs/` additions after `--list` confirms pickup; no protected change.
5. N-9 / T-UPD-002: wait for T-WIN-005 and owner certificate/VM; pre-work limited to the 9 readiness items, behind the existing gate.
6. Intake and final base build after owner confirmation.

Limits: every CW item avoids V3-reserved paths (COORDINATION rows 250/251, 217 continuous-allowlist entries); each must re-check the reservation list before starting. No migration, protected file or accounting rule is touched by this document.
