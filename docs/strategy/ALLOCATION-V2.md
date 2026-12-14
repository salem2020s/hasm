# Allocation v2: Local and Cloud (Batch 0 re-optimisation, 2026-12-14)

Status: APPROVED by the Product Owner 2026-12-14 (final plans; see D-634), arithmetic corrected the same day. Originally a PROPOSAL. Documentation only; it changes no environment, permission, tool, gate or agent limit. It revises `ASSIGNMENT-RECOMMENDATION.md` (v1: Local share about 505 h of 2,267 h, 22.3 percent; v2 corrected totals: 2,347 h, Local 815 h, Cloud 1,532 h) under the master directive of this session (maximise useful Local work without new infrastructure, minimise idle time and cross-batch waits, remove Codex as a blocking dependency). Hours are the inventory's human-equivalent realistic estimates (ESTIMATE, plus or minus 30 to 50 percent); they are not calendar commitments. Task ids and hours come from `REMAINING-WORK-INVENTORY.md`.

## 1. What changes versus v1

| # | Change | Tasks | Hours (realistic) | Why it is possible without new infrastructure |
|---|---|---|---|---|
| 1 | The UI screens that consume Batch-1 backends move from the Cloud/Codex UI lane to Local, built vertically after the backend they consume (directive section 9.3) | T-UI-002 (88), T-UI-003 (32), T-UI-004 (32), T-UI-005 (32), T-UI-006 (24) | 208 | Local already writes the endpoints and contracts these screens use; each screen has a derived spec in `design/specs/` and the approved Revision 5 references; Local uses the shared `packages/ui` components and may not create new shared components, tokens or tabs (those requests go to Cloud). Per-task brief allow-list gets `src/frontend/**` feature folders (a brief setting, not a permission change). No pilot gate (owner directive 2026-12-14: rejected). Tests Local cannot run are run by Cloud's existing mechanisms |
| 2 | Linux server items already classified Local-executable become part of the Local queue as alternates when Batch-1 tasks wait | T-LNX-002, T-LNX-004, T-LNX-005 (T-LNX-001 after Q-LNX-001) | 36 (+20 after scope) | new directories only; no protected files |
| 3 | Test, evidence and documentation parts of mixed QA tasks | T-QA-005, T-QA-006 (tests), T-QA-007 (document drafts), T-QA-008 | about 50 Local share of 72 | specs, tests and drafts; Cloud keeps validation, sign-offs and release records |
| 4 | Nothing else moves | | | Security, identity, licensing, backup internals, installer, desktop adapter, protected files, migrations, accounting policy and activation stay Cloud-owned as in v1 |

Result (computed from the inventory; the Local share of a mixed task is taken as in v1, 45 percent of BATCH-1 hours):

| Lane | v1 hours | v2 hours (corrected) | Share of 2,347 h |
|---|---|---|---|
| Local-executed (Cloud-reviewed) | about 505 | 815 h (formula below), of 2,347 h in the recomputed inventory (143 tasks) | 34.7 percent (v1: 22 percent) |
| Cloud-executed (slices, migrations, wiring, reviews, security, licensing, installer, desktop, release) | about 1,762 | 1,532 h (2,347 - 815) | 65.3 percent |
| Of the Cloud lane: supporting actions for the Local batch (the Cloud part of the mixed tasks: SQL, wiring, registry, Opus reviews, design-fidelity review of Local UI) | about 620 | 377 h (308 B1-M + 69 B2-M, formula below) | 16.1 percent of 2,347 h |

Formula (computed by script from the task table of `REMAINING-WORK-INVENTORY.md`, 143 tasks, 2,347 h; exec class L = Local, M = mixed, C = Cloud-owned; the 45 percent Local share of B1 mixed tasks is the v1 factor):

| Component | Hours |
|---|---|
| B1 class L (259) | 259 |
| B1 class M (560) x 0.45 Local share | 252 |
| B2 class L (264: UI 208 + LNX 36 + others 20) | 264 |
| B2 class M (109): Local share, residual 40 h (about 37 percent; includes the test and document parts of T-QA-005..008) | 40 |
| Local total | 815 (34.7 percent) |
| Cloud total = 2,347 - 815 | 1,532 (65.3 percent) |
| Check: C-class 346 (B1) + 809 (B2) = 1,155; Cloud part of M = 308 + 69 = 377; 1,155 + 377 | 1,532 |

The earlier statements "about 1,467 h" and "about 800 h" for the Cloud and Local lanes were an arithmetic inconsistency and are withdrawn; the B2-M Local share of 40 h is the reconciling residual of the owner-visible 815 h total (an ESTIMATE like every share factor).

