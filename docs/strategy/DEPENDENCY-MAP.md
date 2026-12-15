# Dependency map of the remaining work

ANSWERED (canonical): DP-04/05/14 = Q-MIG-001/002/003 ACCEPTED-CONDITIONAL; Q-R1..Q-R9 = Q-INV-005 APPROVED, Q-INV-006 ACCEPTED-CONDITIONAL (D-646), Q-INV-002; Q-FX-001/002 APPROVED, Q-FX-004/005/008 per register (Q-FX-003/006 stay OPEN); Q-CASH-004/5/6 ACCEPTED-CONDITIONAL; Q-SAL-001 APPROVED (D-634, D-637, D-640, D-646, OWNER-CONSOLIDATED-REQUEST.md reconciliation table), see QUESTION-REGISTER.md; this document's OPEN label is stale.


Status: documentation only; analysis input for the two-batch strategy. Basis `origin/main` `bdaf9a99` (see `REMAINING-WORK-INVENTORY.md` for the task list, ids and evidence). Labels as in the inventory: VERIFIED(source), ESTIMATE, PROPOSED, UNVERIFIED. The edges below are my reading of the tasks' definitions of completion, of `tools/roadmap/phases.js` prerequisites, of the owner decision package and of the code (for example `Program.cs` pins); they are PROPOSED edges, each recorded with a type so the lead can challenge them. 158 task-to-task edges, 25 owner-decision gates (DP-01..DP-25) and 58 Batch-0 placeholder gates are listed.

## 1. Edge types

| Code | Type | Meaning |
|---|---|---|
| F | functional | the dependent task cannot be completed without the prerequisite's behaviour |
| T | technical | needs a technical artefact of the prerequisite (service path, port, host) |
| D | database / migration order | numbers or schema of the prerequisite must exist first (migrations are contiguous per database; the loader refuses gaps, `CLAUDE.md`) |
| A | accounting | accounting semantics must be settled/implemented first |
| P | API contract | a contract document must exist before dependent work (UI or consumer) |
| S | security | needs a security result (review, protected diff, remediation) |
| FB | frontend to backend | UI unit needs the backend API; can start against the contract with mocks, completes against real routes |
| SC | shared component | `packages/ui` shared component needed (none is a new blocker today: the shared `Combobox`, `Pagination`, `DataTable`, `Tabs` exist; UI tasks reuse them) |
| ACT | activation order | an activation gate opens only after the prerequisite gate is open and its review record exists |
| V | validation | acceptance or evidence needs the prerequisite to be complete and merged |
| Q | Batch-0 answer / owner decision | the task's scope or SQL waits for an answer (listed separately in section 6) |

"Start" versus "complete": F, T, D, A, S, P and ACT edges block the START of the dependent's real work in the startability analysis of the batch plans (design, in-memory ports and tests can still proceed, as the five delivered Local packages did); FB, V and Q edges block completion or evidence, not the start.

## 2. Clusters

| Cluster | Content | Tasks | Realistic hours |
|---|---|---|---|
| CORE | accounting-critical financial, commercial and inventory chain: 3.8C/D/E, 3.12, 3.13, 3.14, 3.15, 3.16, 3.17, 3.18, 3.19, 3.20, 3.22, 3.27, activation program D-214, permission/integration lanes (T-SAL-004 and T-CASH-008 added) | 66 | 892 |
| SURF | consumer surface that was delivered ahead of the core by Local packages (LW-M6, M12, M13, M14): reports, designer, print, recurring, API reference, E2E and invariant tests, diagnostics | 14 | 273 |
| PLAT | platform, security and delivery: identity 4.1, security 5.2, licensing 4.2, backup 4.3, updates 4.4, installer 4.5 (Windows standalone and server), Linux server, offline drafts 4.7, shared migration register | 41 | 508 |
| UI | UI/UX and design fidelity (4.8) and all screens (T-UI-008 access administration and T-UI-009 shared component requests added) | 9 | 352 |
| REL | validation, performance, documentation, native evidence, release acceptance (5.1, 5.3) | 13 | 322 |

Number of edges between clusters (row depends on column; VERIFIED count from the task data):

| depends on > / dependent v | CORE | SURF | PLAT | UI | REL |
|---|---|---|---|---|---|
| CORE | 67 | 0 | 3 | 0 | 0 , UI-009(B2) , RPT-007(B1) |
| SURF | 8 | 3 | 3 | 0 | 0 |
| PLAT | 3 | 0 | 35 | 0 | 0 |
| UI | 12 | 4 | 3 | 7 | 0 |
| REL | 2 | 4 | 8 | 1 | 11 , CASH-008(B1), UI-008(B2) , SAL-004(B1) |

Layer 0 and startability are computed strictly in the plans (Q and ACT edges block a start). Reading (recomputed from the matrix above after the 16 new edges; the earlier prose used other numbers): CORE depends on itself 67 times and on PLAT 3 times (protected diffs, licensing hook, migration register); SURF depends on CORE 8 times (wiring, permission codes, migrations) and on itself 3 times; PLAT depends on CORE 3 times; UI depends on CORE 12, SURF 4, PLAT 3 times (contracts) and on itself 7 times (all screens wait for the shared component requests of T-UI-009); REL depends on PLAT 8 times, SURF 4, CORE 2 and UI 1. This is why `ASSIGNMENT-RECOMMENDATION.md` proposes the cut {CORE, SURF} versus {PLAT, UI, REL}. Executing environment is separate from the cluster: `ALLOCATION-V2.md` puts T-UI-002..006 in the Local queue.

```mermaid
flowchart LR
  CORE["CORE: financial and commercial core (66 tasks)"]
  SURF["SURF: reporting/documents/ops surface (14)"]
  PLAT["PLAT: identity, security, licensing, backup, updates, installer, Linux (41)"]
  UI["UI: screens and fidelity (9)"]
  REL["REL: validation and release (13)"]
  SURF -- "8 edges: wiring, codes, migrations" --> CORE
  PLAT -- "3 edges: Trial counter, offline drafts, migration order" --> CORE
  CORE -- "3 edges: protected diffs, licensing hook, migration register" --> PLAT
  UI -- "12 contract edges" --> CORE
  UI -- "4" --> SURF
  UI -- "3" --> PLAT
  REL -- "8" --> PLAT
  REL -- "4" --> SURF
  REL -- "2" --> CORE
```

