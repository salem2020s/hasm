# Assignment recommendation: which batch to Claude Local, which to Claude Cloud

> SUPERSEDED IN PART (2026-12-14): `ALLOCATION-V2.md` supersedes the numbers of sections 1, 6 and 7 below (v1: Local about 505 h of 2,267 h, 22 percent, no UI; v2: Local about 800 h of 2,267 h, about 35 percent, including T-UI-002..006, T-LNX-002/004/005 and the test/document parts of the QA tasks; recomputed with the five new tasks in `REMAINING-WORK-INVENTORY.md`: 143 tasks, 2,347 h). All v1 figures in this file are HISTORICAL (kept for the reasoning of the cut); the cut itself (BATCH-1 = CORE + SURF, BATCH-2 = PLAT + UI + REL) is unchanged, and the executing environment is now a property of the task (exec column), not of the batch. Codex is not a dependency anywhere.

Status: documentation only, a PROPOSAL for the lead; it changes neither environment, adds no mechanism and decides nothing. Basis `origin/main` `bdaf9a99`. Labels: VERIFIED(source), ESTIMATE, PROPOSED, UNVERIFIED. Inputs: `docs/LOCAL-WORKER-ALLOCATION.md` (read in full), `docs/LOCAL-WORKER-SUPERVISED.md`, the Local/Cloud sections of `CLAUDE.md`, `docs/COORDINATION.md` sections (l), (o), (p), `docs/PROGRESS-AUDIT-2026-12-14.md` sections 6 and 14, the evidence files of LW-M14 and the LW-M15 assignment brief.

## 1. Recommendation (5 lines)

1. BATCH-1 (financial, commercial and inventory core with its reporting, print and operations surface: 77 tasks, about 1,125 h realistic) is assigned to CLAUDE LOCAL as owner of the batch and executor of its Local-capable share (about 505 h, 45 percent), with CLAUDE CLOUD executing the Cloud-owned slices inside it (about 620 h: migration SQL and generators, permission catalog and presets, Program.cs wiring, registry, protected files, accounting policy and Opus reviews, activation program, owner interface).
2. BATCH-2 (platform, security, licensing, delivery, UI/UX and release validation: 61 tasks, about 1,142 h realistic in v1) is assigned to CLAUDE CLOUD (lead plus up to four agents); in v2 its UI screens T-UI-002..006 are executed by Local and design continuity is Cloud-owned (see the note at the top).
3. Reason: BATCH-1's tasks are the ones the existing Local packages already delivered (LW-M6, M12, M13, M14 were 95 percent of the new slice credits of 2026-12-13/14) and are dependency-closed behind interfaces, tests and request files; BATCH-2 is dominated by items Local may never touch (security, licensing, protected files, installer on real Windows, owner VM evidence, UI fidelity governance).
4. Cost of the cut: 28 of 158 task edges cross it (14 are UI contract edges that start against existing contracts); the largest forced Cloud-only content inside BATCH-1 is 25 tasks (334 h) and the Cloud side of 38 mixed tasks; there is no new mechanism, only the existing request files and Cloud-owned register rows.
5. Calendar (ESTIMATE): both batches finish their agent work in roughly 5 to 6 weeks after the owner's first answer sittings; the binding constraints are the owner (answers, exact hashes, Windows VM, specialist), not agent capacity.

## 2. Capabilities of the two environments that the recommendation relies on (VERIFIED(source) from the documents named above)

