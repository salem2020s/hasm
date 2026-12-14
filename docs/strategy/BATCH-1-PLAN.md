# BATCH-1 plan: financial, commercial and inventory core with its reporting, document and operations surface

Status: documentation only; a PROPOSAL for the lead and the Product Owner. Basis `origin/main` `bdaf9a99`. Task ids, evidence and definitions of completion are in `REMAINING-WORK-INVENTORY.md`; edges in `DEPENDENCY-MAP.md`; cross-batch edges in `CROSS-BATCH-DEPENDENCIES.md`; the recommendation of the executing environment in `ASSIGNMENT-RECOMMENDATION.md`. Labels: VERIFIED(source), ESTIMATE, PROPOSED, UNVERIFIED.

## 1. Scope in one paragraph

BATCH-1 contains everything that produces, posts, costs, reconciles, reports and prints business data: the commercial document framework and its activation (3.13), cash and cheques (3.14, 3.19, 3.20), purchasing (3.15), sales (3.16), receivables, allocation and inter-branch settlements (3.17, 3.22), FX differences (3.18), inventory costing, tracking and revaluation (3.8C, 3.8D, 3.8E), opening balances and legacy migration (3.27), attachments (3.12), the posting-gate activation program (D-214), the report, designer, print and recurring surface (3.23, 3.24, 3.25, 3.26, 3.21, LW-M14 wiring), the API/CLI reference (LW-M15), the real-backend scenario, invariant and gap tests (LW-M16, SRS 21.1 to 21.7, SRS 19) and the shared lead services that only this batch needs (permission/preset package, integration lanes). It does NOT contain platform, security, licensing, backup, update, installer, Linux, offline drafts, any UI screen or release acceptance (BATCH-2). Grouping rule: these tasks share one data model, one posting engine, the same migrations and the same owner decisions (VERIFIED matrix of `DEPENDENCY-MAP.md`: CORE depends on CORE 64 times and on PLAT only twice; SURF depends on CORE 9 times and on itself once).

## 2. Numbers (ESTIMATE; realistic hours with optimistic and conservative in brackets)

| Measure | BATCH-1 |
|---|---|
| Tasks | 80 (of 143; +T-SAL-004, T-RPT-007, T-CASH-008) |
| Open slices consumed / slices to wire or activate | 96 of 129 / 150 of 185 |
| Agent-hours realistic (optimistic / conservative) | 1,165 (619 / 2,643) |
| Of which executable by Claude Local inside its boundaries (ESTIMATE, Local-share factor) | about 511 h (class L 259 h plus 45 percent of class M 560 h = 252 h, formula of ALLOCATION-V2 section 1; the first draft figure was 505 h) |
| Of which Cloud-owned inside this batch (migration SQL, protected files, security/accounting review, activation, wiring, owner interface) | about 654 h (1,165 - 511) |
| Tasks needing a migration or exact-SQL authorization (Y or U) | 14 (T-CASH-008 added) |
| Tasks with an owner decision, hash, activation or owner-run item | see the table |
| Startable at once (rows labelled `L0 READY-NOW`: no owner answer, no unfinished prerequisite) | 11 tasks, 190 h |
| Calendar (ESTIMATE, see section 12) | Local lane about 3 to 9 working days of Local runtime for its share (511 h divided by 7 to 24, the ratio of audit-rate hours to measured commit-window hours for LW-M13 and LW-M14); Cloud-owned share about 39 calendar days on two to three Cloud agents |

Hours are scaled from the audit's slice rates and from my per-task judgement (inventory section 8); they exceed the audit's total for the same scope by about 50 percent because the enumeration is finer.

## 3. Roadmap phases covered

3.8C (3 open, 9 to activate), 3.8D (5, 10), 3.8E (1, 3), 3.12 (3, 3), 3.13 (27, 46), 3.14 (5, 3), 3.15 (2, 13), 3.16 (8, 4), 3.17 (7, 7), 3.18 (4 of 5; slice g is a UI screen, in BATCH-2), 3.19 (2 of 3; slice g in BATCH-2), 3.20 (2, 6), 3.21 (2, 4), 3.22 (3, 2), 3.23 (5, 6), 3.24 (3, 1), 3.25 (3, 4), 3.26 (2, 4), 3.27 (7 of 8; M11 wizard is UI), 4.6 (2, 6), the 9 NEW LW-M14 slices (wiring), the activation program, and the non-slice tasks listed in section 4.

## 4. Tasks

State = audit category (see inventory); Exec: L Local-executable, M mixed (Local code and tests, Cloud SQL/wiring/review), C Cloud-owned slice; Start condition = layer in the dependency map and the prerequisite tasks; "Blocked until" lists decision-package items (DP) and Batch-0 placeholders that gate the merge or the scope of the task (a task may start earlier with fail-closed defaults where the audit says so).