(The arrow points from the dependent to its prerequisite.)

## 3. Layered view (longest chain of task-to-task edges; layer 0 has no prerequisite task)

Layers are computed over all 174 edges (158 plus 16 added after the Batch 0 reconciliation; the new tasks sit at layers: T-UI-009 0, T-CASH-008 1, T-UI-008 1, T-SAL-004 2, T-RPT-007 3; no existing task changes layer) (VERIFIED by script: no cycle remains; three cycles were found and removed while building the map: 3.13 effect slices versus activation, allocation posting versus FX settlement difference, inter-branch settlement versus its activation gate). Maximum depth is 8 (9 layers).

| Layer | Tasks (batch) |
|---|---|
| 0 | CDF-001(B1), CDF-004(B1), CDF-005(B1), ACC-009(B2), INV-001(B1), INV-003(B1), INV-005(B1), PUR-001(B1), TAX-001(B1), AR-004(B1), AR-005(B1), FX-001(B1), CASH-001(B1), MIG-001(B1), ACC-010(B1), ADM-001(B1), ADM-002(B2), ADM-007(B1), ADM-008(B1), ADM-004(B1), ADM-005(B1), RPT-002(B1), QA-003(B1), IDN-002(B2), IDN-003(B2), IDN-004(B2), IDN-005(B2), SEC-001(B2), SEC-004(B2), SEC-005(B2), LIC-001(B2), LIC-004(B2), UPD-001(B2), WIN-007(B2), WIN-010(B2), SEC-006(B2), LNX-001(B2), QA-005(B2), QA-008(B2), QA-010(B2), UI-001(B2) |
| 1 | CDF-002(B1), CDF-003(B1), INV-006(B1), PUR-002(B1), SAL-001(B1), AR-001(B1), AR-006(B1), AR-007(B1), CASH-002(B1), CASH-007(B1), MIG-002(B1), ADM-003(B1), RPT-003(B1), RPT-004(B1), RPT-005(B1), RPT-006(B1), PRT-001(B1), PRT-002(B1), IDN-001(B2), IDN-006(B2), LIC-002(B2), LIC-006(B2), BKP-001(B2), WIN-001(B2), WIN-008(B2), LNX-002(B2), LNX-003(B2), LNX-004(B2), QA-011(B2) |
| 2 | ACC-001(B1), ACC-007(B1), INV-007(B1), SAL-002(B1), SAL-003(B1), AR-002(B1), AR-003(B1), CASH-006(B1), MIG-004(B1), MIG-005(B1), MIG-006(B1), MIG-009(B1), RPT-001(B1), PRT-003(B1), QA-001(B1), BKP-002(B2), WIN-002(B2), QA-006(B2), UI-003(B2) |
| 3 | CDF-006(B1), ACC-002(B1), ACC-005(B1), ACC-008(B1), INV-002(B1), INV-008(B1), INV-009(B1), FX-002(B1), CASH-003(B1), MIG-003(B1), ADM-006(B1), LIC-003(B2), WIN-003(B2), WIN-006(B2), DSK-001(B2), UI-002(B2), UI-004(B2) |
| 4 | ACC-003(B1), ACC-004(B1), INV-004(B1), INV-010(B1), FX-003(B1), CASH-004(B1), CASH-005(B1), MIG-007(B1), QA-002(B1), SEC-002(B2), SEC-003(B2), LIC-005(B2), WIN-004(B2), WIN-005(B2), WIN-011(B2), DSK-002(B2) |
| 5 | ACC-006(B1), FX-004(B1), MIG-008(B1), UPD-002(B2), WIN-009(B2), DSK-003(B2), QA-004(B2), QA-007(B2), UI-005(B2), UI-006(B2) |
| 6 | BKP-003(B2), UPD-003(B2), LNX-005(B2) |
| 7 | LNX-006(B2), UI-007(B2) |
| 8 | QA-009(B2) |

## 4. Critical paths

By effort (sum of realistic hours along the longest hour-weighted chain; ESTIMATE):

1. Platform chain, 202 h of agent work, plus the owner's calendar time: `T-WIN-010` (E4-S1 answers, owner) to `T-WIN-001` (E5 keys) to `T-WIN-002` (E6 wizard) to `T-WIN-003` (E7 PostgreSQL) to `T-WIN-005` (E9 signed packages, upgrade tests) to `T-WIN-009` (V-1/V-2/V-4 on a real Windows host, owner VM) to `T-BKP-003` (backup acceptance G.1 to G.4) to `T-QA-009` (acceptance record). Second chain of equal depth: `T-WIN-005` to `T-UPD-002` (update install integration) to `T-LNX-005` to `T-LNX-006` to `T-QA-009`.
2. Accounting chain, 138 h: `T-PUR-001` (S6 register: exact SQL) to `T-SAL-001` to `T-AR-003` to `T-CASH-003` to `T-CASH-004` (cheque entries, R-01/D-550 evidence) to `T-ACC-006` to `T-ACC-008` (consolidated activation instruction) to `T-QA-002` (scenarios 21.1 to 21.7) to `T-QA-009`.
3. Receivables and FX chain, 74 h: `T-ADM-001` (codes) to `T-AR-001` to `T-AR-002` (allocation posting) to `T-FX-002` to `T-FX-003` to `T-FX-004`.
4. Licensing chain (calendar-critical, not hour-heavy): `T-LIC-001` (D-569 remediation and independent exact-head re-review, 40 h Opus) to `T-LIC-002` (exact-SQL cycle) to `T-LIC-003` (L5 and Trial counter; needs posting gate `T-ACC-001`) to `T-WIN-004` (wizard licensing step) and to `T-MIG-007`.

