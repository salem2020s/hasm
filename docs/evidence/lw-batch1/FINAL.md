# LW-BATCH1 FINAL report

Branch `local/LW-BATCH1`. Nothing pushed, merged or approved by Local; the owner pushes.

## Delivered (validated locally, see VALIDATION.md)
- LW-M15 API/CLI/permission/error-code reference with conformance tests, plus reserve R-1 (ROUTE-INDEX.md, generated, 397 rows; R-3 and R-2 not done).
- LW-M17 open-items export and negative-stock obligation alert source (inert, unmapped).
- LW-M18 M-A enumeration, M-C key-rotation and purge-enablement tests, drill runbook draft.
- LW-M19 M-A control-configuration and reference-data readers (PostgreSQL-tested), fail-closed analysis runner and inert endpoint; M-B closing-rate source/independent confirmation (in-memory); M-C reservations model (gate OFF, in-memory).
- LW-M20 M-A traceability refresh copy and M-B V-7 gap spec (evidence only).
- LW-M16 M-A contract-sufficiency audit.

## Continuation of 2026-12-15 (lead unlocks)
- LW-M15 R-2 glossary done (`docs/api-reference/GLOSSARY.md`, no human Arabic sign-off claimed, Q-UI-001/002 open); R-3 request-field tables: one group file (cash-accounts) done, the other 38 not done (optional reserve, recorded open).
- LW-M18 M-B delivered as evidence: `lw-m18/T-QA-003-INVARIANTS-MATRIX.md` (8 invariants, 10 scenarios, gaps G-1..G-8) with a conformance test; final acceptance owner-reserved.
- LW-M20 M-C delivered as procedure and pin: `lw-m20/T-QA-006-DRILLS.md`, pin test 8/8; reference PG classes 2/2 and 3/3. No drill executed.

## Status on the refreshed base a7bcfa4e (2026-12-15): NOT COMPLETE
The earlier completion claim (commit 53594e6b7) was PREMATURE and is withdrawn (management ruling): N-22/N-25 were deferred effort, not dependency blocks, and LW-M28/M29 are authorized for the D-214 test-only composition. Work resumed; see STATE.md and NEEDS.md (N-21, N-22, N-25, N-26 reconciled). D-637 corrected: `company.allocations.allocate` only prepares/requests; approval is fail-closed through `IAllocationApprovalAuthority` (production default denies). Added since: LW-M28 M-A cost-of-sales derivation, LW-M28 M-B first D-214 test-composition PG scenario (2/2), LW-M23 M-E settlement planner (6/6). The older sections of this file that call M21..M29 blocked by N-11/N-12/N-13 are STALE.

Reconciled 2026-12-15 (HEAD d7797bc9c; METRICS.md has the per-milestone table, V2-HANDOVER.md the facts for the next planner): R-3 is 39 of 39 (request-field sections, ReferenceConformance 12/12); LW-M16 is 12 of 12 screens (movement report added, N-18 resolved); LW-M22 M-D and M-F pure rules exist; LW-M23 M-C, M-D, M-E exist; LW-M26 has six read-only screens; LW-M28 has M-A and D-214 scenarios as LOCAL EVIDENCE only (not delivery). The lines below that say LW-M22/M23/M28 are blocked or not started are STALE where they conflict. Remaining blocked items and their exact artifacts are in CLOUD-DEPENDENCIES-CONSOLIDATED.md.

Delivered on the new base:
- Intake fixes M-1..M-4 and R-1..R-4 (permission/error/route references, closing-rate confirmation workflow, migration reader fixes); LW-M20 M-E/M-F Linux deploy files + 23 pin tests (shell test NOT RUN).
- LW-M16: 11 of 12 report screens (numbering register/continuity, statement (gated), ageing export, clearing balance, commercial reconciliation, stock valuation export, cheque report, daily transactions, document flow, tracking reports, operational reports, bank reconciliation report); movement report BLOCKED (N-18).
- LW-M21: M-D inert allocation write seam (closed gate, 4 unmapped routes, contract `lw-allocation-writes.md`); M-B contract currency check; M-C PG results; M-A BLOCKED (N-26).
- LW-M23 M-C inert cheque register write seam (closed gate); the rest of M22/M23 BLOCKED (N-15, N-25).
- LW-M25 M-A scheduler sweep + in-memory lease; M-B..D BLOCKED (N-24).
- LW-M26 read-only allocation panel; LW-M27 cheque-due alert view; the shell/designer remainder BLOCKED (N-19, N-20).
- LW-M24 BLOCKED (N-23); LW-M28/M29 BLOCKED (N-21).

Validation seen: unit 6135/6135, Api 458/458, targeted vitest 71/71, typecheck clean, PG wrapper classes (see VALIDATION.md) all executed == expected with 0 skipped. Whole web frontend suite: 4 known failures (3 await Cloud registration of texts/codes, 1 timing). NOT run: Playwright, geometry, screenshots, frontend build, Linux shell test, Windows, hosted CI. No human Arabic sign-off (Q-UI-001/002 OPEN). No gate opened, nothing wired, no schema, no push.

## Blocked (recorded in NEEDS.md)
N-2..N-26 (N-7 and N-17 resolved). Historical summary: LW-M16 screens (no LEAD-UNLOCK); LW-M20 M-D..G (P-12, Linux confirmation, P-21); LW-M21..M25 (no Cloud prerequisites in the base: permission codes, migrations after 0075, route mapping); LW-M26/M27 (backends not on base; frontend packages unverified); LW-M28/M29 (P-13, no instruction).

## Owner/Cloud action list
Requests are in `lw-m15..lw-m20/` (WIRING-REQUEST, PERMISSION-NOTES, PG-REGISTRY-REQUEST, MIGRATION-REQUEST-1/2, CLOUD-REQUESTS). Open owner questions: PHASE-3.18-OPEN-QUESTIONS 1-5, reservations Q-R1..Q-R9, M2b OQ-1/OQ-2.

## Not claimed
No CI, hosted, Windows, Linux, Playwright or professional-accounting validation. No accounting rule decided; D-214 gates untouched; nothing wired.