| ID | Name | State | Exec | Start condition | Blocked until (Batch-0 / owner) | Effort r (o/c) h | Mig | FE | Owner |
|---|---|---|---|---|---|---|---|---|---|
| T-ACC-010 | 3.12 attachments: key-rotation drill, 0072 activation, purge enablement, retention legal bas... | 6 | M | L0 READY-NOW | Q-SEC-003, Q-SEC-009 (D-600 retention basis); DP-25 | 14 (8/32) | N | N | Y: activation |
| T-ADM-001 | Permission, preset and export-code package (LW-M6, M12, M13, M14, allocations, migration.ana... | 8 | C | L0 BLOCKED: Batch-0/owner | DP-01; DP-02; DP-03; DP-05 | 16 (9/36) | Y | N | Y: per-code decisions + preset hash |
| T-ADM-004 | LW-M15 API reference (about 400 routes), Hasm.Admin CLI reference, permission/error catalogs... | 6 | L | L0 READY-NOW | DP-24 n/a | 40 (22/90) | N | N | N |
| T-ADM-005 | 4.6 S2 and S8 (diagnostics, operations) | 6 | L | L0 READY-NOW | Q-ADM-006, Q-ADM-007 | 10 (5/23) | N | N | N |
| T-ADM-007 | Close pending Lows of merged Batch-1/Batch-2 (PR #818 MERGED 2026-12-14 as a5952f7c, head e64bb245, 31 files, no feat... | 4 | C | L0 activation-gated | none | 2 (1/5) | N | N | N |
| T-ADM-008 | Local-environment tooling branches: console interactive launch (PR #806 closed unmerged, branch kept, 4a51c1c2) and direc... | 4 | C | L0 BLOCKED: Batch-0/owner | Q-ADM-011 | 4 (2/9) | N | N | Y: owner Windows/WSL run |
| T-AR-004 | 3.17 ageing/statement exports remainder and payables views | 6 | L | L0 READY-NOW | Q-AR-005, Q-AR-006 | 8 (4/18) | N | N | N |
| T-AR-005 | 3.22 clearing account mapping and approval rule (AR-35/P11) incl. M-E mapping drafts | 8 | M | L0 BLOCKED: Batch-0/owner | DP-07; Q-ACC-009 (P11 status) | 8 (4/18) | U | N | Y |
| T-CASH-001 | 3.14 PA-3 reversal-line guard migration (draft docs/drafts/company-0067-reversal-dimension-g... | 6 | C | L0 READY-NOW | Q-CASH-002 (PA-3 authorization) | 6 (3/14) | Y | N | Y: exact SQL |
| T-CDF-001 | 3.13 effect slices S4d3-5i, 5j, 5k (manual COGS re-creation API contract (j), exact-body 5k ... | 7 | M | L0 BLOCKED: Batch-0/owner | Q-CDF-006 (OQ-A/D-471/ODP-10 re-confirmation); Q-ACC-013 (D-527) | 36 (19/81) | N | N | Y: 5k exact-body review |
| T-CDF-004 | Notification Center remainder (settings, S8, cheque-alert follow-ups, document activity cont... | 6 | L | L0 READY-NOW | Q-CDF-015, Q-CDF-013 - NC S8 scope (OWNER-2026-12-11-NOTIFICATION-CENTER needs_review) | 22 (12/50) | N | N | N |
| T-CDF-005 | 3.13 other not-started sub-slices (three batches: contracts, catalog notes, sealed-document ... | 6 | M | L0 READY-NOW | Q-CDF-001, Q-CDF-002, Q-CDF-003 | 44 (24/99) | N | N | N |
| T-FX-001 | 3.18 c rate source and closing confirmation (migration Class B) | 6 | M | L0 READY-NOW | Q-FX-002, Q-FX-009 - rate source evidence (Q-FX-1..3 answered 2026-12-11 per ODR-2026-12-13); DP-22 | 12 (6/27) | Y | N | Y: exact SQL |
| T-INV-001 | 3.8C S3c expired-stock disposal exit (company expiry-disposal account mapping) | 8 | M | L0 BLOCKED: Batch-0/owner | DP-08; Q-INV-001 (OQ-1 mapping shape) | 6 (3/14) | U | N | Y: OQ-1 answer |
| T-INV-003 | 3.8C reservations contract and slices (D-257) | 6 | M | L0 READY-NOW | Q-INV-005, Q-INV-006, Q-INV-002 (D-257 contract) | 10 (5/23) | Y | N | Y: schema if any |
| T-INV-005 | 3.8D CI: real ICompensationJournalWriter | 8 | C | L0 BLOCKED: Batch-0/owner | DP-09; Q-INV-010 - journal writer contract (D-214) | 14 (8/32) | N | N | Y: contract |
| T-MIG-001 | 3.27 M2b: snapshot reader, analysis endpoint (fail-closed), system migration 0049 exact SQL | 6 | M | L0 READY-NOW | DP-04; DP-05; DP-14 | 14 (8/32) | Y | N | Y: OQ-1/2 + exact SQL |
| T-PUR-001 | 3.15 S6 supplier-invoice clearing register: design revision, generator, exact SQL, persistence | 5 | M | L0 BLOCKED: Batch-0/owner | DP-06; DP-15; Q-PUR-001, Q-PUR-002, Q-PUR-003, Q-PUR-004, Q-PUR-005, Q-PUR-006, Q-PUR-007, Q-PUR-008 (Q-CP4a-1..7) | 20 (11/45) | Y | N | Y: exact-SQL hash |
| T-QA-003 | SRS 19 invariants matrix (C) with concurrency tests | 7 | L | L0 BLOCKED: Batch-0/owner | Q-QA-004 | 24 (13/54) | N | N | N |
| T-RPT-002 | 3.23 remaining operational reports, exports, definitions catalog | 6 | L | L0 READY-NOW | Q-RPT-001, Q-RPT-002 | 10 (5/23) | N | N | N |
| T-TAX-001 | Authoritative tax source E-2/E-9 for purchase and sales (effective-dated rules, rounding, re... | 8 | C | L0 BLOCKED: Batch-0/owner | DP-06 Q-CP4a-6; DP-22; Q-TAX-001, Q-TAX-002 | 8 (4/18) | N | N | Y: evidence |
| T-ADM-003 | Integration lanes for the core batch: Program.cs wiring, endpoint matrix, error codes, PG re... | 7 | C | L1 AFTER: ADM-001 | DP-01 | 60 (32/136) | N | N | N |
| T-AR-001 | 3.17 allocation permission codes and routes | 6 | M | L1 AFTER: ADM-001 | DP-01; Q-AR-002 (allocation codes) | 12 (6/27) | N | N | Y: codes |
| T-AR-006 | 3.22 settlement posting | 7 | M | L1 AFTER: AR-005 | DP-11 | 8 (4/18) | N | N | Y |
| T-AR-007 | 3.22 branch reports and screens (backend part) | 7 | L | L1 AFTER: AR-005 | Q-ACC-010, Q-ACC-011 | 6 (3/14) | N | N | N |
| T-CASH-002 | 3.14 S6 completeness pass and PA-1, PA-4, PA-8 offline two-review command | 6 | M | L1 AFTER: CASH-001 | Q-CASH-001 (PA-1/4/8) | 18 (10/41) | N | N | Y: PA owner items |
| T-CASH-007 | 3.20 wiring/activation (0074 activation, presets, statement import 501 removal) | 2 | C | L1 AFTER: ADM-001 | DP-02 | 6 (3/14) | Y | N | Y |
| T-CASH-008 | 3.19 forward-fix migration REQUESTS for the cheque register: identity key (Q-CASH-004), re-presentation (Q-CASH-005), outgoing Returned/Stopped (Q-CASH-006) (NEW, R2) | 8 | C | L1 AFTER: ADM-002 | Q-CASH-004/005/006 (conditions in R2), Q-ADM-010 numbers | 12 (6/27) | Y | N | Y: exact hashes |
| T-CDF-002 | 3.13 S4d-8 activation criteria R3-R7 and effects registration design and tests | 7 | M | L1 AFTER: CDF-001 | Q-CDF-008 (activation criteria) | 24 (13/54) | N | N | Y: activation instruction |
| T-CDF-003 | V-12 rounding reconciliation and recovery mechanism for partial-delivery discrepancies | 8 | M | L1 BLOCKED: Batch-0/owner | Q-ACC-015 - V-12 mechanism (D-471, P1-3); Q-TAX-002 (rounding policy) | 16 (9/36) | U | N | Y: mechanism choice |
| T-INV-006 | 3.8D P close-probe, compensation repair, audit-verification block | 7 | C | L1 AFTER: INV-005 | DP-09 | 10 (5/23) | N | N | N |
| T-MIG-002 | 3.27 M4b stage persistence, duty-profile setting, permissions seed | 8 | M | L1 BLOCKED: Batch-0/owner | DP-05 | 12 (6/27) | Y | N | Y |
| T-PRT-001 | 3.26 print: commercial/operations print sources in production, labels provider, standard tem... | 7 | L | L1 AFTER: ADM-001 | DP-02 N-326; Q-PRT-001, Q-PRT-005, Q-PRT-007 | 14 (8/32) | N | N | Y |
| T-PRT-002 | 3.21 recurring: template migration, scheduler hosted service, approval/retry rules | 6 | M | L1 AFTER: ADM-002 | DP-02 N-321-1/2; DP-17; Q-CDF-010, Q-CDF-011, Q-CDF-012 (AR-34) | 20 (11/45) | Y | N | Y: exact SQL |
| T-PUR-002 | 3.15 S7-S12 matching, wiring, returns, landed cost, E-7 partial-invoice policy, S12 facts | 7 | M | L1 AFTER: PUR-001,TAX-001 | DP-06; DP-07; Q-PUR-009, Q-PUR-010, Q-PUR-011, Q-PUR-013 | 34 (18/77) | N | N | Y: policies |
| T-RPT-003 | Wire and activate 3.23/3.8E/3.25-3.26-3.20-3.21 delivered APIs (LW-M6, M12, M13): presets, f... | 2 | C | L1 AFTER: ADM-001 | DP-02; DP-03 | 10 (5/23) | N | N | Y |
| T-RPT-004 | LW-M14 integration: wire 8 route groups (V-85), 14 matrix rows, 53 PG facts registry, error ... | 8 | C | L1 BLOCKED: Batch-0/owner | DP-01 | 20 (11/45) | N | N | Y: DP-01 codes |
| T-RPT-005 | 3.24 mixed-currency aggregation and three further reports | 8 | M | L1 BLOCKED: Batch-0/owner | Q-FX-008; Q-RPT-009 | 14 (8/32) | N | N | Y |
| T-RPT-006 | 3.25 report designer: persistence migration, catalog codes, remaining backend slices | 7 | M | L1 AFTER: ADM-001,ADM-002 | DP-03; DP-17 | 24 (13/54) | Y | N | Y: exact SQL |
| T-RPT-007 | Presentation-only restated comparatives for statements (NEW, R1; never posts into Final Closed periods) | 8 | M | L3 AFTER: RPT-001,RPT-002; D1 (target conditional on specialist) | Q-ACC-004 (D1), V-13 specialist | 12 (6/27) | N | N | Y: R-1 |
| T-SAL-001 | 3.16 sales delivery and invoice slices (S5+, price/tax snapshot, credit-limit seam) | 7 | M | L1 AFTER: PUR-001,CDF-005 | Q-SAL-001 (Q-S11/S13/S14); Q-SAL-009 (Q-PT-1..5) | 20 (11/45) | U | N | Y: decisions |
| T-ACC-001 | D-214 gate: 3.14 cash voucher and transfer posting activation | 2 | C | L2 AFTER: CASH-002 | DP-11; Q-ACC-001 (staged activation order) | 14 (8/32) | N | N | Y: explicit activation instruction |
| T-ACC-007 | D-214 gate: inter-branch clearing posting activation | 3 | C | L2 AFTER: AR-006 | DP-11; DP-07 | 8 (4/18) | N | N | Y |
| T-AR-002 | 3.17 allocation posting (voucher to invoice; un-allocation; no second entry) | 7 | M | L2 AFTER: AR-001,FX-001 | DP-11; Q-AR-001, Q-AR-004 | 14 (8/32) | N | N | Y |
| T-AR-003 | 3.17 credit-limit wiring, credit/debit note skeleton wiring, statement entry source (Q-PT-4) | 6 | M | L2 AFTER: SAL-001 | Q-AR-006, Q-AR-009 (Q-PT-4) | 12 (6/27) | N | N | Y |
| T-CASH-006 | 3.20 remaining: adjustment documents, close/correction (V-37 design), statement source store... | 7 | M | L2 AFTER: CASH-007 | DP-02 N-320-2..5; Q-CASH-012, Q-CASH-011 (V-37) | 14 (8/32) | Y | N | Y: 0074 activation |
| T-INV-007 | 3.8D E4/E5 endpoint wiring, DI registration, full-matrix verification (10 unwired slices) | 7 | C | L2 AFTER: INV-005,INV-006 | DP-09; Q-INV-007, Q-INV-008 (runtime INSERT grant) | 10 (5/23) | Y | N | Y: grant, activation |
| T-MIG-004 | 3.27 M6 opening inventory movements and clearing | 8 | M | L2 BLOCKED: Batch-0/owner | Q-MIG-004, Q-MIG-006 (D-578) | 10 (5/23) | U | N | Y |
| T-MIG-005 | 3.27 M7 reference history (non-posting) | 7 | L | L2 AFTER: MIG-002 | Q-MIG-004 | 6 (3/14) | U | N | N |
| T-MIG-006 | 3.27 M8 encrypted originals, evidence retention, legal hold | 7 | M | L2 AFTER: MIG-002,ACC-010 | Q-MIG-004, Q-SEC-003 | 8 (4/18) | Y | N | Y |
| T-MIG-009 | 3.27 wiring of M1, M2a, M3, M4a (5 slices), contracts, third accounting review of revision 3 | 3 | M | L2 AFTER: MIG-002 | DP-05 | 10 (5/23) | N | N | Y |
| T-PRT-003 | 3.26 designer UI contracts and shared print preview contract (backend side) | 7 | L | L2 AFTER: PRT-001 | Q-RPT-006, Q-RPT-007 | 4 (2/9) | N | N | N |
| T-QA-001 | LW-M16 E2E scenarios for newly wired routes, completion of failing PG facts, export tests | 6 | L | L2 AFTER: RPT-004 | Q-QA-004 | 49 (26/111) | N | N | N |
| T-RPT-001 | 3.23 reports depending on 3.16/3.17 (customer/supplier invoice movement, statements, ledgers) | 7 | L | L2 AFTER: AR-004,SAL-001 | Q-RPT-001 | 14 (8/32) | N | N | N |
| T-SAL-002 | 3.16 sales returns and credit notes | 7 | M | L2 AFTER: SAL-001 | Q-SAL-007, Q-SAL-008 | 10 (5/23) | U | N | N |
| T-SAL-003 | 3.16 type registration, activation test composition and review package | 7 | M | L2 AFTER: SAL-001 | Q-SAL-001 (Q-S11) | 10 (5/23) | N | N | Y |
| T-SAL-004 | 3.16 tracked-item (lot/serial) sales and delivery lines into the merged 3.8C S2d issue path (NEW, R2) | 8 | L | L2 AFTER: SAL-001; D3 approved | Q-SAL-004 (D3 approved 2026-12-14) | 16 (9/36) | N | N | Y: R-1 |
| T-ACC-002 | D-214 gate: 3.13 revenue/COGS effects activation | 2 | C | L3 AFTER: CDF-002,ACC-001 | DP-11 | 28 (15/63) | N | N | Y |
| T-ACC-005 | D-214 gate: receipts, payments and allocation posting activation | 3 | C | L3 AFTER: AR-002,ACC-001 | DP-11 | 14 (8/32) | N | N | Y |
| T-ACC-008 | Consolidated activation instruction pack: drills, evidence, per-gate review bindings | 7 | C | L3 AFTER: ACC-001,ACC-007 | DP-11 | 10 (5/23) | N | N | Y |
| T-ADM-006 | 4.6 wiring: SMTP alert sender, bundle, retention (needs 4.5 service paths) | 2 | M | L3 AFTER: WIN-002 | Q-ADM-006, Q-ADM-007 | 8 (4/18) | N | N | N |
| T-CASH-003 | 3.19 d links to parties, invoices and receivables | 6 | M | L3 AFTER: AR-003 | Q-CASH-007 (Q-CHQ-4 permission codes) | 8 (4/18) | N | N | Y: codes |
| T-CDF-006 | Production registration of sales and purchase document types beyond purchase_order (types, p... | 7 | M | L3 AFTER: CDF-002,PUR-002,SAL-003 | Q-SAL-001 (Q-S11 activation of quotation/order); Q-PUR-012 | 8 (4/18) | N | N | Y: activation instruction |
| T-FX-002 | 3.18 d realized difference at settlement | 7 | M | L3 AFTER: FX-001,AR-002 | Q-FX-007 | 10 (5/23) | N | N | Y |
| T-INV-002 | 3.8C S6 returns of tracked goods | 7 | M | L3 AFTER: SAL-002 | Q-INV-003 - OQ-5 (lead decision) | 8 (4/18) | N | N | N |
| T-INV-008 | 3.8D Q3 revaluation (REVALUATION-CONTRACT RQ-1..16) | 8 | C | L3 BLOCKED: Batch-0/owner | DP-09; Q-INV-008 (RQ-1..16) | 14 (8/32) | U | N | Y |
| T-INV-009 | 3.8D Q4 cost-method conversion and guard diff (B-4) | 8 | C | L3 BLOCKED: Batch-0/owner | DP-09; DP-20 | 12 (6/27) | U | N | Y: protected diff |
| T-MIG-003 | 3.27 M5 opening receivable/payable open items | 8 | M | L3 BLOCKED: Batch-0/owner | DP-04; Q-MIG-004, Q-MIG-001 (D-578) | 10 (5/23) | U | N | Y |
| T-ACC-003 | D-214 gate: purchase posting (3.15) activation incl. LW-M13 M-D/M-E wiring | 3 | C | L4 AFTER: PUR-002,ACC-002 | DP-11; DP-07 | 18 (10/41) | N | N | Y |
| T-ACC-004 | D-214 gate: sales posting (3.16) activation incl. M-F wiring | 3 | C | L4 AFTER: SAL-003,ACC-002 | DP-11 | 12 (6/27) | N | N | Y |
| T-CASH-004 | 3.19 e cheque entries (posting) and policy | 8 | M | L4 BLOCKED: Batch-0/owner | DP-22; Q-CASH-009, Q-ACC-016 (R-01) | 10 (5/23) | N | N | Y: evidence |
| T-CASH-005 | 3.19 register create/transition routes, policy routes (inert) and activation wiring | 3 | M | L4 AFTER: CASH-003 (write routes complete after CASH-008) | Q-CASH-004, Q-CASH-005, Q-CASH-006, Q-CASH-007 | 14 (8/32) | N | N | Y |
| T-FX-003 | 3.18 e period-end remeasurement | 7 | C | L4 AFTER: FX-002 | Q-FX-004, Q-FX-005 | 12 (6/27) | N | N | Y |
| T-INV-004 | 3.8C tracked posting activation per company (gate default OFF; S2a-e, S3a, S4a) | 2 | C | L4 AFTER: ACC-002 | DP-11 | 8 (4/18) | N | N | Y: activation |
| T-INV-010 | 3.8E cost-of-sales statement | 7 | L | L4 AFTER: ACC-002 | Q-INV-015 | 6 (3/14) | N | N | N |
| T-MIG-007 | 3.27 M9 Trial counter integration and anti-circumvention | 7 | M | L4 AFTER: LIC-003 | Q-LIC-007 | 6 (3/14) | U | N | N |
| T-QA-002 | SRS 21 scenarios 21.1-21.7 as automated tests (posting, back-dating, voucher allocation, sch... | 7 | L | L4 AFTER: ACC-008 | Q-QA-004 | 30 (16/68) | N | N | N |
| T-ACC-006 | D-214 gate: cheque entries activation | 3 | C | L5 AFTER: CASH-004 | DP-11; DP-22 | 8 (4/18) | N | N | Y |
| T-FX-004 | 3.18 f year end and carry-forward (replace foreign-balance check) | 7 | C | L5 AFTER: FX-003 | Q-FX-011, Q-ACC-021 | 10 (5/23) | N | N | Y |
| T-MIG-008 | 3.27 M10 apply orchestration | 8 | M | L5 BLOCKED: Batch-0/owner | DP-11; Q-MIG-009, Q-MIG-008 | 12 (6/27) | N | N | Y |

### 4.1 What can proceed immediately and what is blocked

**Startable at once** (11 tasks, 190 h: exactly the rows of section 4 labelled `L0 READY-NOW`; no owner answer and no unfinished prerequisite; they begin with fail-closed defaults, in-memory ports and contracts; merge or activation may still wait for the gate named in section 4): ACC-010, ADM-004, ADM-005, AR-004, CASH-001, CDF-004, CDF-005, FX-001, INV-003, MIG-001, RPT-002. Tasks that need only design work against fail-closed defaults but are labelled `BLOCKED`/`AFTER` in the table (for example CDF-001, CDF-002, PUR-001, SAL-001..003, CASH-002/003/005, RPT-001, QA-002/003) are NOT in this set and do not start before their gate; T-ADM-007 is already merged (PR #818) and T-ADM-008 is blocked by Q-ADM-011.

**Blocked, and until what** (a task is blocked when its state is owner-blocked or a technical prerequisite is itself blocked; the unblocking item is the first gate on its chain):

| Task | Blocked until |
|---|---|
| CDF-003 | answer or evidence: Q-ACC-015 - V-12 mechanism (D-471, P1-3); Q-TAX-002 (rounding policy) |
| CDF-006 | prerequisite task(s) PUR-002 |
| ACC-001 | prerequisite chain |
| ACC-002 | prerequisite task(s) ACC-001 |
| ACC-003 | prerequisite task(s) PUR-002, ACC-002 |
| ACC-004 | prerequisite task(s) ACC-002 |
| ACC-005 | prerequisite task(s) AR-002, ACC-001 |
| ACC-006 | prerequisite task(s) CASH-004 |
| ACC-007 | prerequisite task(s) AR-006 |
| ACC-008 | prerequisite task(s) ACC-001, ACC-007 |
| INV-001 | answer or evidence: DP-08; Q-INV-001 (OQ-1 mapping shape) |
| INV-004 | prerequisite task(s) ACC-002 |
| INV-005 | answer or evidence: DP-09; Q-INV-010 - journal writer contract (D-214) |
| INV-006 | prerequisite task(s) INV-005 |
| INV-007 | prerequisite task(s) INV-005, INV-006 |
| INV-008 | answer or evidence: DP-09; Q-INV-008 (RQ-1..16); prerequisite task(s) INV-007 |
| INV-009 | answer or evidence: DP-09; DP-20; prerequisite task(s) INV-007, SEC-001 |
| INV-010 | prerequisite task(s) ACC-002 |
| PUR-002 | prerequisite task(s) TAX-001 |
| TAX-001 | answer or evidence: DP-06 Q-CP4a-6; DP-22; Q-TAX-001, Q-TAX-002 |
| AR-001 | prerequisite task(s) ADM-001 |
| AR-002 | prerequisite task(s) AR-001 |
| AR-005 | answer or evidence: DP-07; Q-ACC-009 (P11 status) |
| AR-006 | prerequisite task(s) AR-005 |
| AR-007 | prerequisite task(s) AR-005 |
| FX-002 | prerequisite task(s) AR-002 |
| FX-003 | prerequisite task(s) FX-002 |
| FX-004 | prerequisite task(s) FX-003 |
| CASH-004 | answer or evidence: DP-22; Q-CASH-009, Q-ACC-016 (R-01) |
| CASH-006 | prerequisite task(s) CASH-007 |
| CASH-007 | prerequisite task(s) ADM-001 |
| MIG-002 | answer or evidence: DP-05 |
| MIG-003 | answer or evidence: DP-04; Q-MIG-004, Q-MIG-001 (D-578); prerequisite task(s) MIG-002, AR-002 |
| MIG-004 | answer or evidence: Q-MIG-004, Q-MIG-006 (D-578); prerequisite task(s) MIG-002 |
| MIG-005 | prerequisite task(s) MIG-002 |
| MIG-006 | prerequisite task(s) MIG-002 |
| MIG-007 | prerequisite task(s) LIC-003 |
| MIG-008 | answer or evidence: DP-11; Q-MIG-009, Q-MIG-008; prerequisite task(s) MIG-003, MIG-004, MIG-005, MIG-006, MIG-007 |
| MIG-009 | prerequisite task(s) MIG-002 |
| ADM-001 | answer or evidence: DP-01; DP-02; DP-03 |
| ADM-003 | prerequisite task(s) ADM-001 |
| ADM-006 | prerequisite task(s) WIN-002 |
| RPT-003 | prerequisite task(s) ADM-001 |
| RPT-004 | answer or evidence: DP-01; prerequisite task(s) ADM-001 |
| RPT-005 | answer or evidence: Q-FX-008; Q-RPT-009 |
| RPT-006 | prerequisite task(s) ADM-001, ADM-002 |
| PRT-001 | prerequisite task(s) ADM-001 |
| PRT-002 | prerequisite task(s) ADM-002 |
| PRT-003 | prerequisite task(s) PRT-001 |
| QA-001 | prerequisite task(s) RPT-004 |

## 5. Required implementation order (internal milestones)

The order follows the layers of the dependency map and puts the owner-answer-independent work first so that Local and the Cloud lanes never wait. Each milestone ends in a locally validated, internally reviewed state; there is no hosted CI and no PR until the whole program is integrated (`CI-AND-PUSH-ASSESSMENT.md`).

| Milestone | Content (tasks) | Entry condition | Exit condition |
|---|---|---|---|
| M1 Read side and reference (immediately startable, mostly Local) | T-ADM-004 LW-M15 API/CLI reference; T-RPT-001 and T-RPT-002 remaining reports; T-ADM-005 4.6 S2/S8; T-QA-003 invariant matrix and the design of T-QA-002; T-CDF-004 and T-CDF-005 (enumerate the 28 un-enumerated 3.13 sub-slices first); T-AR-004; T-INV-002 and T-INV-003 designs; T-ADM-007 PR #818 | none | new files merged on the batch branch, local suites green (non-PostgreSQL), PostgreSQL facts green through `scripts/test-pg/local-pg-test.sh` (LOCAL EVIDENCE), Cloud review record |
| M2 Open the gates (Cloud lead with the owner) | T-ADM-001 permission/preset/export-code package (DP-01..03, DP-05); T-ADM-003 integration lanes (wiring, matrix rows, registry, error codes; start with the LW-M14 WIRING-REQUEST); T-RPT-004 and T-RPT-003 wiring after DP-01..03; then T-PRT-001, T-PRT-003, T-QA-001 and T-INV-010 become startable | owner sitting A (about 20 minutes, answers only, no hashes) | codes in catalog with pin tests and AR/EN labels; eight LW-M14 route groups and delivered LW-M6/M12/M13 routes usable by a named preset; 53 LW-M14 PostgreSQL facts in the registry |
| M3 Purchasing, sales, receivables modules, inert (Local-heavy) | T-PUR-001 (after DP-06, DP-15 design approval), T-PUR-002, T-SAL-001..003, T-AR-001..003, T-CASH-002/003/005, T-INV-002/003, T-TAX-001 (fail-closed), T-CDF-003/006 designs | DP-06 answers; migration register entries (company 0077 and following) from `T-ADM-002` | modules merged inert behind the `Foundation` pins; activation composition tests; UI contracts current |
| M4 Framework, costing and FX (Cloud/Opus-heavy) | T-CDF-001, T-CDF-002, T-INV-001, T-INV-004..009, T-FX-001..004, T-CASH-001, T-CASH-004, T-CASH-006/007, T-AR-005..007, T-ACC-010 | DP-08, DP-09, DP-07, Q-FX evidence, exact-SQL hashes (DP-15, FX rate source, PA-3) | Opus review records bound to heads; executors reachable only behind their gates |
| M5 Data migration chain | T-MIG-001 (reader and fail-closed endpoint can start at once), T-MIG-002..008, T-MIG-009 wiring | DP-04, DP-05, DP-14 for the SQL; M3 for allocation (`T-AR-002`) | M2b to M10 merged, third independent accounting review of revision 3 recorded |
| M6 Reporting designers and operations back ends | T-RPT-005, T-RPT-006, T-PRT-002 | DP-17 migrations (company 0078, 0079), DP-02 N-321/AR-34 answers, Q-FX | designer and recurring persistence merged; 3.24 mixed currency |
| M7 Activation program and scenario evidence | T-ACC-001..008, T-QA-002 scenarios 21.1 to 21.7 | one consolidated owner instruction (DP-11), independent accounting+security review per gate on its exact head | gates open one at a time in a test composition; evidence pack; production gates stay as the owner decides |

Why this order: M1 has no prerequisite and no owner gate (the startable set of section 4.1 is 11 tasks, 190 h, taken strictly from the `L0 READY-NOW` rows of section 4); M2 converts the owner's answers into code at the earliest possible point; M3/M4 contain the long chains (`T-PUR-001` to `T-ACC-006`, `T-ADM-001` to `T-FX-004`); M5 and M6 wait for the owner's SQL cycles; M7 needs everything. M3 and M4 run in parallel on different Cloud agents when the answers arrive.

## 6. Internal dependencies (summary; full edges in the map)

Critical internal chains: `T-PUR-001` > `T-SAL-001` > `T-AR-003` > `T-CASH-003` > `T-CASH-004` > `T-ACC-006` > `T-ACC-008` > `T-QA-002`; `T-ADM-001` > `T-AR-001` > `T-AR-002` > `T-FX-002` > `T-FX-003` > `T-FX-004`; `T-MIG-001` > `T-MIG-002` > `T-MIG-003..008` > `T-MIG-009`; `T-INV-005` > `T-INV-006` > `T-INV-007` > `T-INV-008/009`; `T-CASH-001` > `T-CASH-002` > `T-ACC-001` > `T-ACC-002..007` > `T-ACC-008`.

## 7. Cross-batch dependencies (details and earliest points in `CROSS-BATCH-DEPENDENCIES.md`)

BATCH-1 waits for BATCH-2 in seven places (E1 to E5 plus E29 `T-RPT-007` needing `T-ACC-009` and E30 `T-CASH-008` needing `T-ADM-002`); the five first ones are: E1 `T-INV-009` needs the owner's protected diff package `T-SEC-001`; E2 `T-MIG-007` needs the Trial counter `T-LIC-003`; E3 `T-ADM-006` needs the installer service paths `T-WIN-002`; E4/E5 `T-RPT-006` and `T-PRT-002` need the migration register `T-ADM-002`. BATCH-2 waits for BATCH-1 in 25 places, of which 16 are UI contract edges (UI starts against contracts, `docs/api-contracts/*` has 32 files today) and 6 are late validation edges.

## 8. Existing approved contracts to respect (do not re-decide)

`docs/PHASE-3.13.md`, `docs/PHASE-3.14.md`, `docs/PHASE-3.15*.md` (D-601..D-608; S6 revision 6 design `docs/PHASE-3.15-CP4A-S6-REV6-AND-OWNER-REQUESTS.md`), `docs/PHASE-3.16.md`, `docs/PHASE-3.17.md`, `docs/PHASE-3.18.md`, `docs/PHASE-3.19.md`, `docs/PHASE-3.8C-IMPLEMENTATION-PLAN.md`, `docs/PHASE-3.8D-*.md` and `REVALUATION-CONTRACT`, `docs/PHASE-3.27-M2B-DESIGN.md` (revision 3, option C fail-closed default), `docs/REPORTING-REQUIREMENTS.md`, `docs/api-contracts/*` (32 files, including the nine LW-M14 contracts), `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md`, `docs/DECISIONS.md` (D-214 posting gates closed until recorded accounting and security reviews; D-254 no widening of existing roles; D-096 privileged when in doubt; D-472 professional validation required), SRS sections 7 to 13, 19, 21, `docs/RELEASE1-ACCEPTANCE.md` B and C.

## 9. Required Batch-0 answers and owner items for this batch

| Item | Gist | Gates tasks of this batch |
|---|---|---|
| DP-01 | LW-M14 view/export permission codes | AR-001, ADM-001, ADM-003, RPT-004 |
| DP-02 | LW-M12 presets and N-items | CASH-006, CASH-007, ADM-001, RPT-003, PRT-001, PRT-002 |
| DP-03 | LW-M6 report-designer codes | ADM-001, RPT-003, RPT-006 |
| DP-04 | M2b OQ-1 receivable control account | MIG-001, MIG-003 |
| DP-05 | M2b OQ-2 preset of company.migration.analyze | MIG-001, MIG-002, MIG-009, ADM-001 |
| DP-06 | CP-4a Q-CP4a-1..7 purchasing policies | PUR-001, PUR-002, TAX-001 |
| DP-07 | AR-35/P11 clearing mapping and approver | ACC-003, ACC-007, PUR-002, AR-005 |
| DP-08 | 3.8C OQ-1 expiry-disposal mapping | INV-001 |
| DP-09 | 3.8D REVALUATION-CONTRACT and Q4 guard | INV-005, INV-006, INV-007, INV-008, INV-009 |
| DP-11 | D-214 staged posting-gate instruction | ACC-001, ACC-002, ACC-003, ACC-004, ACC-005, ACC-006, ACC-007, ACC-008, INV-004, AR-002, AR-006, MIG-008 |
| DP-14 | M2b system migration 0049 exact hash | MIG-001 |
| DP-15 | S6 rev6 register SQL exact hash | PUR-001 |
| DP-17 | Recurring-template and report-designer migrations | RPT-006, PRT-002 |
| DP-20 | Consolidated protected diffs and label | INV-009 |
| DP-22 | Accounting specialist engagement | ACC-006, TAX-001, FX-001, CASH-004 |
| DP-24 | Linux scope and 5.1 reference environment | ADM-004 |
| DP-25 | Activations and release-time items | ACC-010 |

Immediately answerable without hashes: DP-01, DP-02, DP-03 (sitting A) and DP-04 to DP-11 (sitting B). Exact-SQL items (DP-14, DP-15, DP-17 for the BATCH-1 migrations) come only after the Cloud lead has generators, independent reviews and numbers; the owner's default when silent is the status quo (fail-closed).

## 10. Database changes (exact-SQL authorization required; Local never authors migrations)

PROPOSED numbers (inventory/map section 7): system 0049 `T-MIG-001`; company 0077 `T-PUR-001`, 0078 `T-PRT-002`, 0079 `T-RPT-006`; unallocated and unverified: `T-CASH-001` (PA-3), `T-FX-001`, `T-MIG-002`, `T-MIG-006`, `T-INV-001/003/007/008/009`, `T-CASH-006/007`, `T-SAL-001/002`, `T-AR-005`, `T-CDF-003`. Count: 14 tasks flagged Y or U (T-CASH-008 added: three requests, numbers to be allocated by Q-ADM-010 before M4). Procedure that already exists and is reused unchanged: Local writes a precise MIGRATION-REQUEST (purpose, tables, constraints, grants, invariants, rollback story, test list; `docs/evidence/lw-m6/` and `docs/owner-requests/LW-M6-MIGRATION-REQUEST-1.md` are the models); Cloud drafts the generator and SQL, obtains the independent review and the owner's exact-hash authorization.

## 11. Backend, frontend, integration and activation

Backend: all 96 open slices of the batch (services, ports with in-memory doubles, endpoints that stay unmapped, PostgreSQL facts). Frontend: none in this batch (messages and error codes are added with the route groups; every screen is BATCH-2's `T-UI-002..008`, which start against the contracts of this batch; T-UI-002..006 are executed by Local). Integration and activation (150 slices): wiring of LW-M6/M12/M13/M14 routes behind owner-decided codes; Program.cs and pin updates only at activation; endpoint-matrix rows; PostgreSQL registry raise-only lines recomputed once per integration; the eight posting gates opened one at a time (T-ACC-001..008) only after DP-11, each bound to its exact head.

## 12. Validation required

Per milestone (local, Local environment): targeted unit and integration tests, PostgreSQL integration only through `scripts/test-pg/local-pg-test.sh` (class-exact filter, strict TRX gate: executed equals expected, skipped zero, LOCAL EVIDENCE; never port 5432). Per batch (Cloud lead): `scripts/ops/local-ci.sh` complete applicable validation once (`docs/LOCAL-CI-PARITY.md` lists what it cannot reproduce), `scripts/test-pg/cloud-validate.sh --sha <40-hex>` for every new PostgreSQL class (never `dotnet test` against PostgreSQL directly on the Cloud VM), independent full-diff review (Opus for accounting, security and architecture) of each milestone head, accounting and security reviews bound to exact heads for every posting gate. Final: the single hosted CI run on the consolidated head (`CI-AND-PUSH-ASSESSMENT.md`), `verify-head` from main, no Critical/High, SRS 21.1 to 21.7 and SRS 19 invariants automated, no coverage lowered. Professional accounting validation (V-13/V-48) is calendar-bound and is not claimed by any test.

## 13. Effort and duration (ESTIMATE)

Agent-hours: 1,165 realistic, 619 optimistic, 2,643 conservative (human-equivalent ESTIMATE, not execution time). Lane model (parameters are assumptions in the audit section 12.1): Cloud agents deliver 8 productive hours per agent per day (50 percent utilization of 16); BATCH-1's Cloud-owned share (about 654 h) on two agents is about 40 calendar days; the Local share (about 521 h Cloud-equivalent) is paced by Local's own measured throughput (LW-M14: nine milestones in 1 h 42 min of commit time; LW-M13: seven in 3 h 18 min) and by Cloud review, so it is not binding provided one Local package is always reviewable; owner SQL cycles are assumed at 1 to 2 days each.

## 14. Definition of completion

(a) every task of section 4 is merged on the integration branch with its definition of completion (inventory section 5); (b) the 96 open slices are implemented, the 150 slices are either wired and operational for a named preset role or explicitly left fail-closed by a recorded owner decision; (c) no accounting posting is enabled without the recorded review, evidence and owner instruction (D-214), and every gate has its drill; (d) all exact-SQL migrations of the batch are authorized, merged and PostgreSQL-validated, the registry header recomputed; (e) LW-M15 reference and LW-M16/21.x/invariant tests green; (f) independent full-diff review records exist with no Critical/High; (g) it is NOT complete while professional accounting validation (V-13) is open: that is a release condition, recorded in BATCH-2 `T-ACC-009`/`T-QA-009`.

## 15. Idle check: what each environment can do on day 0

Local (about 511 h of executable scope in the whole batch; on day 0 only the `L0 READY-NOW` rows can start, of which 5 are Local-capable (T-ADM-004, T-ADM-005, T-AR-004, T-CDF-004, T-RPT-002: 90 h) and 5 are mixed Local/Cloud (T-ACC-010, T-CDF-005, T-FX-001, T-INV-003, T-MIG-001); everything else waits for its gate in section 4). Cloud lanes of this batch on day 0: T-ADM-001 preparation (sitting A material) and the LW-M14 wiring request packages of T-ADM-003/T-RPT-004, T-FX-001 and T-CASH-001 drafts (T-CDF-001/002 and T-PUR-001 designs wait for their owner/predecessor gate). Nothing is invented to fill a slot: where the only remaining work is owner-blocked the slot stays idle and the blocker is the owner answer named in section 9.

## 16. Update after the Batch 0 reconciliation and ALLOCATION-V2 (2026-12-14; ESTIMATE, no commitment)

Documentation only. Codex is not a dependency of any task in this batch; nothing here is an owner approval.

**16.1 New tasks and where they sit.** `T-SAL-004` (milestone M3, after `T-SAL-001`; Local; owner-approved scope since 2026-12-14 (D3, D-634: the D-530 refusal is an interim restriction, tracked-item sales, deliveries and returns are in Release 1; activation stays gated); T-SAL-001 must not freeze Q-S9 in code); `T-RPT-007` (M6; D1 decided 2026-12-14, D-634: current-period correction and disclosure for Beta; the restated-comparatives target is conditional on the qualified specialist confirming applicability; Final Closed periods never reopened; no IAS 8 claim without functionality and evidence); `T-CASH-008` (M4; Cloud drafts three forward-fix requests against merged migration 0071; the write routes of `T-CASH-005` can be coded against in-memory ports meanwhile). Sections 5 and 9 apply otherwise unchanged.

**16.2 Shared contracts this batch must keep stable for the UI (Local-executed T-UI-002..006 consume them without Cloud mediation):** `docs/api-contracts/*` (32 files) are the interface; every field, filter, refusal code and permission code a design spec DS-01..DS-08 cites must exist in the contract and in both message catalogs before the screen starts; a gap is filed as a contract request (not edited in the spec); new permission codes are catalogue-only lead work (D-048) and preset placement only through D-254 exact-hash.

**16.3 Required decisions and the milestone where each becomes necessary.**

| Milestone | Decision or authorization (Batch 0 id) | Needed for |
|---|---|---|
| M2 | Sitting A: DP-01..03, DP-05; preset placements of Q-AR-002, Q-RPT-003/004/005, Q-ACC-008 C (D-254, exact hash); Q-ADM-010 number allocation | T-ADM-001/003, wiring, every migration task |
| M3 | R2 R-1 (Q-SAL-004); DP-06; Q-AR-009 (credit enforcement) and D-214 gates for cash/mixed sales | T-SAL-001/004, T-PUR, T-AR |
| M4 | Q-CASH-004/005/006 exact authorizations; Q-INV-004, Q-INV-007; Q-FX-002/006 design fields; Q-FX-011 exact authorization; DP-22 specialist | T-CASH-005/008, T-INV, T-FX |
| M5 | Q-MIG-001..006 conditions (acceptance criteria); DP-04, DP-05, DP-14 | T-MIG-001..009 |
| M6 | R2 R-2 (Q-CDF-010: SRS-compliant automatic posting versus B only; before any 3.21 posting design is frozen; scheduler design may start now); R1 R-1 (Q-ACC-004); Q-PRT-005 Opus security review and Q-PRT-003 before activation; DP-17 | T-PRT-001/002, T-RPT-006/007 |
| M7 | D-214 staged instruction (Q-ACC-001); PA-2 rerun on the exact head (Q-ACC-019); back-date control (Q-ACC-008) as activation criterion; R1 R-2 (IAS 29) affects release claims only | T-ACC-001..008 |

**16.4 Required authorizations (none granted by this plan):** exact-hash SQL per migration (including the three T-CASH-008 requests), protected-file diffs (owner sitting D), preset placement (D-254), D-214 activation per gate, independent accounting/security reviews bound to exact heads.

**16.5 Design references.** BATCH-1 has no screens; the consuming specs are DS-01 (reports), DS-02 (purchasing), DS-03 (sales and tracked lines), DS-04 (cheques), DS-05 (bank reconciliation), DS-06 (recurring), DS-07 (allocation, inter-branch), DS-08 (FX). Design continuity is Cloud-owned on reusable page patterns; the specs are derived and carry `NEEDS FIDELITY REVIEW`.

**16.6 Critical path and effort (ESTIMATE).** Accounting chain unchanged (`T-PUR-001` to `T-ACC-008` to `T-QA-002`, 138 h of agent work); the new tasks add no edge to it. Human-equivalent 1,165 h; expected AI execution of the Local share (511 h) about 3 to 9 working days of Local runtime (measured ratio 1/7 to 1/24); the Cloud-owned 644 h is the binding lane, about 40 calendar days on two agents; owner cycles (sittings A to E, exact hashes) are the calendar constraint, not agent time. Definition of completion: section 14 plus the three new tasks merged on the integration branch (T-SAL-004 and T-RPT-007 only when the owner decisions R-1 allow them; otherwise recorded fail-closed and not blocking the batch).