5. Local UI chain (added with ALLOCATION-V2; not hour-heavy): shared component requests `T-UI-009` (Cloud, 16 h) > `T-UI-002..006` (Local, directly on the approved Revision 5 system and shared `packages/ui`,) each after its backend of BATCH-1 (contract-first against `docs/api-contracts/*`, real-backend E2E after wiring); Cloud runs the Playwright geometry/screenshot gates on the pushed head; design is by reusable page patterns (document editor, transaction screen, data table, master-data form, report, settings/admin page, dialog), per-screen design only for genuinely new workflows (report/print designers, bank-reconciliation matching, FX revaluation preview, wizards, approval inbox). This chain is not on the critical path: the Cloud lane and the owner cycles are.

By calendar the dominant constraints are not agent hours but owner cycles: the exact-SQL authorizations (`T-MIG-001`, `T-PUR-001`, `T-LIC-002`, `T-IDN-001`, `T-BKP-001`, `T-FX-001`, `T-CASH-001`, `T-PRT-002`, `T-RPT-006`, `T-DSK-001`, plus the preset migration of `T-ADM-001`), the owner's Windows runs (`T-WIN-008`, `T-WIN-009`), the specialist engagement (`T-ACC-009`, DP-22) and the final acceptance (`T-QA-009`). The audit's critical-chain estimate (about 23 days realistic, 13 optimistic, 47 conservative; audit section 12.1) applies unchanged in nature.

## 5. Edge table (task to task)

