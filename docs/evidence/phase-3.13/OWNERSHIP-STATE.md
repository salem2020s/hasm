# Phase 3.13 ownership state (resumable; branch `claude/phase-3.13-owner`, base `48e77c73ea7a30850b77dcd5604057bb05ab79d9` = origin/feature/batch-1-2-cloud, no PR)

Owner: phase-3.13 agent (session session_01JFrf3ZBnAJiwKhccGDcYgQ). Updated 2026-12-16. Sources read: hasm-query phase 3.13, ROADMAP 3.13, PHASE-3.13*.md designs, INTEGRATION-STATUS (grep), roadmap-evidence.json, strategy inventory T-CDF-001..006.
Classes: a executable now; b owner decision; c migration (not authorized); d Codex UI; e Local-reserved.

## Item table
| id | item | class | status | commit / blocker |
|---|---|---|---|---|
| A-1 | S5b Part B same-purchase bonus allocation (OR-18, P1-5): pure `BonusCostAllocator`, inert, unwired, no migration; 23 unit tests | a | DONE (unit run: 23 pass) | 1d22e7a26 |
| A-2 | NC S7 due dates (3.17): `ReceivablesDueAlertSource` (source key `receivable_due`), DI, route filter, contract text, 2 unit tests, 1 PostgreSQL test (NOT RUN, written) | a | DONE (unit pass; PG test compiled only) | see git log |
| B-1 | S5b Part A margin/cost control (exact line cost, approval round, snapshot) | b | OR-12 (owner BIZ), OR-13/OR-9 (sealing = migration), Q-S5b-1, Q-S5b-7. Design says "S5b stays unbuilt until OR-12 answered". Q-S5b-2 (exact-cost engine extension) is routine but NOT done: PricingRequest feeds the snapshot hash, a field change risks the byte-identical Warn-era hash; do it with S5b | 
| B-2 | S4d3-5k COGS refusals lifted (guard f_8b49ace7 replacement) | b + c | OQ-A (D-471; ODP-10 D-529: build and review, no merge before exact owner authorization); migration/guard protected; 5k check doc: conditions 5, 6 not held | 
| B-3 | S4d-8 recovery R3 (re-run, permission `recover`/`resolve`), R4, R5, R7 | b | Q4 permission names (PermissionCatalog protected), Q9, Q10, 5.2 step 6 unverified; R5 stored resolution = migration | 
| B-4 | V-12 rounding reconciliation and recovery mechanism (Release 1 acceptance) | b | Q-ACC-015 / D-351 policy (Q1 B is a policy change); T-CDF-003 owner-blocked | 
| B-5 | S4d-7 tax wiring (+ P1-9 `no_tax_rule` refusal already DONE in TaxResolver) | b + c | OR-10 owner SEC, Syrian tax PENDING-EVIDENCE, migration + second replacement of f_8b49ace7 | 
| B-6 | Activation S4d-8, production registration of types beyond purchase_order (T-CDF-002, -006, T-ACC-002) | b | D-214 / OA-20 owner instruction form; exact-head review per gate | 
| B-7 | NC S4 security notices feed + mark-read | b/c | needs 4.1 S5 INSERT privilege (Phase 4.1), admin permission, notice text catalog; SecurityNoticeService activation gate (D-575) | 
| B-8 | NC adapter for tracking reassignments (approval source) | b | S4b reassignment has NO HTTP route by decision (COORDINATION (i)); an inbox deep link to a non-exposed decide route needs a lead decision first | 
| C-1 | O2-2 evidence M-1, O2-3 guards M-2, O2-7 recognition M-3 (shape 2 / 5i) | c | migrations Class B, individual owner authorization; O2-4 (pair writer), O2-5 probes, O2-6 shape-2 recovery depend on them | 
| C-2 | S3f1 returns quantity guard, S3f2 return valuation binding | c + b | migrations; O-3 owner answer; OQ-5 | 
| C-3 | NC S8 persisted notifications / dismissal history | c | new SQL, separate exact-SQL authorization (A-3) | 
| C-4 | PR 471 follow-up L-3 (derived `ub` finding for cancelled recognition journal) | c | changes the S4b SQL single definition (migration) | 
| D-1 | S4d-8 R6 recovery UI, O2-8 evidence/pending reasons/cross-period warning, S6 extensions, NC S5/S6 renderer incl. handling of the new `receivable_due` source and M-1 (every alert rendered as low stock) | d | Codex (UI-MOD) | 
| E-1 | none of 3.13 is in COORDINATION (l) Local reservations (3.21, 3.26, 3.20, reports, 4.4, LB-* are other phases) | e | n/a | 
| X-1 | NC review L-1: "my requests" author filter inside each source list query (cross-cutting, ~10 services, PG tests) | a (deferred, Low) | NOT done: touches many merged Critical-adjacent list queries and needs PostgreSQL runs; schedule as its own slice | 
| X-2 | Enumeration of the "11 not started"/"28" sub-slices (T-CDF-005): the real remaining list is the table above; no further unnamed sub-slice found in PHASE-3.13*.md, S4D plans, O2 design | a (docs) | DONE here | 

## Completion criteria of phase 3.13 and which are met
1. Approved scope slices S1..S6, S3a-e, S4d-1..6, 5b, 5h, 5j, S5a, short close, G7, NC S1-S3/S7 built: MET in code, merged, NOT activated (production registers only purchase_order, no effect).
2. Remaining slices S3f, S4d-7, S4d3-5i/5k, O2-2..7, S4d-8 R3-R7, S5b A, V-12: NOT MET (blocked: b/c above).
3. Activation per D-214 gates with exact-head review and owner instruction: NOT MET (owner).
4. Mandatory PostgreSQL tests pass on the exact head: NOT VERIFIED here (lead runs cloud-validate.sh); unit project: 7710 passed on this head.
=> Phase 3.13 is NOT complete; no class (a) item remains except X-1 (deferred Low) .

## Proposed register edits for the lead (not applied; shared registers are not edited by this agent)
* PostgreSQL registry (protected backend.yml, DP-02 bookkeeping by the lead after validation): add `"NotificationCenterReceivablesDueTests": 1` (class exists, 1 PostgresFact, NOT run by the author).
* docs/api-contracts/notification-center.md already updated here (receivable_due). Tell Codex (T4b renderer) about the new source key.
* INTEGRATION-STATUS / phases.js: record bonus allocator (inert, unwired) and receivable_due source; state counts unchanged otherwise.

## Next concrete action
Lead: independent review of REVIEW-REQUEST-1.md; run cloud-validate.sh for NotificationCenterReceivablesDueTests; decide B-8 and owner items B-1..B-6 via the owner-decision register. Agent: fix findings; if the lead assigns X-1, implement as its own slice.
