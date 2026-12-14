# BATCH-2 plan: platform, security, licensing, delivery, UI/UX and release validation

Status: documentation only; a PROPOSAL for the lead and the Product Owner. Basis `origin/main` `bdaf9a99`. Task ids, evidence and definitions of completion are in `REMAINING-WORK-INVENTORY.md`; edges in `DEPENDENCY-MAP.md`; cross-batch edges in `CROSS-BATCH-DEPENDENCIES.md`; executing environment in `ASSIGNMENT-RECOMMENDATION.md`. Labels: VERIFIED(source), ESTIMATE, PROPOSED, UNVERIFIED.

## 1. Scope in one paragraph

BATCH-2 contains everything that makes the product installable, secure, licensed, operable and usable, and everything that proves it: identity completion (4.1), security hardening and review (5.2, V-10/V-11), licensing and Trial (4.2, D-569 blocker), backup and restore activation (4.3), signed updates (4.4), the installer and the three Windows deployment models (4.5: standalone, central server, separate application and database servers), Linux server deployment (ARCHITECTURE.md line 39), desktop offline drafts (4.7), performance validation (5.1), ALL UI/UX and design-fidelity work (4.8 and every screen of both batches: 36 remaining units), human and native evidence (V-1 to V-6), documentation, traceability and the release acceptance (5.3, sections A to J), plus the shared lead service that serves both batches' migrations (`T-ADM-002`). It contains no posting, costing, document or reporting back end (BATCH-1). Grouping rule: these tasks are consumers of one installer layout, one set of keys and hosts, one security review and one validation evidence chain (matrix: PLAT depends on PLAT 30 times and on CORE 8 times; UI and REL are leaves that depend on both batches).

Design continuity (Cloud): UI work does not depend on Codex or any external provider. The owner-approved Revision 4/5 package, `docs/UI-UX-DESIGN-SPECIFICATION-v1.0.md` and `docs/DESIGN-FIDELITY-DOD.md` stay the binding baseline; Cloud prepares the missing screen specifications on reusable page patterns (`design/`: DS-00 common patterns first, per-screen specs only for genuinely new workflows) and the shared component requests (`T-UI-009`). Local implements `T-UI-002..006` directly on the approved system and shared `packages/ui` (ALLOCATION-V2 s1; new shared components, tokens or tabs only by request to Cloud); Cloud implements `T-UI-001`, `T-UI-007`, `T-UI-008`, `T-UI-009`, runs the Playwright geometry/screenshot gates for pushed Local heads, and performs the independent design-fidelity review (the approved references are inspected, never the spec alone).

## 2. Numbers (ESTIMATE)

| Measure | BATCH-2 |
|---|---|
| Tasks | 63 (of 143; +T-UI-008, T-UI-009) |
| Open slices consumed / slices to wire or activate | 33 of 129 / 35 of 185 |
| Agent-hours realistic (optimistic / conservative) | 1,182 (635 / 2,674); includes 12 h of T-IDN-005, which is outside Release 1 (D-080 (7), do not start) |
| Of which executed by Local (ALLOCATION-V2: T-UI-002..006 208 h, T-LNX-002/004/005 36 h, the other class-L tasks 20 h, plus a 40 h residual Local share of the mixed tasks incl. the test/document parts of T-QA-005..008) | about 304 h (class L 264 h plus the 40 h residual share of class M); the remaining about 878 h are Cloud-owned |
| Tasks needing a migration or exact-SQL authorization (Y) | 7 |
| Startable at once (rows labelled `L0 READY-NOW`, excluding T-IDN-005, see sections 4 and 4.1) | 11 tasks, 196 h (the former 9 plus T-LNX-001, unblocked by the accepted Linux direction, and T-UI-009) |
| Of the hours: agent preparation of owner-run or human evidence (Windows VM runs, sign-offs, specialist package) | about 180 h; the owner's and specialists' own time is NOT counted |

## 3. Roadmap phases covered

4.1 (5 open, 3 to activate), 4.2 (6, 6), 4.3 (0, 13), 4.4 (3, 3), 4.5 (7, 4; installer E5 to E11 plus three deployment models), 4.7 (5), 4.8 (UI), 5.1 (1, 3), 5.2 (3, 3), 5.3, slices 3.18 g, 3.19 g and 3.27 M11 (screens), the Linux deployment items (no slice), V-1 to V-13 evidence.

## 4. Tasks