| # | From (dependent) | To (prerequisite) | Type | Cross-batch |
|---|---|---|---|---|
| 1 | T-CDF-002 (B1) | T-CDF-001 (B1) | F functional | no |
| 2 | T-CDF-003 (B1) | T-CDF-001 (B1) | A accounting | no |
| 3 | T-CDF-006 (B1) | T-CDF-002 (B1) | ACT activation | no |
| 4 | T-CDF-006 (B1) | T-PUR-002 (B1) | F functional | no |
| 5 | T-CDF-006 (B1) | T-SAL-003 (B1) | F functional | no |
| 6 | T-ACC-001 (B1) | T-CASH-002 (B1) | F functional | no |
| 7 | T-ACC-002 (B1) | T-CDF-002 (B1) | ACT activation | no |
| 8 | T-ACC-002 (B1) | T-ACC-001 (B1) | ACT activation | no |
| 9 | T-ACC-003 (B1) | T-PUR-002 (B1) | ACT activation | no |
| 10 | T-ACC-003 (B1) | T-ACC-002 (B1) | ACT activation | no |
| 11 | T-ACC-004 (B1) | T-SAL-003 (B1) | ACT activation | no |
| 12 | T-ACC-004 (B1) | T-ACC-002 (B1) | ACT activation | no |
| 13 | T-ACC-005 (B1) | T-AR-002 (B1) | ACT activation | no |
| 14 | T-ACC-005 (B1) | T-ACC-001 (B1) | ACT activation | no |
| 15 | T-ACC-006 (B1) | T-CASH-004 (B1) | ACT activation | no |
| 16 | T-ACC-007 (B1) | T-AR-006 (B1) | ACT activation | no |
| 17 | T-ACC-008 (B1) | T-ACC-001 (B1) | ACT activation | no |
| 18 | T-ACC-008 (B1) | T-ACC-007 (B1) | ACT activation | no |
| 19 | T-INV-002 (B1) | T-SAL-002 (B1) | F functional | no |
| 20 | T-INV-004 (B1) | T-ACC-002 (B1) | ACT activation | no |
| 21 | T-INV-006 (B1) | T-INV-005 (B1) | T technical | no |
| 22 | T-INV-007 (B1) | T-INV-005 (B1) | T technical | no |
| 23 | T-INV-007 (B1) | T-INV-006 (B1) | T technical | no |
| 24 | T-INV-008 (B1) | T-INV-007 (B1) | F functional | no |
| 25 | T-INV-009 (B1) | T-INV-007 (B1) | F functional | no |
| 26 | T-INV-009 (B1) | T-SEC-001 (B2) | S security | YES |
| 27 | T-INV-010 (B1) | T-ACC-002 (B1) | A accounting | no |
| 28 | T-PUR-002 (B1) | T-PUR-001 (B1) | D database/migration order | no |
| 29 | T-PUR-002 (B1) | T-TAX-001 (B1) | A accounting | no |
| 30 | T-SAL-001 (B1) | T-PUR-001 (B1) | F functional | no |
| 31 | T-SAL-001 (B1) | T-CDF-005 (B1) | F functional | no |
| 32 | T-SAL-002 (B1) | T-SAL-001 (B1) | F functional | no |
| 33 | T-SAL-003 (B1) | T-SAL-001 (B1) | F functional | no |
| 34 | T-AR-001 (B1) | T-ADM-001 (B1) | Q Batch-0 answer / owner decision | no |
| 35 | T-AR-002 (B1) | T-AR-001 (B1) | F functional | no |
| 36 | T-AR-002 (B1) | T-FX-001 (B1) | D database/migration order | no |
| 37 | T-AR-003 (B1) | T-SAL-001 (B1) | F functional | no |
| 38 | T-AR-006 (B1) | T-AR-005 (B1) | A accounting | no |
| 39 | T-AR-007 (B1) | T-AR-005 (B1) | F functional | no |
| 40 | T-FX-002 (B1) | T-FX-001 (B1) | D database/migration order | no |
| 41 | T-FX-002 (B1) | T-AR-002 (B1) | A accounting | no |
| 42 | T-FX-003 (B1) | T-FX-002 (B1) | A accounting | no |
| 43 | T-FX-004 (B1) | T-FX-003 (B1) | A accounting | no |
| 44 | T-CASH-002 (B1) | T-CASH-001 (B1) | D database/migration order | no |
| 45 | T-CASH-003 (B1) | T-AR-003 (B1) | F functional | no |
| 46 | T-CASH-004 (B1) | T-CASH-003 (B1) | F functional | no |
| 47 | T-CASH-005 (B1) | T-CASH-003 (B1) | F functional | no |
| 48 | T-CASH-006 (B1) | T-CASH-007 (B1) | T technical | no |
| 49 | T-CASH-007 (B1) | T-ADM-001 (B1) | Q Batch-0 answer / owner decision | no |
| 50 | T-MIG-002 (B1) | T-MIG-001 (B1) | D database/migration order | no |
| 51 | T-MIG-003 (B1) | T-MIG-002 (B1) | F functional | no |
| 52 | T-MIG-003 (B1) | T-AR-002 (B1) | A accounting | no |
| 53 | T-MIG-004 (B1) | T-MIG-002 (B1) | F functional | no |
| 54 | T-MIG-005 (B1) | T-MIG-002 (B1) | F functional | no |
| 55 | T-MIG-006 (B1) | T-MIG-002 (B1) | F functional | no |
| 56 | T-MIG-006 (B1) | T-ACC-010 (B1) | F functional | no |
| 57 | T-MIG-007 (B1) | T-LIC-003 (B2) | F functional | YES |
| 58 | T-MIG-008 (B1) | T-MIG-003 (B1) | F functional | no |
| 59 | T-MIG-008 (B1) | T-MIG-004 (B1) | F functional | no |
| 60 | T-MIG-008 (B1) | T-MIG-005 (B1) | F functional | no |
| 61 | T-MIG-008 (B1) | T-MIG-006 (B1) | F functional | no |
| 62 | T-MIG-008 (B1) | T-MIG-007 (B1) | F functional | no |
| 63 | T-MIG-009 (B1) | T-MIG-002 (B1) | F functional | no |
| 64 | T-ADM-003 (B1) | T-ADM-001 (B1) | Q Batch-0 answer / owner decision | no |
| 65 | T-ADM-006 (B1) | T-WIN-002 (B2) | T technical | YES |
| 66 | T-RPT-001 (B1) | T-AR-004 (B1) | F functional | no |
| 67 | T-RPT-001 (B1) | T-SAL-001 (B1) | F functional | no |
| 68 | T-RPT-003 (B1) | T-ADM-001 (B1) | Q Batch-0 answer / owner decision | no |
| 69 | T-RPT-004 (B1) | T-ADM-001 (B1) | Q Batch-0 answer / owner decision | no |
| 70 | T-RPT-005 (B1) | T-FX-001 (B1) | F functional | no |
| 71 | T-RPT-006 (B1) | T-ADM-001 (B1) | Q Batch-0 answer / owner decision | no |
| 72 | T-RPT-006 (B1) | T-ADM-002 (B2) | D database/migration order | YES |
| 73 | T-PRT-001 (B1) | T-ADM-001 (B1) | Q Batch-0 answer / owner decision | no |
| 74 | T-PRT-002 (B1) | T-ADM-002 (B2) | D database/migration order | YES |
| 75 | T-PRT-003 (B1) | T-PRT-001 (B1) | P API contract | no |
| 76 | T-QA-001 (B1) | T-RPT-004 (B1) | T technical | no |
| 77 | T-QA-002 (B1) | T-ACC-008 (B1) | V validation | no |
| 78 | T-IDN-001 (B2) | T-ADM-002 (B2) | D database/migration order | no |
| 79 | T-IDN-001 (B2) | T-SEC-001 (B2) | S security | no |
| 80 | T-IDN-006 (B2) | T-ADM-002 (B2) | D database/migration order | no |
| 81 | T-SEC-002 (B2) | T-LIC-001 (B2) | S security | no |
| 82 | T-SEC-002 (B2) | T-LIC-006 (B2) | S security | no |
| 83 | T-SEC-002 (B2) | T-IDN-001 (B2) | S security | no |
| 84 | T-SEC-002 (B2) | T-ACC-008 (B1) | V validation | YES |
| 85 | T-SEC-003 (B2) | T-WIN-006 (B2) | T technical | no |
| 86 | T-LIC-002 (B2) | T-LIC-001 (B2) | S security | no |
| 87 | T-LIC-002 (B2) | T-ADM-002 (B2) | D database/migration order | no |
| 88 | T-LIC-003 (B2) | T-LIC-002 (B2) | D database/migration order | no |
| 89 | T-LIC-003 (B2) | T-ACC-001 (B1) | F functional | YES |
| 90 | T-LIC-005 (B2) | T-LIC-003 (B2) | F functional | no |
| 91 | T-LIC-006 (B2) | T-LIC-001 (B2) | S security | no |
| 92 | T-BKP-001 (B2) | T-ADM-002 (B2) | D database/migration order | no |
| 93 | T-BKP-002 (B2) | T-IDN-001 (B2) | F functional | no |
| 94 | T-BKP-003 (B2) | T-BKP-001 (B2) | V validation | no |
| 95 | T-BKP-003 (B2) | T-WIN-009 (B2) | V validation | no |
| 96 | T-UPD-002 (B2) | T-WIN-005 (B2) | T technical | no |
| 97 | T-UPD-003 (B2) | T-UPD-002 (B2) | P API contract | no |
| 98 | T-WIN-001 (B2) | T-WIN-010 (B2) | Q Batch-0 answer / owner decision | no |
| 99 | T-WIN-002 (B2) | T-WIN-001 (B2) | F functional | no |
| 100 | T-WIN-003 (B2) | T-WIN-002 (B2) | F functional | no |
| 101 | T-WIN-004 (B2) | T-WIN-002 (B2) | F functional | no |
| 102 | T-WIN-004 (B2) | T-LIC-003 (B2) | F functional | no |
| 103 | T-WIN-005 (B2) | T-UPD-001 (B2) | F functional | no |
| 104 | T-WIN-005 (B2) | T-WIN-003 (B2) | F functional | no |
| 105 | T-WIN-006 (B2) | T-WIN-002 (B2) | F functional | no |
| 106 | T-WIN-008 (B2) | T-SEC-006 (B2) | ACT activation | no |
| 107 | T-WIN-009 (B2) | T-WIN-005 (B2) | V validation | no |
| 108 | T-WIN-009 (B2) | T-WIN-008 (B2) | V validation | no |
| 109 | T-WIN-011 (B2) | T-WIN-003 (B2) | F functional | no |
| 110 | T-WIN-011 (B2) | T-WIN-006 (B2) | F functional | no |
| 111 | T-LNX-002 (B2) | T-LNX-001 (B2) | F functional | no |
| 112 | T-LNX-003 (B2) | T-LNX-001 (B2) | F functional | no |
| 113 | T-LNX-004 (B2) | T-LNX-001 (B2) | F functional | no |
| 114 | T-LNX-005 (B2) | T-LNX-002 (B2) | F functional | no |
| 115 | T-LNX-005 (B2) | T-UPD-002 (B2) | F functional | no |
| 116 | T-LNX-006 (B2) | T-LNX-005 (B2) | V validation | no |
| 117 | T-DSK-001 (B2) | T-AR-002 (B1) | F functional | YES |
| 118 | T-DSK-001 (B2) | T-ADM-002 (B2) | D database/migration order | no |
| 119 | T-DSK-002 (B2) | T-DSK-001 (B2) | P API contract | no |
| 120 | T-DSK-003 (B2) | T-DSK-002 (B2) | F functional | no |
| 121 | T-QA-004 (B2) | T-QA-005 (B2) | T technical | no |
| 122 | T-QA-004 (B2) | T-ACC-004 (B1) | V validation | YES |
| 123 | T-QA-006 (B2) | T-BKP-001 (B2) | V validation | no |
| 124 | T-QA-007 (B2) | T-WIN-005 (B2) | F functional | no |
| 125 | T-QA-007 (B2) | T-LIC-003 (B2) | F functional | no |
| 126 | T-QA-007 (B2) | T-ADM-004 (B1) | F functional | YES |
| 127 | T-QA-009 (B2) | T-QA-007 (B2) | F functional | no |
| 128 | T-QA-009 (B2) | T-SEC-002 (B2) | V validation | no |
| 129 | T-QA-009 (B2) | T-ACC-008 (B1) | V validation | YES |
| 130 | T-QA-009 (B2) | T-QA-001 (B1) | V validation | YES |
| 131 | T-QA-009 (B2) | T-QA-002 (B1) | V validation | YES |
| 132 | T-QA-009 (B2) | T-QA-003 (B1) | V validation | YES |
| 133 | T-QA-009 (B2) | T-QA-006 (B2) | V validation | no |
| 134 | T-QA-009 (B2) | T-QA-004 (B2) | V validation | no |
| 135 | T-QA-009 (B2) | T-QA-008 (B2) | V validation | no |
| 136 | T-QA-009 (B2) | T-WIN-009 (B2) | V validation | no |
| 137 | T-QA-009 (B2) | T-LNX-006 (B2) | V validation | no |
| 138 | T-QA-009 (B2) | T-ACC-009 (B2) | V validation | no |
| 139 | T-QA-009 (B2) | T-BKP-003 (B2) | V validation | no |
| 140 | T-QA-009 (B2) | T-QA-011 (B2) | V validation | no |
| 141 | T-QA-011 (B2) | T-UI-001 (B2) | V validation | no |
| 142 | T-UI-002 (B2) | T-RPT-004 (B1) | FB frontend to backend | YES |
| 143 | T-UI-002 (B2) | T-RPT-001 (B1) | FB frontend to backend | YES |
| 144 | T-UI-003 (B2) | T-RPT-006 (B1) | FB frontend to backend | YES |
| 145 | T-UI-003 (B2) | T-PRT-001 (B1) | FB frontend to backend | YES |
| 146 | T-UI-004 (B2) | T-CASH-006 (B1) | FB frontend to backend | YES |
| 147 | T-UI-004 (B2) | T-PRT-002 (B1) | FB frontend to backend | YES |
| 148 | T-UI-004 (B2) | T-AR-001 (B1) | FB frontend to backend | YES |
| 149 | T-UI-005 (B2) | T-PUR-002 (B1) | FB frontend to backend | YES |
| 150 | T-UI-005 (B2) | T-SAL-003 (B1) | FB frontend to backend | YES |
| 151 | T-UI-005 (B2) | T-CASH-005 (B1) | FB frontend to backend | YES |
| 152 | T-UI-006 (B2) | T-FX-003 (B1) | FB frontend to backend | YES |
| 153 | T-UI-006 (B2) | T-CASH-004 (B1) | FB frontend to backend | YES |
| 154 | T-UI-006 (B2) | T-AR-007 (B1) | FB frontend to backend | YES |
| 155 | T-UI-007 (B2) | T-LIC-003 (B2) | FB frontend to backend | no |
| 156 | T-UI-007 (B2) | T-UPD-003 (B2) | FB frontend to backend | no |
| 157 | T-UI-007 (B2) | T-IDN-006 (B2) | FB frontend to backend | no |
| 158 | T-UI-007 (B2) | T-MIG-008 (B1) | FB frontend to backend | YES |
| 159 | T-SAL-004 (B1) | T-SAL-001 (B1) | F functional | no |
| 160 | T-INV-002 (B1) | T-SAL-004 (B1) | F functional | no |
| 161 | T-UI-005 (B2) | T-SAL-004 (B1) | FB frontend to backend | YES |
| 162 | T-RPT-007 (B1) | T-RPT-001 (B1) | F functional | no |
| 163 | T-RPT-007 (B1) | T-RPT-002 (B1) | F functional | no |
| 164 | T-RPT-007 (B1) | T-ACC-009 (B2) | Q Batch-0 answer / owner decision | YES |
| 165 | T-CASH-008 (B1) | T-ADM-002 (B2) | D database/migration order | YES |
| 166 | T-CASH-005 (B1) | T-CASH-008 (B1) | D database/migration order | no |
| 167 | T-UI-008 (B2) | T-ADM-001 (B1) | FB frontend to backend | YES |
| 168 | T-UI-008 (B2) | T-UI-009 (B2) | F functional | no |
| 169 | T-UI-002 (B2) | T-UI-009 (B2) | F functional | no |
| 170 | T-UI-003 (B2) | T-UI-009 (B2) | F functional | no |
| 171 | T-UI-004 (B2) | T-UI-009 (B2) | F functional | no |
| 172 | T-UI-005 (B2) | T-UI-009 (B2) | F functional | no |
| 173 | T-UI-006 (B2) | T-UI-009 (B2) | F functional | no |
| 174 | T-UI-007 (B2) | T-UI-009 (B2) | F functional | no |