| Topic | Claude Cloud | Claude Local |
|---|---|---|
| Role | permanent technical lead, sole lead-lock owner, allocation, independent review (Opus for security/accounting/architecture), validation, approval, merging | permanent development worker; implements reserved phases end to end (code, tests, documentation, defect correction) inside a per-task allow-list; never merges, approves, pushes or decides scope; output untrusted until reviewed |
| Concurrency | at most five agents including the lead | one autonomous worker, one package at a time (multi-agent initiative frozen 2026-12-14); no application budget cap; may not fetch from origin (LW-M14 report) |
| Protected files, `.github/**`, `tools/verify/**` | only with the owner's recorded instruction | never |
| Migrations and `tools/schema/**` | drafts generators and SQL, obtains independent review and the owner's exact-hash authorization | never; writes a MIGRATION-REQUEST (purpose, tables, constraints, grants, invariants, rollback, tests) |
| Accounting policy, decision registers, owner-reserved items | decides within approved decisions; escalates to the owner | never; records the question in NEEDS.md; implements only approved SRS/decisions |
| PostgreSQL tests | `scripts/test-pg/cloud-validate.sh` (admission-limited); hosted CI | writes AND runs them through `scripts/test-pg/local-pg-test.sh` (class-exact filter, strict TRX gate, LOCAL EVIDENCE); Cloud keeps the expected-count registry and the final validation |
| Wiring, Program.cs, permission catalog, endpoint matrix, registry | Cloud | files a WIRING-REQUEST, ENDPOINT-MATRIX-REQUEST, PG-REGISTRY-REQUEST, ERRORCODES-REQUEST (LW-M14 precedent, `docs/evidence/lw-m14/`) |
| Security, licensing, identity, backup/restore internals | Cloud (Opus) | never (policy) |
| Windows/Tauri/installer validation | owner VM or verified runner with Cloud-prepared commands | WSL only; no native Windows validation |
| UI | Cloud UI lane (precedent PR #808): shared components, fidelity closure, gates, design-fidelity review | v1: no UI reservation. v2: T-UI-002..006 are implemented directly on the approved system and shared `packages/ui` (per-task brief allow-list); browser/geometry gates not runnable in WSL are run by Cloud (UNVERIFIED which can run locally) |
| Measured throughput | audit section 20.9: Batch-1 merged 1 h after assembly; per-PR cycle 1 h 51 min to 7 h 21 min | LW-M14: 9 milestones in 1 h 42 min of commit time; LW-M13: 7 in 3 h 18 min; every package needed Cloud review rounds (LW-M12 three Opus rounds) |

## 3. Candidate cuts evaluated (numbers computed from the task data of the inventory; PROPOSED edges)

| Cut | BATCH-1 content | Cross edges (of 158) | BATCH-1 hours | Of which Local-capable | BATCH-2 hours | Verdict |
|---|---|---|---|---|---|---|
| A (recommended) | CORE + SURF (financial core, reporting/documents/operations surface, LW-M14/15/16) | 28 | 1,125 | 505 | 1,142 | balanced hours, natural domain boundary, Local-capable work concentrated in one batch |
| B | SURF only (what Local has been given so far) | 18 | 261 | 194 | 2,006 | fewest edges but leaves Local with about 3 working days of content; fails "enough dependency-ready work to run continuously"; the audit's remark that the Local-eligible backlog is nearly exhausted without new scope (section 9.3) applies |
| C | CORE + SURF + PLAT (all back end) versus UI + REL | 31 | 1,633 | 612 | 634 | puts security, licensing, installer and Windows validation into the batch whose executor may not touch them; 17 UI edges and 11 validation edges cross |
| D | CORE + SURF + REL (validation) versus PLAT + UI | 31 | 1,447 | 550 | 820 | splits validation from the platform it validates |

By the primary criterion (dependency relationships) cuts C and D (31 each) are slightly above A (28) and B (18) is lowest; A is chosen over B because B cannot keep Local busy and over C because C is capability-infeasible and over D because D separates validation from what it validates (8 validation edges cross). This is stated openly: the minimum-edge cut and the capability-feasible, continuously-busy cut differ, and the 10 extra crossing edges of A over B are mostly UI contract edges (14 versus 4 frontend-to-backend edges, which start against existing contracts) and two validation edges, and the price of B is a Local batch that could not keep Local busy.

## 4. Why BATCH-1 fits Claude Local (despite Cloud-only parts)

1. Dependency closure: the matrix shows CORE depends on CORE 64 times and on PLAT twice; SURF depends on CORE nine times; so BATCH-1 can progress without any BATCH-2 deliverable except the five edges E1 to E5, four of which the lead resolves itself.
2. Proven pattern: LW-M6, M12, M13 and M14 delivered reports, print, recurring, bank-reconciliation, purchase/sales endpoints, allocation read, numbering, flow, document movement and tracking reports as inert, test-backed code behind request files, without waiting for the core's activation; Cloud integrated them in Batch-1 and Batch-2 (PRs #816, #817).
3. Local's measured speed on tractable engine and endpoint work is its comparative advantage; BATCH-1 consists of 96 open slices of exactly that kind plus 150 slices of wiring, which Cloud performs from Local's WIRING-REQUEST files.
4. Local PostgreSQL testing is autonomous (owner-approved 2026-12-13), which BATCH-1's data-heavy tasks need; BATCH-2 does not.

## 5. How the work Local may not do is handled, WITHOUT new mechanisms

Existing mechanisms reused unchanged: the per-task brief and allow-list (`docs/local-worker/ASSIGNMENT-*.md`), `PLAN.md`, `STATE.md`, `NEEDS.md`, the request files (MIGRATION-REQUEST, WIRING-REQUEST, PG-REGISTRY-REQUEST, ENDPOINT-MATRIX-REQUEST, ERRORCODES-REQUEST, PERMISSION-NOTES), Cloud integration branches `claude/<package>-integration`, `docs/COORDINATION.md` reservations, review records, the owner decision package and its sittings, the migration allocation in `docs/INTEGRATION-STATUS.md`.

| Cloud-only item inside BATCH-1 | Tasks | Hours | Handling |
|---|---|---|---|
| Posting-gate activation program (D-214): independent accounting and security reviews bound to exact heads, activation PRs, drills, the consolidated owner instruction | T-ACC-001..008 | 112 | Cloud-owned slices of the batch (cluster CORE, exec C); Local supplies activation-composition tests and evidence files |
| Opus-only costing and executor work, FX period-end and year-end, tax source evidence | T-INV-005..009, T-FX-003/004, T-TAX-001 | about 90 | Cloud-owned; Local writes the surrounding tests and request files only if the lead assigns them |
| Permission catalog, presets, export codes and their pins; wiring, matrix rows, registry, error codes (LW-M14 wiring) | T-ADM-001, T-ADM-003, T-RPT-003, T-RPT-004 | 106 | Cloud-owned integration lanes consuming Local's WIRING/PG/ENDPOINT-MATRIX request files |
| Migration SQL for company 0077 to 0079 and the unallocated ones, generators, exact-hash authorizations, protected `MigrationGuard` diff | tasks flagged Mig Y/U (13 in BATCH-1) via `T-ADM-002` (in BATCH-2) | included in the M-class hours | Local writes the MIGRATION-REQUEST and the PostgreSQL facts against the drafted schema only after Cloud's generator exists; Cloud drafts, reviews, presents the hash |
| Cash PA-3 guard, 3.22 mapping, owner-decision items | T-CASH-001, T-CASH-007, T-AR-005 | 20 | Cloud-owned; owner sittings A to C |
| PR #818 and Local-environment tooling branches | T-ADM-007, T-ADM-008 | 6 | Cloud-owned; tooling needs the owner's Windows/WSL run |

Where the dependency structure forces Cloud-only items into the Local-assigned batch (precisely): 25 of the 77 tasks (334 h) have a Local share below 30 percent, and 38 mixed tasks (548 h) need Cloud for the SQL, wiring and review portion. The minimal allocation that resolves it, with no new mechanism: keep them in BATCH-1 scope (moving them to BATCH-2 would raise the crossing edges from 28 to 38 and cut the activation chains), execute them as Cloud-owned slices by two Cloud agents plus the lead's reviews, and let the "batch assignment" mean OWNERSHIP of the batch's delivery and scope (Local executes its share, Cloud its slices, the lead integrates), recorded as register rows in `docs/COORDINATION.md` section (l) and (p) as in the existing Batch D/E/1/2 practice.

## 6. Proposed Local package sequence for BATCH-1 (PROPOSED; one package at a time; names are suggestions)

| Package | Content | Tasks | Gate |
|---|---|---|---|
| LW-M15 (prepared, NOT launched) | API reference, CLI reference, permission/error catalogs, conformance tests | T-ADM-004 | none: startable now |
| LW-M16 | E2E scenarios for newly wired routes, completion of failing PostgreSQL facts, exports, invariant matrix (needs a revised brief: audit LP-16) | T-QA-001, T-QA-003, T-ADM-005 | T-QA-003 and T-ADM-005 now; T-QA-001 after Cloud integrates the LW-M14 wiring (DP-01) |
| LW-M17 | remaining reports, print sources, labels, standard templates, 3.23 dependent reports, AR ageing/exports; 3.8E cost-of-sales later | T-RPT-001/002, T-AR-004 now; T-PRT-001/003 after the codes of T-ADM-001; T-INV-010 after T-ACC-002 | none for the first three; the others after DP-01..03 and the posting gate |
| LW-M18 | 3.13 enumeration and remainder, NC remainder, sealed-document tests, 3.12 drills | T-CDF-004, T-CDF-005, T-ACC-010 | enumeration first |
| LW-M19 | purchasing S7 to S12, sales documents, allocation, credit limit, cheque links and routes (inert) | T-PUR-002, T-SAL-001..003, T-AR-001..003, T-CASH-003/005 | DP-06 (Q-CP4a), DP-15 design approval, DP-01 |
| LW-M20 | 3.27 chain M2b to M10 on the authorized schema | T-MIG-001..009 | DP-04, DP-05, DP-14, M3 allocation |
| LW-M21 | FX, bank-reconciliation close, recurring scheduler, designer persistence code, mixed-currency aggregation | T-FX-001/002, T-CASH-006, T-PRT-002, T-RPT-005/006 | exact-SQL authorizations (DP-17) |

Each package is delivered to a `local/LW-M<n>` branch, pushed by the owner's direct-push procedure (`claude/local-direct-push`, not yet merged: T-ADM-008), reviewed independently and integrated by Cloud. LW-M15 and the first part of LW-M16/LW-M17 have no owner gate.

## 7. Capacity and duration (ESTIMATE)

| Lane | Hours (realistic) | Basis | Calendar |
|---|---|---|---|
| Local lane (BATCH-1 Local share) | about 505 Cloud-equivalent | measured ratios of 7 to 24 between audit-rate hours and Local commit-window hours | about 3 to 9 working days of runtime, paced in practice by Cloud review of seven packages and by owner gates |
| Cloud lane for BATCH-1 (Cloud-owned slices and reviews) | about 620 | two agents at 8 productive hours per day | about 39 days |
| Cloud lane for BATCH-2 | about 1,142 minus about 311 UI in the UI lane | three agents at 8 productive hours per day plus the lead | about 35 days for 830 h, the UI lane about 26 days from 2026-12-19 |
| Owner calendar items | n/a | exact-SQL cycles 1 to 2 days each, Windows VM, specialist, hosting and key custody | external; see the audit's allowances (5 / 14 / 35 days; RC 14 / 28 / 60) |

Dates from 2026-12-15 (ESTIMATE): Cloud lanes about 2027-01-19 to 2027-01-23 for agent work if the owner answers in the first week, with the release tail (RC allowance, soak) afterwards; the first version of the audit gave Internal Alpha 2027-01-16 and Production 2027-03-17 realistic; my enumeration is about 50 percent larger in hours, so I would plan on the later half of that range. Five Cloud agents are not all used on BATCH-1/BATCH-2 content at all times: the lead's review and integration load is part of the 620 h and 1,142 h only partly; reviews are the real Cloud bottleneck (Opus reviews are serial), which is why the recommendation keeps Local's output in coherent packages.

## 8. Design continuity (replaces the former Codex section)

UI units are no longer a stated assumption on an external provider. The approved Revision 4/5 package and the DOD remain binding; missing screen specifications are prepared by Cloud on reusable page patterns (`design/`), shared component requests go to `T-UI-009`, Local implements `T-UI-002..006`, Cloud keeps `T-UI-001/007/008/009`, runs the geometry and screenshot gates and the independent design-fidelity review. If a tool such as Codex is available it may review or fix defects; no plan depends on it.

## 9. Risks of the recommendation and the remedies available inside the existing mechanisms

1. Rework: every Local package so far needed Cloud review rounds; mitigation: independent review per package head, small packages, strict allow-lists, NEEDS.md for anything outside approved decisions.
2. Review bottleneck: Opus reviews are serial; mitigation: Local packages ordered so that low-risk read-side packages (LW-M15, LW-M16, LW-M17) are not reviewed with accounting packages.
3. Local cannot fetch: each package starts from a stated base; Cloud merge-checks overlap (as for LW-M14); merging `main` into the Local branch is a Cloud step.
4. Owner gating: 17 of the 25 DP items gate at least one BATCH-1 task; the first three sittings (A: codes, B: accounting policy, then C: SQL) unblock most of it; the default when silent is the status quo (fail-closed).
5. Local-capable work in BATCH-2 (about 151 h: Linux packaging scripts, documentation chapters, QA specs) can be loaned to Local when its BATCH-1 queue is empty, using a normal per-task brief; no change of environment; it is optional and not counted in the plan.
6. The accounting-critical chain is Local-executed under Cloud review: allowed by the approved allocation policy only for approved-decision, migration-free, request-file-backed slices; every other part stays Cloud-owned as listed in section 5.

## 10. What is NOT proposed

No change to either environment, to the agent limits, to any gate, to the protected-file rules, to the review requirements, to the owner-decision boundaries or to the CI configuration (see `CI-AND-PUSH-ASSESSMENT.md`); no new tool, script or branch protection.