| ID | Name | State | Exec | Start condition | Blocked until (Batch-0 / owner) | Effort r (o/c) h | Mig | FE | Owner |
|---|---|---|---|---|---|---|---|---|---|
| T-ACC-009 | Professional accounting validation package V-13/V-48 (prepare; specialist engaged by owner) | 8 | C | L0 BLOCKED: Batch-0/owner | DP-22; Q-ACC-017, Q-ACC-016 (specialist and sources) | 24 (13/54) | N | N | Y: owner arranges specialist |
| T-ADM-002 | Migration number allocation and exact-SQL request packages; generators with --check | 8 | C | L0 BLOCKED: Batch-0/owner | DP-12; DP-13; DP-14; DP-15; DP-16; DP-17 | 20 (11/45) | Y | N | Y: each hash |
| T-IDN-002 | 4.1 S6b emergency account create/activate/deactivate/rotate, allow-list, session flag, alerts | 6 | C | L0 READY-NOW | Q-IDN-005 | 10 (5/23) | N | N | N |
| T-IDN-003 | 4.1 S7b mfa-dr-reset command, installation id, key registry, runbook; register DrTokenVerifier | 6 | C | L0 READY-NOW | Q-IDN-005, Q-SEC-007 | 8 (4/18) | N | N | N |
| T-IDN-004 | 4.1 S8 key-retire and restore.execute approvals wired, runbook | 6 | M | L0 READY-NOW | Q-BKP-002, Q-SEC-007 | 6 (3/14) | N | N | N |
| T-IDN-005 | 4.1 optional Active Directory/Kerberos sign-in | 6 | C | OUT OF RELEASE 1 (D-080 (7)); DO NOT START unless the owner reverses Q-IDN-003 | Q-IDN-003 (AD in Release 1 scope?) | 12 (6/27) | U | N | N (decided, D-080) |
| T-LIC-001 | 4.2 D-569 remediation B1-B9 and independent exact-head security re-review of licensing | 6 | C | L0 READY-NOW | DP-13; DP-21 | 40 (22/90) | N | N | N |
| T-LIC-004 | 4.2 central licensing service hosting package and key custody | 8 | C | L0 BLOCKED: Batch-0/owner | DP-21 | 16 (9/36) | N | N | Y: hosting+custody |
| T-LNX-001 | Linux server package: systemd unit, environment file, build/packaging script | 6 | L | L0 READY-NOW | Q-LNX-001/002 accepted (R3); DP-24 only for the T-LNX-006 and 5.1 environments | 20 (11/45) | N | N | N |
| T-QA-005 | 4.0 V-7 remainder: preferences and assistance-guide real-backend scenarios | 6 | M | L0 READY-NOW | Q-QA-004 | 8 (4/18) | N | Y | N |
| T-QA-008 | Traceability and evidence refresh (RELEASE1-TRACEABILITY stale since 2026-12-11; roadmap-evi... | 6 | M | L0 READY-NOW | Q-QA-003 | 14 (8/32) | N | N | N |
| T-QA-010 | Pre-merge target-platform validation program and final integration CI management (SHA-pinned... | 7 | C | L0 BLOCKED: Batch-0/owner | Q-QA-003 | 30 (16/68) | N | N | N |
| T-SEC-001 | 5.2 SA-04 (pin Actions by SHA) and SA-05 (cargo-audit job) protected diffs; C-1/C-3/C-5/C-6 ... | 8 | C | L0 BLOCKED: Batch-0/owner | DP-20 | 10 (5/23) | N | N | Y: protected diffs, label |
| T-SEC-004 | V-10/V-11 independent approver identity and workflow-file protection mechanism (release bloc... | 8 | C | L0 BLOCKED: Batch-0/owner | DP-25 | 8 (4/18) | N | N | Y: owner |
| T-SEC-005 | CT-4 residual hardening (V-55, V-58, V-19), Local lows, launcher lows | 6 | M | L0 READY-NOW | Q-SEC-001, Q-SEC-002 | 10 (5/23) | N | N | N |
| T-SEC-006 | Installer exemption patch hash authorization (DP-18) | 8 | C | L0 BLOCKED: Batch-0/owner | DP-18 | 2 (1/5) | N | N | Y |
| T-UI-001 | UI fidelity closure: F-3 short-height panel, RM-5-F3, RM-8a-1..4, RM-8b, RM-8d, RM-8e, scrol... | 6 | C | L0 READY-NOW | Q-UI-005 (CV-REF baseline status) | 56 (30/127) | N | Y | Y: pins via owner label |
| T-UPD-001 | 4.4 signed release pipeline: signing and key custody | 8 | C | L0 BLOCKED: Batch-0/owner | DP-21 | 8 (4/18) | N | N | Y: key custody |
| T-WIN-007 | 4.5 E10 desktop first-run backend address dialog | 6 | C | L0 READY-NOW | Q-DSK-002 | 8 (4/18) | N | Y | N |
| T-WIN-010 | E4-S1 installer layout questions answered; installer ACL decisions | 8 | C | L0 BLOCKED: Batch-0/owner | DP-23 | 2 (1/5) | N | N | Y |
| T-BKP-001 | 4.3 slice 7 cutover persistence (system migration 0052 proposed) and CUTOVER-ACT activation | 3 | C | L1 AFTER: ADM-002 | DP-16; DP-25 | 14 (8/32) | Y | N | Y: exact SQL + activation |
| T-IDN-001 | 4.1 S5b lost-authenticator recovery workflow (file, approve with evidence, cancel, execute, ... | 8 | C | L1 BLOCKED: Batch-0/owner | DP-12; Q-IDN-001 (S5 option) | 14 (8/32) | Y | N | Y: DP-12 + exact SQL + protected diff |
| T-IDN-006 | 4.1 wiring and activation: S5a notices gate (D-575), exact GRANT D-597 mark-read, S6a | 2 | C | L1 AFTER: ADM-002 | DP-12 D-3/D-597 | 6 (3/14) | Y | N | Y: exact GRANT |
| T-LIC-002 | 4.2 L4a/L4b migrations: licence state (system 0050 proposed, status_token), Trial counter (c... | 8 | C | L1 BLOCKED: Batch-0/owner | DP-13 | 20 (11/45) | Y | N | Y: exact SQL |
| T-LIC-006 | 4.2 wiring/activation of verifier, gate, state (6 unwired slices) and licensing CI patches (... | 3 | C | L1 AFTER: LIC-001 | DP-19 | 14 (8/32) | N | N | Y: protected workflow patches |
| T-LNX-002 | Linux TLS/reverse-proxy templates and external PostgreSQL connectivity check | 6 | L | L1 AFTER: LNX-001 | Q-LNX-002, Q-SEC-005, Q-SEC-006 | 12 (6/27) | N | N | N |
| T-LNX-003 | Linux health/readiness endpoints (Cloud-owned route reservation) | 6 | M | L1 AFTER: LNX-001 | Q-LNX-003 | 6 (3/14) | N | N | N |
| T-LNX-004 | Linux log/audit/attachment path permissions and backup scheduling units | 6 | L | L1 AFTER: LNX-001 | Q-LNX-004, Q-BKP-005 | 12 (6/27) | N | N | N |
| T-QA-011 | Human sign-offs and native acceptance: V-3 screen reader, V-5/V-6 Arabic terminology, RM-9/R... | 8 | C | L1 BLOCKED: Batch-0/owner | Q-UI-001, Q-UI-002, Q-QA-008 | 40 (22/90) | N | N | Y: owner/humans |
| T-WIN-001 | 4.5 E5 secure key and credential generation/storage | 6 | M | L1 AFTER: WIN-010 | DP-23; Q-WIN-002, Q-SEC-007 | 12 (6/27) | N | N | Y: E4-S1 answers |
| T-WIN-008 | 4.5 E11 safe uninstall preserving data: merge installer executors branch, exemption patch, W... | 4 | C | L1 AFTER: SEC-006 | DP-18 | 10 (5/23) | N | N | Y: DP-18 hash + owner Windows run |
| T-BKP-002 | 4.3 retention apply (4.3-ACT), S8d-3 operations rows (R2), lost-tail accounting review (R3) | 3 | C | L2 AFTER: IDN-001 | DP-16; DP-25 | 10 (5/23) | Y | N | Y |
| T-QA-006 | SRS 21 scenarios 21.8-21.10 (single-company restore, cascading menus, physical-name drills) | 7 | M | L2 AFTER: BKP-001 | Q-QA-004 | 14 (8/32) | N | Y | N |
| T-UI-003 | UI designers (report designer 2, print-template designer 2) and shared print preview | 7 | L | L2 AFTER: RPT-006,PRT-001 | Q-RPT-007, Q-UI-001 | 32 (17/72) | N | Y | N |
| T-WIN-002 | 4.5 E6 integrated install/config wizard | 7 | C | L2 AFTER: WIN-001 | DP-23 | 20 (11/45) | N | Y | Y |
| T-DSK-001 | 4.7 offline drafts: contract, data model, migration (4.7-Q1) | 7 | C | L3 AFTER: AR-002,ADM-002 | Q-DSK-001 (4.7-Q1) | 8 (4/18) | Y | N | Y |
| T-LIC-003 | 4.2 L5 activation flow and Trial counter wiring behind the gate (D-595 option A) | 7 | C | L3 AFTER: LIC-002,ACC-001 | DP-10; DP-13 | 20 (11/45) | N | N | Y |
| T-UI-002 | UI reports screens (11 units: operational, tax, valuation, statement, ageing, cheque, aggreg... | 7 | L | L3 AFTER: RPT-004,RPT-001 | Q-RPT-001, Q-UI-001 | 88 (48/199) | N | Y | N |
| T-UI-004 | UI operations screens (bank reconciliation 2, recurring 1, allocation 1) | 7 | L | L3 AFTER: CASH-006,PRT-002,AR-001 | Q-CASH-010, Q-UI-001 | 32 (17/72) | N | Y | N |
| T-WIN-003 | 4.5 E7 PostgreSQL installation by the installer | 7 | C | L3 AFTER: WIN-002 | DP-23 | 18 (10/41) | N | N | Y |
| T-WIN-006 | 4.5 hosting wiring: invoke WindowsServiceHost (E2), E3, E4 from installer; Web host headers | 3 | C | L3 AFTER: WIN-002 | DP-23 | 8 (4/18) | N | N | N |
| T-DSK-002 | 4.7 local store and queue in Tauri adapter | 7 | C | L4 AFTER: DSK-001 | Q-DSK-001 | 10 (5/23) | N | Y | N |
| T-LIC-005 | 4.2 L6-L10 remainder (offline activation, transfer, support policy, L10 restore rule) | 7 | C | L4 AFTER: LIC-003 | Q-LIC-008 | 14 (8/32) | N | N | N |
| T-SEC-002 | 5.2 independent security review of the hardening head (and final tree) | 7 | C | L4 AFTER: LIC-001,LIC-006,IDN-001,ACC-008 | Q-QA-009 | 30 (16/68) | N | N | N |
| T-SEC-003 | 5.2 activation: SA-08 hosting header with production Web host; SA-09/10 strict mode procedures | 2 | C | L4 AFTER: WIN-006 | Q-QA-009, Q-SEC-005 | 6 (3/14) | N | N | N |
| T-WIN-004 | 4.5 E8 licensing/Trial wizard step | 7 | C | L4 AFTER: WIN-002,LIC-003 | Q-WIN-003 | 8 (4/18) | N | Y | N |
| T-WIN-005 | 4.5 E9 signed packages, update, rollback, upgrade tests | 7 | C | L4 AFTER: UPD-001,WIN-003 | DP-21; DP-23 | 20 (11/45) | N | N | Y: certificate |
| T-WIN-011 | Deployment models: Windows central server and separate application/database servers (service... | 7 | C | L4 AFTER: WIN-003,WIN-006 | DP-23; Q-WIN-004, Q-WIN-005 (server models scope) | 14 (8/32) | N | N | Y |
| T-DSK-003 | 4.7 sync and conflict handling | 7 | C | L5 AFTER: DSK-002 | Q-DSK-001 | 5 (3/11) | N | Y | N |
| T-QA-004 | 5.1 reference-environment run, P95 report (8 vCPU, 32 GB, 500 GB; 60-minute load) | 6 | C | L5 AFTER: QA-005,ACC-004 | DP-24 | 8 (4/18) | N | N | Y: environment |
| T-QA-007 | User and administrator documentation (RELEASE1-ACCEPTANCE J): installation, backup/restore, ... | 7 | M | L5 AFTER: WIN-005,LIC-003,ADM-004 | Q-QA-005 | 36 (19/81) | N | N | N |
| T-UI-005 | UI commercial screens (purchasing 2, sales 2) and cheque write / receivable settlement screens | 7 | L | L5 AFTER: PUR-002,SAL-003,CASH-005 | Q-SAL-001, Q-UI-001 | 32 (17/72) | N | Y | N |
| T-UI-006 | UI FX, cheque and inter-branch screens (3.18 g, 3.19 g, 3.22 branch screens) plus NC setting... | 7 | L | L5 AFTER: FX-003,CASH-004,AR-007 | Q-FX-008, Q-UI-001 | 24 (13/54) | N | Y | N |
| T-UPD-002 | 4.4 install integration: apply ports supplied by 4.5, readiness prerequisites (9 unbuilt) | 7 | C | L5 AFTER: WIN-005 | Q-UPD-004 | 10 (5/23) | N | N | N |
| T-WIN-009 | Windows validation program: V-1 Tauri launch smoke, V-2 clean install/upgrade on real Window... | 8 | C | L5 BLOCKED: Batch-0/owner | DP-24; Q-WIN-005 | 90 (49/203) | N | N | Y: owner VM |
| T-BKP-003 | 4.3 acceptance items G.1-G.4: production recovery test with offline kit, TLS to DB during ba... | 2 | C | L6 AFTER: BKP-001,WIN-009 | DP-25 | 20 (11/45) | N | N | Y: REL-ACC |
| T-LNX-005 | Linux upgrade/rollback runbook and smoke script | 7 | L | L6 AFTER: LNX-002,UPD-002 | Q-LNX-002, Q-LNX-003 | 12 (6/27) | N | N | N |
| T-UPD-003 | 4.4 update UI contracts | 7 | M | L6 AFTER: UPD-002 | Q-UPD-003, Q-UPD-004 | 3 (2/7) | N | N | N |
| T-LNX-006 | Linux target-platform validation (pre-merge rule): install, upgrade, backup/restore on a rea... | 8 | C | L7 BLOCKED: Batch-0/owner | DP-24 | 10 (5/23) | N | N | Y: environment |
| T-UI-007 | UI licensing (2), update, security-notice/approval inbox (CT-2-F6), File>Migrate wizard (M11... | 7 | C | L7 AFTER: LIC-003,UPD-003,IDN-006,MIG-008 | Q-LIC-005, Q-UI-001 | 48 (26/108) | N | Y | N |
| T-UI-008 | Access administration page (roles, members, policy tabs; DS-16) (NEW; confirmed in scope by the owner 2026-12-14, D-634: access/role/preset administration page using the approved reusable administration page patterns, no visual redesign) | 7 | C | L1 AFTER: UI-009,ADM-001 | Sitting A (preset content only); D-254; D-096 | 24 (13/54) | N | Y | Y: preset content |
| T-UI-009 | Shared UI component and pattern requests from the design specs (dialog, banner slot, stepper, grouped checklist, print-preview frame; candidates verified by the lead first) (NEW) | 6 | C | L0 READY-NOW | none | 16 (9/36) | N | Y | N |
| T-QA-009 | Final regression, release-candidate checklist and acceptance record (A-J) | 7 | C | L8 AFTER: QA-007,SEC-002,ACC-008,QA-001,QA-002,QA-003,QA-006,QA-004,QA-008,WIN-009,LNX-006,ACC-009,BKP-003,QA-011 | DP-22; DP-25 | 20 (11/45) | N | N | Y: final acceptance |

### 4.1 What can proceed immediately and what is blocked

**Startable at once** (11 tasks, 196 h: the rows of section 4 labelled `L0 READY-NOW`, without T-IDN-005): IDN-002, IDN-003, IDN-004, SEC-005, LIC-001, WIN-007, QA-005, QA-008, UI-001, LNX-001, UI-009. Not startable: T-IDN-005 (OUT OF RELEASE 1, D-080 (7), DO NOT START unless the owner reverses Q-IDN-003); every `AFTER`/`BLOCKED` row waits for its gate.

**Blocked, and until what** (a task is blocked when its state is owner-blocked or a technical prerequisite is itself blocked; the unblocking item is the first gate on its chain):

| Task | Blocked until |
|---|---|
| ACC-009 | answer or evidence: DP-22; Q-ACC-017, Q-ACC-016 (specialist and sources) |
| ADM-002 | answer or evidence: DP-12; DP-13; DP-14 |
| IDN-001 | answer or evidence: DP-12; Q-IDN-001 (S5 option); prerequisite task(s) ADM-002, SEC-001 |
| IDN-006 | prerequisite task(s) ADM-002 |
| SEC-001 | answer or evidence: DP-20 |
| SEC-002 | prerequisite task(s) IDN-001, ACC-008 |
| SEC-003 | prerequisite task(s) WIN-006 |
| SEC-004 | answer or evidence: DP-25 |
| LIC-002 | answer or evidence: DP-13; prerequisite task(s) ADM-002 |
| LIC-003 | prerequisite task(s) LIC-002, ACC-001 |
| LIC-004 | answer or evidence: DP-21 |
| LIC-005 | prerequisite task(s) LIC-003 |
| BKP-001 | prerequisite task(s) ADM-002 |
| BKP-002 | prerequisite task(s) IDN-001 |
| UPD-001 | answer or evidence: DP-21 |
| UPD-002 | prerequisite task(s) WIN-005 |
| UPD-003 | prerequisite task(s) UPD-002 |
| WIN-001 | prerequisite task(s) WIN-010 |
| WIN-002 | prerequisite task(s) WIN-001 |
| WIN-003 | prerequisite task(s) WIN-002 |
| WIN-004 | prerequisite task(s) WIN-002, LIC-003 |
| WIN-005 | prerequisite task(s) UPD-001, WIN-003 |
| WIN-006 | prerequisite task(s) WIN-002 |
| WIN-008 | prerequisite task(s) SEC-006 |
| WIN-009 | answer or evidence: DP-24; Q-WIN-005; prerequisite task(s) WIN-005, WIN-008 |
| WIN-011 | prerequisite task(s) WIN-003, WIN-006 |
| WIN-010 | answer or evidence: DP-23 |
| SEC-006 | answer or evidence: DP-18 |
| LNX-005 | prerequisite task(s) UPD-002 |
| LNX-006 | answer or evidence: DP-24; prerequisite task(s) LNX-005 |
| DSK-001 | prerequisite task(s) AR-002, ADM-002 |
| DSK-002 | prerequisite task(s) DSK-001 |
| DSK-003 | prerequisite task(s) DSK-002 |
| QA-007 | prerequisite task(s) WIN-005, LIC-003 |
| QA-009 | prerequisite task(s) QA-007, SEC-002, ACC-008, QA-001, WIN-009, LNX-006, ACC-009, QA-011 |
| QA-011 | answer or evidence: Q-UI-001, Q-UI-002, Q-QA-008 |

## 5. Required implementation order (internal milestones)

| Milestone | Content (tasks) | Entry condition | Exit condition |
|---|---|---|---|
| P1 Foundations startable now | `T-LIC-001` (D-569 remediation B1 to B9 and the independent exact-head re-review), `T-UI-001` (fidelity closure), `T-UI-009` (shared component requests), `T-IDN-002/003/004`, `T-SEC-005`, `T-WIN-007`, `T-LNX-001`, `T-QA-005/008` (the `L0 READY-NOW` rows; `T-UI-002..008`, `T-LNX-002..004`, `T-QA-004/006/010` wait for their `AFTER`/`BLOCKED` gate) | none | re-review record with no High/Medium; fidelity rows verified with AR/EN evidence |
| P2 Owner sitting items | `T-SEC-001` (DP-20 protected diffs), `T-WIN-010` and `T-SEC-006` (DP-23, DP-18), `T-LIC-004` (DP-21), `T-UPD-001`, `T-ADM-002` (allocation and generators, DP-12..17), `T-IDN-001` option (DP-12) | owner sittings C, D, E | hashes authorized exactly; label applied by the owner only |
| P3 Installer and licensing build | `T-WIN-002/003/004/006/007/011`, `T-LIC-002/003/005/006`, `T-IDN-001/005/006`, `T-BKP-001/002`, `T-UPD-002/003`, `T-DSK-001..003` | P1/P2 answers; `T-ACC-001` for the Trial counter (BATCH-1, E7) | installer builds on the target; licensing gate wired behind its switch |
| P4 UI against contracts | `T-UI-002..006` (Local, directly on the Revision 5 system and shared components; Cloud runs the geometry/screenshot gates and the design-fidelity review), `T-UI-007`, `T-UI-008` (Cloud) | contracts (exist), BATCH-1 route availability for real-backend E2E | screens with mock-API tests AR RTL and EN LTR, three sizes, geometry gate; real-backend E2E after BATCH-1 wiring |
| P5 Target-platform evidence and release | `T-WIN-005/008/009`, `T-LNX-005/006`, `T-BKP-003`, `T-QA-004` run, `T-QA-006/007`, `T-SEC-002` independent review of the final hardening head, `T-SEC-004`, `T-ACC-009` specialist package, `T-QA-011`, `T-QA-009` | BATCH-1 merged and validated (E6, E9 to E14); owner VM and environments | release acceptance record with A to J met or NOT VERIFIED with the missing means named |

## 6. Internal dependencies (summary)

Longest chain (202 h of agent work plus owner time): `T-WIN-010` > `T-WIN-001` > `T-WIN-002` > `T-WIN-003` > `T-WIN-005` > `T-WIN-009` > `T-BKP-003` > `T-QA-009`; branch: `T-WIN-005` > `T-UPD-002` > `T-LNX-005` > `T-LNX-006` > `T-QA-009`. Licensing: `T-LIC-001` > `T-LIC-002` > `T-LIC-003` > `T-WIN-004`. Identity: `T-IDN-001` (needs `T-ADM-002` and `T-SEC-001`) > `T-BKP-002`. UI: `T-UI-002..008` each depend on `T-UI-009` and on contracts and (for real-backend completion) on BATCH-1 tasks.

## 7. Cross-batch dependencies

BATCH-2 depends on BATCH-1 in 25 edges (E6 to E28, E31 and E32 of `CROSS-BATCH-DEPENDENCIES.md`): `T-LIC-003` needs `T-ACC-001` (Trial counts posted transactions); `T-DSK-001` needs `T-AR-002`; `T-QA-004` needs `T-ACC-004`; `T-QA-007` needs `T-ADM-004`; `T-SEC-002`/`T-QA-009` need the activation pack and the validation tests; 16 UI edges. BATCH-1 depends on BATCH-2 in seven edges (E1 to E5, E29, E30).

## 8. Existing approved contracts to respect (do not re-decide)

`docs/PHASE-4.1.md`, `docs/PHASE-4.2-LICENSING-ARCHITECTURE.md` and `docs/PHASE-4.2-D569-BLOCKER-AUDIT.md` (B1 to B9), `docs/PHASE-4.3.md` and `docs/owner-requests/CP-9A-BACKUP-OWNER-REQUESTS.md`, `docs/PHASE-4.4.md`, `docs/PHASE-4.5-E4-INSTALLER-LAYOUT.md` and `docs/PHASE-4.5-EARLY-PREVIEW-PLAN.md` (D-544 secure fail-closed defaults), `docs/RELEASE1-ACCEPTANCE.md` A to J, `docs/PRE-MERGE-TARGET-VALIDATION.md`, `docs/VERIFICATION-BACKLOG.md` (V-1 to V-13, V-38, V-48), `docs/UI-UX-DESIGN-SPECIFICATION-v1.0.md`, `docs/DESIGN-FIDELITY-DOD.md`, `docs/QA/design-fidelity-audit/REMEDIATION-ROADMAP.md` and `RM-8-READY-2026-12-14.md`, `docs/VISUAL-LOCALIZATION-QA.md`, `docs/SECURITY-AUDIT-5.2-PREP-2026-12-11.md`, owner decisions D-446/D-447 (workspace, calculator), D-610 to D-615 (F-1 to F-6), D-626 (native acceptance deferred to RC1), D-569, D-595, D-596, D-597, D-599, SRS 2, 15, 16, 17, 18.

## 9. Required Batch-0 answers and owner items

| Item | Gist | Gates tasks of this batch |
|---|---|---|
| DP-10 | D-595 wiring questions | LIC-003 |
| DP-12 | 4.1 S5 session-revoke reason (schema + guard) | ADM-002, IDN-001, IDN-006 |
| DP-13 | Licensing SQL (0049/0050, 0076, L4b) | ADM-002, LIC-001, LIC-002, LIC-003 |
| DP-14 | M2b system migration 0049 exact hash | ADM-002 |
| DP-15 | S6 rev6 register SQL exact hash | ADM-002 |
| DP-16 | Backup R1/R2 (cutover persistence, operation rows) | ADM-002, BKP-001, BKP-002 |
| DP-17 | Recurring-template and report-designer migrations | ADM-002 |
| DP-18 | Installer exemption patch hash | WIN-008, SEC-006 |
| DP-19 | Licensing CI protected patches | LIC-006 |
| DP-20 | Consolidated protected diffs and label | SEC-001 |
| DP-21 | Licensing hosting, key custody, signing | LIC-001, LIC-004, UPD-001, WIN-005 |
| DP-22 | Accounting specialist engagement | ACC-009, QA-009 |
| DP-23 | 4.5 E4-S1 installer layout questions | WIN-001, WIN-002, WIN-003, WIN-005, WIN-006, WIN-011, WIN-010 |
| DP-24 | Linux scope and 5.1 reference environment | WIN-009, LNX-001, LNX-006, QA-004 |
| DP-25 | Activations and release-time items | SEC-004, BKP-001, BKP-002, BKP-003, QA-009 |

## 10. Database changes

PROPOSED: system 0050 `T-LIC-002`, 0051 `T-IDN-001`, 0052 `T-BKP-001`, further system numbers for `T-BKP-002` and L4b when drafted; company 0076 `T-LIC-002` (Trial counter); `T-DSK-001` (4.7) unverified. All exact-SQL, generator with `--check`, independent review, owner hash; `T-ADM-002` runs the register for BOTH batches. `T-IDN-001` option A additionally needs a protected `MigrationGuard` change allowing one named `DROP CONSTRAINT` (DP-12, DP-20).

## 11. Backend, frontend, integration and activation

Backend: licensing flows and service hosting, identity recovery/emergency/DR reset, installer executors and keys, update integration, Linux packaging and health endpoints, offline-draft contract. Frontend: 16 tasks (`T-UI-001..009`, wizard, first-run dialog, offline queue, QA specs): built once for Web and Tauri on the shared design system; reuse of `Combobox`, `Pagination`, `DataTable`, `Tabs`; tests in AR and EN; screenshots in both locales at 1920x1080, 1366x768, 960x600 opened and inspected; design-fidelity evidence per `docs/DESIGN-FIDELITY-DOD.md`; typecheck, production build, `tools/verify/check-qa.js`, the whole Playwright smoke suite. Integration/activation: licensing verifier/gate/state wiring behind the Trial switch, 4.1 notices and first-approver paths, backup cutover and retention (CUTOVER-ACT, 4.3-ACT stay owner-gated), apply engine ports, installer service host.

## 12. Validation required

Local (per milestone and once per batch): `scripts/ops/local-ci.sh` for what it reproduces; UI geometry/visual/E2E suites; PostgreSQL only via the sanctioned entries. Target-platform (pre-merge rule, evidence bound to the exact head): Windows 11 and Windows Server for installer, service, desktop and Tauri (owner VM or verified Windows runner; V-1, V-2, V-4), a real Linux server for the Linux package, browsers and geometry gates for UI, real PostgreSQL for schema; the lead gives the owner SHA-256-pinned commands before merge. Security: independent exact-head security review (Opus) of licensing and of the final hardening head; no Critical/High. Performance: the 5.1 reference run (8 vCPU, 32 GB, 500 GB SSD, 5 companies, 50 sessions, 60-minute load) or NOT VERIFIED. Human: V-3 screen reader, V-5/V-6 Arabic terminology, owner visual sign-off, specialist accounting validation V-13/V-48: never claimed without the human evidence.

## 13. Effort and duration (ESTIMATE)

Agent-hours (human-equivalent ESTIMATE, not execution time) 1,182 realistic (635 / 2,674), of which 12 h (T-IDN-005) are outside Release 1. Lane model: the Cloud-owned share (about 878 h, which includes T-UI-001/007/008/009 and the Cloud gates and reviews of Local UI) on four productive agents is about 28 to 35 calendar days; the Local share (about 304 h) is paced by Cloud review, about 3 to 7 working days of Local runtime at the measured 1/7 to 1/24 ratio; external allowances not in agent hours (audit section 12.1): owner VM and signing certificate 5 / 14 / 35 days, RC allowance (5.1 run, security review, V-3, V-5/V-6) 14 / 28 / 60 days, final soak 7 / 14 / 30 days. The realistic path to "feature complete and merged" is bound by the Cloud lane, about 4 to 5 weeks after the owner's sittings; the release tail is external.

## 14. Definition of completion

(a) every task of section 4 merged on the integration branch with its definition of completion; (b) licensing: D-569 cleared by an independent exact-head security re-review recorded, activation flows working with the Trial limits enforced server-side (1 company, 2 users, 1 branch, 1 warehouse, 100 posted transactions); (c) Windows standalone, central server and separate app/DB server models installable, upgradable and uninstallable preserving data, evidence on real Windows bound to the head; Linux server package installed and validated on a real Linux server (or the owner de-scopes it, DP-24); (d) signed update with rollback verified; backup/restore acceptance G.1 to G.4 evidenced; (e) all screens of both batches delivered with design-fidelity evidence, AR RTL and EN LTR identical in function, geometry gates green; (f) RELEASE1-ACCEPTANCE sections A to J each met or recorded NOT VERIFIED with the missing means named (never estimated); final acceptance remains the owner's.

## 15. Idle check: what can start on day 0

The environment that executes BATCH-2 can start 11 tasks (196 h) without any owner answer or unfinished prerequisite: `T-LIC-001`, `T-UI-001`, `T-UI-009`, `T-LNX-001`, `T-IDN-002/003/004`, `T-SEC-005`, `T-WIN-007`, `T-QA-005/008`. `T-IDN-005` is out of Release 1 (D-080 (7)) and `T-LNX-001` is startable (accepted Linux direction); the other tasks wait for their gate in section 4. The first owner-gated items are `T-WIN-010/SEC-006` (sitting E/D), `T-SEC-001` (D) and `T-ADM-002` (C).

## 16. Update after the Batch 0 reconciliation and ALLOCATION-V2 (2026-12-14; ESTIMATE, no commitment)

Documentation only; nothing here is an owner approval. Codex is not a dependency anywhere in this plan.

**16.1 Shared contracts.** UI tasks consume `docs/api-contracts/*` and both message catalogs; a field, filter, refusal code or permission a spec cites that is missing is a contract request to the batch that owns the route (BATCH-1) or to Cloud for BATCH-2 routes (update HTTP contract `T-UPD-003`, licensing, notices, backup). Shared UI contract: `packages/ui` (DataTable, Tabs, Field sizing, Combobox, SearchPicker, WorkspaceFrame); additions only via `T-UI-009`.

**16.2 Required decisions and the milestone where each becomes necessary.**

| Milestone | Decision or authorization | Needed for |
|---|---|---|
| P1 | Q-LNX-001/002 accepted (R3); sitting A is NOT needed for P1 | LNX-001 start |
| P2 | R3-5 exact-artifact authorizations (Q-IDN-001/002, Q-LIC-003/004, Q-BKP-001/002, Q-WIN-001, Q-SEC-002 hashes), preset matrix and migration (Q-ADM-001/003, one D-254 authorization); Q-ADM-010 allocation; DP-20 protected diffs; R3-7 (D-279 (4) certificate model, Q-SEC-005) | ADM-002, IDN-001, SEC-001, LIC-002, BKP-001/002, SEC-006 |
| P3 | R3-6 signing certificate and key custodian (Q-UPD-001/002; gates release only, development continues unsigned); licensing hosting and prices (Q-LIC-002/006; T-LIC-004 stays design-only until decided); DP-23 installer layout | WIN, UPD, LIC |
| P4 | Sitting A preset content for T-UI-008; Q-SAL-004 (D3 approved 2026-12-14; backend T-SAL-004) for tracked-line entry (DS-03); Q-FX-008 and the FX contract (DS-08); cheque write routes (DS-04) | UI-005/006/008 |
| P5 | Q-SEC-009 (0072), Q-BKP-004 (4.3-ACT, CUTOVER-ACT, REL-ACC), Q-BKP-003, Q-WIN-002 (D-544 acceptance), owner VM (Q-ADM-011 choice A/B/C), V-3/V-5/V-6 evidence, final acceptance signatory (Q-QA-003), professional accounting validation (V-13/V-48, R1 R-1/R-2 questions added to `T-ACC-009`) | WIN-009, LNX-006, QA-004, QA-009 |

**16.3 Authorizations required (none granted here):** exact-hash SQL for each system/company migration of the batch, protected-file diffs (sitting D: DP-18/19/20), signing, activation instructions; platform validations by the owner on real Windows and real Linux (NOT VERIFIED until evidenced).

**16.4 Design references per task.** T-UI-002 DS-01 (and DS-07 allocation read); T-UI-003 DS-09, DS-10; T-UI-004 DS-05, DS-06, DS-07; T-UI-005 DS-02, DS-03, DS-04; T-UI-006 DS-04, DS-07, DS-08; T-UI-007 DS-11, DS-12, DS-13, DS-14; T-WIN-002/004 DS-15; T-UI-008 DS-16; all screens DS-00. The specs are derived and `NEEDS FIDELITY REVIEW`; no approved per-screen design exists for these, only the Revision 4/5 baseline, so each UI PR still carries the evidence of `docs/DESIGN-FIDELITY-DOD.md`.

**16.5 Design effort and critical path on page patterns (ESTIMATE).** Design preparation is organised by reusable page patterns (document editor, transaction screen, data table, master-data form, report, settings/admin page, dialog), not 16 independent per-screen designs: DS-00 plus per-screen deltas only for genuinely new workflows (report and print designers, bank-reconciliation matching, FX revaluation preview, migration and install wizards, licensing, update, approval inbox). Human-equivalent about 60 h for the remaining deltas and component requests (inside `T-UI-009` and the Cloud lane; expected AI time about 1 to 3 days). It is not on the critical path, which stays the Windows platform chain (202 h) and the owner cycles; the UI chain is `T-UI-009` then `T-UI-002..006` each after its BATCH-1 backend.

**16.6 Definition of completion.** Section 14 plus: `T-UI-008` and `T-UI-009` merged; Local-executed screens delivered with the DOD evidence (reference and production screenshots, AR/EN, three sizes) and Cloud's gate runs recorded; the Linux package validated on a real Linux server or recorded NOT VERIFIED.