## 6. Owner-decision and Batch-0 gates

### 6.1 Owner decision package items (`DP-nn`, from `OWNER-DECISION-PACKAGE-2026-12-14.md`; the owner's sittings A to E are in that file)

| Decision / evidence item | Gist | Gates tasks (batch) |
|---|---|---|
| DP-01 | LW-M14 view/export permission codes | AR-001 (B1), ADM-001 (B1), ADM-003 (B1), RPT-004 (B1) |
| DP-02 | LW-M12 presets and N-items | CASH-006 (B1), CASH-007 (B1), ADM-001 (B1), RPT-003 (B1), PRT-001 (B1), PRT-002 (B1) |
| DP-03 | LW-M6 report-designer codes | ADM-001 (B1), RPT-003 (B1), RPT-006 (B1) |
| DP-04 | M2b OQ-1 receivable control account | MIG-001 (B1), MIG-003 (B1) |
| DP-05 | M2b OQ-2 preset of company.migration.analyze | MIG-001 (B1), MIG-002 (B1), MIG-009 (B1), ADM-001 (B1) |
| DP-06 | CP-4a Q-CP4a-1..7 purchasing policies | PUR-001 (B1), PUR-002 (B1), TAX-001 (B1) |
| DP-07 | AR-35/P11 clearing mapping and approver | ACC-003 (B1), ACC-007 (B1), PUR-002 (B1), AR-005 (B1) |
| DP-08 | 3.8C OQ-1 expiry-disposal mapping | INV-001 (B1) |
| DP-09 | 3.8D REVALUATION-CONTRACT and Q4 guard | INV-005 (B1), INV-006 (B1), INV-007 (B1), INV-008 (B1), INV-009 (B1) |
| DP-10 | D-595 wiring questions | LIC-003 (B2) |
| DP-11 | D-214 staged posting-gate instruction | ACC-001 (B1), ACC-002 (B1), ACC-003 (B1), ACC-004 (B1), ACC-005 (B1), ACC-006 (B1), ACC-007 (B1), ACC-008 (B1), INV-004 (B1), AR-002 (B1), AR-006 (B1), MIG-008 (B1) |
| DP-12 | 4.1 S5 session-revoke reason (schema + guard) | ADM-002 (B2), IDN-001 (B2), IDN-006 (B2) |
| DP-13 | Licensing SQL (0049/0050, 0076, L4b) | ADM-002 (B2), LIC-001 (B2), LIC-002 (B2), LIC-003 (B2) |
| DP-14 | M2b system migration 0049 exact hash | MIG-001 (B1), ADM-002 (B2) |
| DP-15 | S6 rev6 register SQL exact hash | PUR-001 (B1), ADM-002 (B2) |
| DP-16 | Backup R1/R2 (cutover persistence, operation rows) | ADM-002 (B2), BKP-001 (B2), BKP-002 (B2) |
| DP-17 | Recurring-template and report-designer migrations | ADM-002 (B2), RPT-006 (B1), PRT-002 (B1) |
| DP-18 | Installer exemption patch hash | WIN-008 (B2), SEC-006 (B2) |
| DP-19 | Licensing CI protected patches | LIC-006 (B2) |
| DP-20 | Consolidated protected diffs and label | INV-009 (B1), SEC-001 (B2) |
| DP-21 | Licensing hosting, key custody, signing | LIC-001 (B2), LIC-004 (B2), UPD-001 (B2), WIN-005 (B2) |
| DP-22 | Accounting specialist engagement | ACC-006 (B1), ACC-009 (B2), TAX-001 (B1), FX-001 (B1), CASH-004 (B1), QA-009 (B2) |
| DP-23 | 4.5 E4-S1 installer layout questions | WIN-001 (B2), WIN-002 (B2), WIN-003 (B2), WIN-005 (B2), WIN-006 (B2), WIN-011 (B2), WIN-010 (B2) |
| DP-24 | Linux scope and 5.1 reference environment | ADM-004 (B1), WIN-009 (B2), LNX-001 (B2), LNX-006 (B2), QA-004 (B2) |
| DP-25 | Activations and release-time items | ACC-010 (B1), SEC-004 (B2), BKP-001 (B2), BKP-002 (B2), BKP-003 (B2), QA-009 (B2) |