If a specific frontend validation (for example Playwright geometry or screenshots) cannot run in the existing Local environment, Cloud runs that test on the pushed branch head with its existing mechanisms; the UI scope is NOT reassigned on that basis. Genuine technical limitations are reported with evidence and the minimum resolution proposed.

## 2. Constraint that keeps the allocation uneven (stated, quantified)

Roughly 1,532 h stays with Cloud because Local may never touch: migrations and generators (about 20 tasks Y plus 12 U), protected files and wiring (T-ADM-001/002/003, T-RPT-003/004), accounting policy and the D-214 activation program (T-ACC-001..008, 112 h), security, identity and licensing (T-SEC, T-IDN, T-LIC: about 240 h), backup and the installer with real-Windows validation (T-BKP, T-UPD, T-WIN: about 300 h), the shared UI system and fidelity closure (T-UI-001, T-UI-007: 104 h), release validation and sign-offs. Quantified impact: Cloud's critical path is the Cloud lane (1,532 h with one lead and up to four agents), not the Local lane; moving more would breach the existing boundaries, so no further move is proposed.

## 3. Idle-time controls (no new mechanism)

- Local's queue is longer than one package: see `docs/local-worker/ASSIGNMENT-LW-BATCH1.md` (the package sequence with dependency-ready alternates for every package).
- Cloud prerequisites Local needs are ordered first in the Cloud plan: Cloud milestone C0 (permission/preset package after Sitting A; migration-number allocation Q-ADM-010; shared contracts; design specs), then C1 (wiring lanes from Local's request files).
- The five Cloud agents are allocated as: lead (review, integration, owner interface), two agents on Cloud-owned slices of BATCH-1 (SQL, wiring, activation program), one on BATCH-2 security/licensing/platform, one on design-fidelity review and shared UI (T-UI-001, T-UI-007) plus Opus independent reviews.

## 4. UI validation and design baseline (owner directive 2026-12-14; replaces the rejected pilot gate)

- Local implements the UI assigned to it directly, from the single authoritative baseline: the owner-approved Codex Revision 5 design system, the shared shell and `packages/ui` components, tokens and the reusable page patterns in `design/PAGE-PATTERNS.md`. No separate per-screen visual specification is produced unless a genuinely new workflow or interaction pattern needs one. No new design system, shared component or token is created by Local (requests go to Cloud as for any shared package).
- Local runs what its environment supports (typecheck, component tests incl. AR RTL and EN LTR, production build). Anything it cannot run is run by Cloud on the pushed head through the existing mechanisms (geometry, screenshots, whole smoke suite, `check-qa.js`); an independent Cloud design-fidelity review precedes every integration. No new environment and no additional pilot project.

## 5. Revised critical path and duration (ESTIMATE; not a commitment)

Human-equivalent effort is not execution time. Measured ratios (audit section 20.9; LW-M13/M14 commit windows) show AI execution of tractable work at about 1/7 to 1/24 of audit-rate hours; Cloud review rounds, owner decisions, exact-hash cycles and native validations are the binding constraints.

| Item | Estimate | Basis |
|---|---|---|
| Local lane execution | about 6 to 14 working days of runtime for 815 h-equivalent | measured Local ratios; paced by Cloud review of about 12 packages |
| Cloud lane execution | about 34 to 42 days for 1,532 h with 4 productive agents at 8 h/day (the former 33 to 40 days for 1,467 h scaled by 1,532/1,467) | v1 method; Cloud UI lane reduced by 208 h |
| Design preparation (Cloud) | page-pattern catalog plus deltas for genuinely new workflows only; remaining design work about 1 to 2 days inside the Cloud lane (recomputed on patterns, not per-screen specs) | `design/README.md` |
| Critical path | owner Sitting A (permissions/presets) -> Cloud C0 package -> wiring lanes -> D-214 gate reviews -> integration -> single hosted CI -> native Windows/Linux validation | CROSS-BATCH-DEPENDENCIES.md |
| Final integration, hosted CI, native validation | about 5 to 10 days after both batches finish coding | PRE-MERGE-TARGET-VALIDATION.md; depends on owner machine availability |
| Expected release readiness | agent work about 5 to 6 weeks from the owner's first answers (unchanged from v1); commercial readiness additionally gated by professional accounting validation (V-13/V-48), signing/hosting, licensing blocker D-569 | NOT a commitment |

Codex is not on the critical path: if Codex is available it reviews designs or fixes defects (support only).