### 6.2 Batch-0 question ids that replaced the former `Q-<AREA>-TBD` placeholders (reconciled 2026-12-14)

The first draft of this map carried 58 distinct `Q-<AREA>-TBD <text>` placeholders because the Batch-0 register did not exist yet. Each was matched by meaning (and DP id or source named in the task row) to a real question of [`batch0/QUESTION-REGISTER.md`](batch0/QUESTION-REGISTER.md); two questions had no match and were added (Q-ADM-011, Q-UI-005). The mapping is documented in [`RECONCILIATION-LOG.md`](RECONCILIATION-LOG.md) and is a reviewer-checkable proposal, not a decision. The table below lists, for every register question that a placeholder was replaced by, the tasks that depend on it.

| Batch-0 question | Tasks (batch) |
|---|---|
| Q-ACC-001 | ACC-001 (B1) |
| Q-ACC-009 | AR-005 (B1) |
| Q-ACC-010 | AR-007 (B1) |
| Q-ACC-011 | AR-007 (B1) |
| Q-ACC-013 | CDF-001 (B1) |
| Q-ACC-015 | CDF-003 (B1) |
| Q-ACC-016 | ACC-009 (B2), CASH-004 (B1) |
| Q-ACC-017 | ACC-009 (B2) |
| Q-ACC-021 | FX-004 (B1) |
| Q-ADM-006 | ADM-005 (B1), ADM-006 (B1) |
| Q-ADM-007 | ADM-005 (B1), ADM-006 (B1) |
| Q-ADM-011 | ADM-008 (B1) |
| Q-AR-001 | AR-002 (B1) |
| Q-AR-002 | AR-001 (B1) |
| Q-AR-004 | AR-002 (B1) |
| Q-AR-005 | AR-004 (B1) |
| Q-AR-006 | AR-003 (B1), AR-004 (B1) |
| Q-AR-009 | AR-003 (B1) |
| Q-BKP-002 | IDN-004 (B2) |
| Q-BKP-005 | LNX-004 (B2) |
| Q-CASH-001 | CASH-002 (B1) |
| Q-CASH-002 | CASH-001 (B1) |
| Q-CASH-004 | CASH-005 (B1) |
| Q-CASH-005 | CASH-005 (B1) |
| Q-CASH-006 | CASH-005 (B1) |
| Q-CASH-007 | CASH-003 (B1), CASH-005 (B1) |
| Q-CASH-009 | CASH-004 (B1) |
| Q-CASH-010 | UI-004 (B2) |
| Q-CASH-011 | CASH-006 (B1) |
| Q-CASH-012 | CASH-006 (B1) |
| Q-CDF-001 | CDF-005 (B1) |
| Q-CDF-002 | CDF-005 (B1) |
| Q-CDF-003 | CDF-005 (B1) |
| Q-CDF-006 | CDF-001 (B1) |
| Q-CDF-008 | CDF-002 (B1) |
| Q-CDF-010 | PRT-002 (B1) |
| Q-CDF-011 | PRT-002 (B1) |
| Q-CDF-012 | PRT-002 (B1) |
| Q-CDF-013 | CDF-004 (B1) |
| Q-CDF-015 | CDF-004 (B1) |
| Q-DSK-001 | DSK-001 (B2), DSK-002 (B2), DSK-003 (B2) |
| Q-DSK-002 | WIN-007 (B2) |
| Q-FX-002 | FX-001 (B1) |
| Q-FX-004 | FX-003 (B1) |
| Q-FX-005 | FX-003 (B1) |
| Q-FX-007 | FX-002 (B1) |
| Q-FX-008 | RPT-005 (B1), UI-006 (B2) |
| Q-FX-009 | FX-001 (B1) |
| Q-FX-011 | FX-004 (B1) |
| Q-IDN-001 | IDN-001 (B2) |
| Q-IDN-003 | IDN-005 (B2) |
| Q-IDN-005 | IDN-002 (B2), IDN-003 (B2) |
| Q-INV-001 | INV-001 (B1) |
| Q-INV-002 | INV-003 (B1) |
| Q-INV-003 | INV-002 (B1) |
| Q-INV-005 | INV-003 (B1) |
| Q-INV-006 | INV-003 (B1) |
| Q-INV-007 | INV-007 (B1) |
| Q-INV-008 | INV-007 (B1), INV-008 (B1) |
| Q-INV-010 | INV-005 (B1) |
| Q-INV-015 | INV-010 (B1) |
| Q-LIC-005 | UI-007 (B2) |
| Q-LIC-007 | MIG-007 (B1) |
| Q-LIC-008 | LIC-005 (B2) |
| Q-LNX-001 | LNX-001 (B2) |
| Q-LNX-002 | LNX-002 (B2), LNX-005 (B2) |
| Q-LNX-003 | LNX-003 (B2), LNX-005 (B2) |
| Q-LNX-004 | LNX-004 (B2) |
| Q-MIG-001 | MIG-003 (B1) |
| Q-MIG-004 | MIG-003 (B1), MIG-004 (B1), MIG-005 (B1), MIG-006 (B1) |
| Q-MIG-006 | MIG-004 (B1) |
| Q-MIG-008 | MIG-008 (B1) |
| Q-MIG-009 | MIG-008 (B1) |
| Q-PRT-001 | PRT-001 (B1) |
| Q-PRT-005 | PRT-001 (B1) |
| Q-PRT-007 | PRT-001 (B1) |
| Q-PUR-001 | PUR-001 (B1) |
| Q-PUR-002 | PUR-001 (B1) |
| Q-PUR-003 | PUR-001 (B1) |
| Q-PUR-004 | PUR-001 (B1) |
| Q-PUR-005 | PUR-001 (B1) |
| Q-PUR-006 | PUR-001 (B1) |
| Q-PUR-007 | PUR-001 (B1) |
| Q-PUR-008 | PUR-001 (B1) |
| Q-PUR-009 | PUR-002 (B1) |
| Q-PUR-010 | PUR-002 (B1) |
| Q-PUR-011 | PUR-002 (B1) |
| Q-PUR-012 | CDF-006 (B1) |
| Q-PUR-013 | PUR-002 (B1) |
| Q-QA-003 | QA-008 (B2), QA-010 (B2) |
| Q-QA-004 | QA-001 (B1), QA-002 (B1), QA-003 (B1), QA-005 (B2), QA-006 (B2) |
| Q-QA-005 | QA-007 (B2) |
| Q-QA-008 | QA-011 (B2) |
| Q-QA-009 | SEC-002 (B2), SEC-003 (B2) |
| Q-RPT-001 | RPT-001 (B1), RPT-002 (B1), UI-002 (B2) |
| Q-RPT-002 | RPT-002 (B1) |
| Q-RPT-006 | PRT-003 (B1) |
| Q-RPT-007 | PRT-003 (B1), UI-003 (B2) |
| Q-RPT-009 | RPT-005 (B1) |
| Q-SAL-001 | CDF-006 (B1), SAL-001 (B1), SAL-003 (B1), UI-005 (B2) |
| Q-SAL-007 | SAL-002 (B1) |
| Q-SAL-008 | SAL-002 (B1) |
| Q-SAL-009 | SAL-001 (B1) |
| Q-SEC-001 | SEC-005 (B2) |
| Q-SEC-002 | SEC-005 (B2) |
| Q-SEC-003 | ACC-010 (B1), MIG-006 (B1) |
| Q-SEC-005 | LNX-002 (B2), SEC-003 (B2) |
| Q-SEC-006 | LNX-002 (B2) |
| Q-SEC-007 | IDN-003 (B2), IDN-004 (B2), WIN-001 (B2) |
| Q-SEC-009 | ACC-010 (B1) |
| Q-TAX-001 | TAX-001 (B1) |
| Q-TAX-002 | CDF-003 (B1), TAX-001 (B1) |
| Q-UI-001 | QA-011 (B2), UI-002 (B2), UI-003 (B2), UI-004 (B2), UI-005 (B2), UI-006 (B2), UI-007 (B2) |
| Q-UI-002 | QA-011 (B2) |
| Q-UI-005 | UI-001 (B2) |
| Q-UPD-003 | UPD-003 (B2) |
| Q-UPD-004 | UPD-002 (B2), UPD-003 (B2) |
| Q-WIN-002 | WIN-001 (B2) |
| Q-WIN-003 | WIN-004 (B2) |
| Q-WIN-004 | WIN-011 (B2) |
| Q-WIN-005 | WIN-009 (B2), WIN-011 (B2) |

## 7. Migration-number order (PROPOSED; allocation belongs to the lead and `docs/INTEGRATION-STATUS.md`)

Main holds system 0001 to 0048 and company 0001 to 0075 (VERIFIED: `tools/schema` listing; company-0075 and system-0048 are the highest generator files). The loader refuses gaps, and a renumbering voids an exact-SQL authorization, so the order below is a dependency in its own right. It is the proposal of section 5 of `OWNER-DECISION-PACKAGE-2026-12-14.md`, extended with the tasks of this inventory that need a migration but are not allocated there.

| Number (PROPOSED) | Task | Batch | Status of the draft |
|---|---|---|---|
| system 0049 | T-MIG-001 M2b permission seed (draft sha256 80c90237...2dee36, not presentable until a generator exists) | B1 | contested with licensing L4a |
| system 0050 | T-LIC-002 licence state (`status_token`) | B2 | design stage |
| system 0051 | T-IDN-001 session-revoke reason widening (needs a protected `MigrationGuard` allowance for one `DROP CONSTRAINT`) | B2 | draft sha256 1a5cb987...6ba8a is the two-line draft only |
| system 0052 | T-BKP-001 restore cutover persistence | B2 | no bytes yet |
| system NNNN | T-BKP-002 operations rows, L4b system tables | B2 | reserve when drafted |
| company 0076 | T-LIC-002 Trial counter | B2 | draft exists |
| company 0077 | T-PUR-001 supplier-invoice clearing register rev 6 | B1 | draft `docs/drafts/...rev6.sql.draft` |
| company 0078 | T-PRT-002 recurring template | B1 | no bytes yet |
| company 0079 | T-RPT-006 report-designer persistence | B1 | no bytes yet |
| company 0080 and later (PROPOSED reserve, not in the owner package) | T-CASH-001 (PA-3 reversal guard), T-FX-001 (rate source), T-MIG-002 (stage persistence), T-MIG-006 (evidence retention), T-INV-001/003/007/008/009 (mapping, reservations, executor grant, revaluation, conversion), T-CASH-006/007 (reconciliation close, 0074 activation), T-CASH-008 (cheque identity, re-presentation and outgoing Returned/Stopped forward-fix: three requests, numbers via Q-ADM-010), T-SAL-001/002, T-AR-005, T-CDF-003, T-DSK-001 | B1 (and B2 for T-DSK-001) | UNVERIFIED which of these truly need schema; each is flagged `Mig` Y or U in the inventory |

Cross-batch consequence (VERIFIED from the table): the only number conflicts between the two batches are company 0076 (B2 licensing) versus the first B1 numbers, and system 0049 (B1) versus 0050 to 0052 (B2). Recording one contiguous block per batch in `docs/INTEGRATION-STATUS.md` before any hash is presented removes the dependency. The shared migration-register task `T-ADM-002` was placed in B2 because 5 of its 7 dependents are there.

## 8. Shared artefacts that serialize work (technical dependencies not visible as task edges)

| Artefact | Who may edit | Effect on the plan |
|---|---|---|
| `src/backend/Hasm.Api/Program.cs` and the `*Foundation` pins (`PurchaseFoundation`, `SalesFoundation`: any reference counts as activation) | Cloud only (Local files WIRING-REQUEST) | every wiring and activation task (`T-RPT-003/004`, `T-ACC-003/004`, `T-CASH-005`, `T-MIG-009`) is serialized through one editor |
| Endpoint-authorization matrix tests (`EndpointAuthorizationInventoryTests`, `PrivilegeRouteInventoryTests`) | Cloud | one row per mapped route, so each new route group needs a matrix edit |
| PostgreSQL expected-count registry in `.github/workflows/backend.yml` (header 3634 tests on main; raise-only DP-02 bookkeeping) | Cloud (protected file; bookkeeping authorized, audit section 9.4 and 20.9: same-line conflicts between branches) | recompute once in the integration branch, never in package branches |
| `PermissionCatalog.cs` (264 codes), preset roles, AR/EN permission labels, pin tests | Cloud after owner decisions DP-01..03 | gate for every new route group going operational |
| `tools/schema/**` generators and `MigrationGuard` | Cloud (protected for Local) | every migration task |
| `docs/INTEGRATION-STATUS.md`, `docs/DECISIONS.md`, register rows | Cloud/lead | numbering and decisions |
| Error codes and message catalogs (`messages*.ts`, `errorCodes.test.ts`, error-code parity workflow) | per route group | UI tasks need codes merged first |
| `packages/ui` shared components (Combobox, Pagination, DataTable, Tabs) | UI track | all UI tasks reuse; new shared components, tokens and tabs are created only by Cloud through `T-UI-009` requests (Local UI tasks may not create them) |
| `.github/workflows/*`, `.github/required-checks.json`, `tools/verify/**` | owner instruction only | `T-SEC-001`, `T-LIC-006` (DP-19), `T-INV-009`, `T-WIN-008` (DP-18) |

## 9. Dependency count summary

| Type | All edges | Cross-batch edges (cut BATCH-1 / BATCH-2) |
|---|---|---|
| F functional | 66 | 4 |
| T technical | 9 | 1 |
| D database/migration order | 15 | 3 |
| A accounting | 8 | 0 |
| P API contract | 3 | 0 |
| S security | 7 | 1 |
| FB frontend to backend | 19 | 16 |
| ACT activation order | 15 | 0 |
| V validation | 23 | 6 |
| Q Batch-0 / owner | 9 | 1 |
| **Total** | **174** | **32** (7 from BATCH-1 to a BATCH-2 prerequisite, 25 the other way) |
