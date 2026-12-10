# Roadmap dependency and blocker audit, phases 3.16 to 3.27 (with the 3.13 to 3.15 critical path), 2026-12-10

Status: **ANALYSIS, docs only.** Nothing here is an owner decision, an activation, an authorization, a migration allocation or a decision row. It changes no code, test, schema, protected file or register row. Trust GitHub and the canonical documents (`docs/DECISIONS.md`, the owner-decision register in `docs/INTEGRATION-STATUS.md`, `docs/ROADMAP.md`) over this file where they differ. Requested by the owner instruction of 2026-12-10 relayed by the lead (recorded as D-552 in Draft PR 728, which is NOT merged at writing).

**Base.** `origin/main` at `d93607a8` (merge of PR 727), read 2026-12-10 about 14:10 UTC. GitHub state read through REST on the same day (open and recently closed pull requests, check runs of the open 3.14 PRs).

**Not duplicated; read first and built upon.** `docs/RESTART-HANDOFF.md` (END OF SESSION 2026-12-09, the last authoritative section); `docs/ROADMAP-BACKLOG-2026-12-08.md` (46-blocker re-evaluation; rows 16, 23, 24, 44 are refined here); `docs/ROADMAP-RECONCILIATION-2026-12-04.md`; `docs/RELEASE-FORECAST-2026-12-04.md`; `docs/OWNER-DECISION-REPORT-3.13-2026-12-08.md` section 2; `docs/OWNER-DECISION-PACKAGE-2026-12-09.md` (ODP-16, 17, 20, 22); `docs/OWNER-DECISION-PACKAGE-2026-12-10.md` (DP-09); `docs/PHASE-3.13-5K-PREREQUISITE-CHECK.md`; `docs/PHASE-3.13-SHAPE2-O2-DESIGN.md` section 11.3; `docs/PHASE-3.14.md`, `docs/PHASE-3.15.md`, `docs/PHASE-3.16.md`, `docs/PHASE-3.17.md` (slice tables); `docs/ROADMAP.md` phase sections 3.16 to 3.27; SRS sections 3, 10 to 14 and 21 (only); `docs/ACCOUNTING-REFERENCE-PLAYBOOK.md` AR-29 to AR-41; `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md` P1-15, OR-21, OR-22. Phase states were read with `node scripts/ops/hasm-query.js phase <id>`.

**Key used below.**
- **Hard implementation dependency**: code or data that must exist before the slice can be BUILT and tested (in the test composition).
- **Activation-only dependency**: needed only before the slice may be ENABLED in production (registration, gate opening, owner authorization of a protected change, posting activation). Building inert behind it is allowed, as 3.14 S2b/S3b and 3.15 S4a did.
- **Class A / Class B**: the ODP-01 = B migration framework (D-528): Class A = non-accounting additive objects (independent review, normal allocation); Class B = accounting-relevant objects or guard changes (individual owner authorization of the exact migration). A class written here is a PLANNING GUESS; the database-safety review of the slice classifies it.
- **NOT VERIFIED** marks anything not confirmed by reading code, the register or GitHub.

---

## 0. Findings that change the picture (short)

1. **The roadmap prerequisite edges of 3.16 and 3.17 are mostly ACTIVATION edges.** 3.16 Block A (S1 to S5) needs only merged 3.13 parts, 3.11 and 3.9B (`docs/PHASE-3.16.md` section 5); 3.16 depends on 3.14 only for B6 (cash and mixed sales, D-214). 3.17 Block A needs 3.15 S1 to S3 (merged: PRs 301, 314, 632) and 3.16 S1 to S3 (not built), plus the unbuilt shared prerequisites P-TERMS and P-FX (`docs/PHASE-3.17.md` section 5). `hasm-query` reports both phases as blocked only because 3.13, 3.14 and 3.15 are not "MERGED"; that reading is right for posting (Block B) and wrong for Block A.
2. **PR 477 was MERGED, not closed unmerged** (REST: `merged_at` 2026-12-04T15:18:14Z, `docs/DATA-MIGRATION-WIZARD-DESIGN-PILOT.md`). The roadmap text "design pilot PR #477 open" is stale; section 2.2 lists the exact edits.
3. **R5-OD3, R5-OD4 and R5-OD5 are the same open item as P1-15, OR-22 and ODP-22.** It is explicitly STILL PENDING in the register (OWNER-2026-12-09-ODP-ANSWERS: "ODP-22 is not a direction and stays pending") and in DP-09 of the 2026-12-10 package. The playbook row AR-40 says "approved P1-15/OR-22", which contradicts the register (section 2.3).
4. **More stale state text in `tools/roadmap/phases.js` (and the generated `docs/ROADMAP.md`):** 3.13 "S4d-6d open as PR #471" (merged 2026-12-04, already flagged by the 2026-12-08 owner report, still not corrected); 3.14 does not mention S2b (PR 662), S3b (PR 702) or the S5 screen (D-416, `pages/CashMovementReport.tsx` on main); 3.15 says "S3-S12 not started" although S3 (PR 632), the S3 follow-up (PR 696) and S4a (PR 712, company 0066) are merged.
5. **Naming collision to keep in mind:** 3.17 has a Q-R7 (ageing buckets, answered A by D-530 ODP-17) and 3.8C has a different Q-R7 (mandatory reversals and reservation conflicts, ODP-18, NOT answered: "separate reviewed design"). D-530 is precise about it; summaries that say "Q-R7 open" must name the phase.
6. **Migration slot contention.** Next free company migration is 0067 (0066 is the last file on main); PR 724 proposes 0067 for the 3.14 PA-3 guard (NOT allocated, untested draft); 3.15 S5, 3.13 O2-2 and 3.16 S1 all want a company migration next. System 0045 is held by Draft PR 704 (4.1 S4a); any role-preset slice (3.14 PA-7, 3.13 OR-16/ODP-03 C, 3.15 S4a approver preset) needs a system migration after it. Only one migration-bearing PR integrates at a time per database (`docs/INTEGRATION-STATUS.md` rule).

---

## 1. Per-phase audit, 3.16 to 3.27

Each row: scope in one line; hard implementation dependencies; activation-only dependencies; what blocks it today; independent slices that can safely start earlier. "Owner" in a slice means an owner answer or authorization is needed before that slice MERGES (not before it is built) unless stated.

### 3.16 Sales (Critical; roadmap prerequisites 3.13, 3.14, 3.11)

- **Scope:** quotations, orders, delivery, invoice, returns, cash/credit/mixed payment, discounts, tax, currencies, representatives, price snapshots, COGS through posted costing, credit-limit hook (`docs/ROADMAP.md` Phase 3.16; SRS 7, 8).
- **Hard implementation dependencies:** 3.13 framework and accounting track as merged (commercial service, links, outbound effects, revenue and reconciliation planners; `docs/PHASE-3.16.md` section 2); 3.11 pricing (merged, activated); 3.9B party roles and representatives (merged). P-FX (unbuilt) for S3/B3; P-TERMS (unbuilt) for due-date sealing.
- **Activation-only dependencies:** 3.13 activation (S4d-8 and its gates D-348, D-351, V-12; shape 2 under O2, D-548; 5k; S4d-7 tax) for B2 to B5; 3.14 D-214 for B6; ODP-16 answered (D-530: A defaults for Q-S1 to Q-S10, Q-S2 governed by ODP-02 and now D-548, Q-S3 tied to D-214).
- **Blocks today:** nothing for Block A except the migration slot (S1 is a company migration) and UI track assignment for S5 (D-461: UI is the Codex track unless the lead registers the row). Block B: the 3.13 activation chain (section 5).
- **Independent slices startable now:**

| Slice | Deps met? | Class (guess) | Owner needed | Reservations / notes |
|---|---|---|---|---|
| S1 sales foundation (side tables, customer checks, permissions in no preset) | yes | company migration; Class A likely (no posting object), to be classified | no (Q-S answers are in D-530) | migration slot; files under `src/backend/Hasm.Infrastructure/` new `Sales/` folder (none exists) |
| S2 quotation and order activation (role 0, no effect) | after S1 | none expected | no (Q-S1 = A, D-530) | production composition `CommercialEndpoints.cs`; numbering prefixes |
| S3 delivery, invoice, return skeletons (test composition) | after S1, S2; P-FX for settlement refusal | none | no | link-pair registry |
| S4 credit-limit hook (inert seam) | after S1 | none | no (Q-S5 = A) | none |
| P-TERMS (seal due date at approval, sales side) | after S1 | possibly company migration (Class A likely) | no | shared with 3.15 and 3.17 |
| S5 sales screens | after each backend | none | no | Codex track (D-461) or a lead-registered Claude row in `docs/COORDINATION.md` |

### 3.17 Receivables and payables (Critical; prerequisites 3.15, 3.16)

- **Scope:** customer and supplier ledgers, allocation (manual and suggested), advances, unallocated amounts, un-allocation with audit, credit/debit notes, ageing, statements, credit-limit enforcement, control-to-subledger reconciliation, close probes (SRS 10; scenario 21.6).
- **Hard implementation dependencies:** approved receivable/payable documents in the test composition: purchase side exists (3.15 S1 to S3 merged), sales side needs 3.16 S1 to S3; P-TERMS (ageing; without it documents list as "no due date"); P-FX (R3 refusal); cash vouchers with party reference (3.14 S2a/S2b merged, inert).
- **Activation-only dependencies:** 3.14 D-214 (B2 voucher posting linkage, B3 advances), 3.15 S5 to S8 and 3.16 B2 to B4 posting (B4 notes), 3.13 activation; Q-R answers (D-530 ODP-17 = A as INTERIM scope; IFRS 9 expected-credit-loss and IAS 32 gaps explicitly retained open).
- **Blocks today:** 3.16 S1 to S3 for the sales half; P-TERMS and P-FX are unbuilt.
- **Independent slices startable now:**

| Slice | Deps met? | Class (guess) | Owner needed | Notes |
|---|---|---|---|---|
| P-FX gate (single refusal function `fx_settlement_not_supported`, pure) | yes | none | no | shared with 3.15 S6, 3.16 S3/B3; build once |
| P-TERMS purchase side (seal `TermDays` due date on supplier invoice at approval) | yes | likely company migration (Class A likely) | no | `docs/PHASE-3.15.md:48` plans it; nothing reads `TermDays` today (PHASE-3.17 section 2) |
| R1 open-item read model, PURCHASE half only | after P-TERMS (else no ageing) | none expected (derived view; Q-R1 = A) | no | sales half after 3.16 S3 |
| R2 ageing and statements (purchase half) | after R1 | none | no | shared `DataTable`/report components |
| R3 allocation records (no posting), supplier payments to supplier invoices | after R1, P-FX | company migration; Class B likely (allocation is accounting-relevant) | Class B authorization | scenario 21.6 allocation half |
| R5 credit/debit note skeletons | after R1, 3.15 S3, 3.16 S3 | none | no (Q-R4 = A) | sales half waits for 3.16 S3 |

### 3.18 Foreign-exchange differences (Critical; prerequisite 3.17)

- **Scope:** realized and unrealized differences, revaluation, rate source, year-end close and opening balances for foreign-currency companies (SRS 5.6, 5.7, 10.3, 19.8).
- **Hard implementation dependencies:** realized differences need settlement data (3.17 R3 allocations, B2 posting); unrealized remeasurement of GL monetary balances needs only the ledger with currency columns and exchange rates (exist: `Ledger/ExchangeRate*.cs`, foreign journal lines; D-459 guard in `FiscalYearClosingService`).
- **Activation-only dependencies:** 3.17 Block B; D-459 stays the interim guard (ODP-20 policy part, D-528); OR-20 residual-rounding case unresolved (playbook AR-30).
- **Blocks today:** no phase plan exists; the accounting policy choices (revaluation by reversal next period versus delta; monetary versus non-monetary classification source; rate source) are not written as questions yet.
- **Independent slices startable now:** (a) PHASE-3.18 plan document with the policy questions collected as one package (docs; uses AR-29 to AR-31, IAS 21 paras 23, 28 as recorded in D-527); (b) pure arithmetic library for realized and period-end differences with the playbook examples as unit tests, unwired (no migration, no owner); (c) P-FX gate if not already built under 3.17. GL-level revaluation POSTING waits for the plan questions (Class B migration likely, owner).

### 3.19 Cheques (Critical; prerequisites 3.14, 3.17)

- **Scope:** incoming and outgoing cheque lifecycle (portfolio, deferred, deposited, under collection, collected, returned, cancelled, endorsed where law allows), entries, links to parties/invoices/receivables, due dates, notices, reports (SRS 11.1, 11.2).
- **Hard implementation dependencies:** cash and bank accounts (3.14 S1 merged); party roles (merged); links to invoices and receivables need 3.17 R1/R3.
- **Activation-only dependencies:** 3.14 D-214 posting; 3.17 Block B; OD-13 is APPROVED (per-company configurable policy for intermediate accounts and returned-cheque handling, `docs/ROADMAP.md` OD-13); endorsement needs Syrian legal evidence (playbook AR-32 is "ENG/LAW"; R-01 pending per D-550).
- **Blocks today:** no plan; legal applicability of endorsement and of "receipt equals settlement" is PENDING-EVIDENCE.
- **Independent slices startable now:** (a) PHASE-3.19 plan; (b) cheque register and state machine WITHOUT entries (analog of 3.14 S2a: draft, register, state transitions, audit, idempotency), company migration, Class A likely; (c) per-company cheque policy settings (OD-13) validated against the chart, inert, Class B likely (accounting mapping; same pattern as 3.15 S4a). Endorsement stays refused until legal evidence.

### 3.20 Bank reconciliation (High; prerequisites 3.14, 3.17, 3.19, 3.9C)

- **Scope:** manual and smart reconciliation from CSV/Excel via the import framework, matching suggestions, partial and multiple matches, separate approved adjustment documents for fees and differences (SRS 11.3, 11.4; scenario 21.6).
- **Hard implementation dependencies:** import framework and mapping templates (3.2D, 3.9C merged); bank-bound ledger lines (3.14 S1 bindings, journal lines exist); posted voucher lines to match need 3.14 posting (can be exercised in the test composition); cheque matching needs 3.19.
- **Activation-only dependencies:** 3.14 D-214, 3.17, 3.19.
- **Blocks today:** no plan.
- **Independent slices startable now:** (a) bank-statement import adapter with staging, column mapping, duplicate detection (no posting; company migration for statement lines, Class A likely); (b) pure matching-suggestion function (amount, currency, date, reference; partial and one-to-many) with unit tests; (c) read-only match records against existing posted journal lines of bank-bound accounts. Fee and difference adjustment documents wait for posting (Class B likely).

### 3.21 Recurring documents and scheduler (High; prerequisites 3.15, 3.16, 3.17)

- **Scope:** templates and schedules for entries, invoices, expenses, accruals and scheduled payments; drafts by default; conditional auto approval/posting honouring permissions, SoD and periods; idempotent runs, history, pause, alerts; no bank transfers (SRS 12; scenario 21.7).
- **Hard implementation dependencies:** for recurring JOURNAL entries only the journal service (3.2B, merged) and a hosted runner (the Windows Service host exists: `src/backend/Hasm.Api/Hosting/WindowsServiceHost.cs`); recurring invoices need the 3.15/3.16 types; scheduled payments need 3.17.
- **Activation-only dependencies:** auto approval/posting (SRS 12 bullet 2 makes it conditional; playbook AR-34 "a scheduler is not evidence that an obligation occurred"): keep draft-only until a policy is approved.
- **Blocks today:** no plan; the auto-posting policy is not asked yet.
- **Independent slices startable now:** (a) PHASE-3.21 plan; (b) scheduler core: run ledger with idempotency key per (template, cycle), pause, failure reason kept (scenario 21.7), clock and timezone rules, company migration Class A likely; (c) recurring journal templates that create DRAFT journals only (no approval, no posting), Class A likely. Recurring commercial documents follow 3.15/3.16 Block A types.

### 3.22 Inter-branch settlements (High; prerequisite 3.17)

- **Scope:** accounting settlements between branches of one company; branch financial reports (SRS 3 bullet 6).
- **Hard implementation dependencies:** journal lines carry `BranchId` (`Ledger/JournalModel.cs` lines 42, 50), so branch clearing pairs and branch reports need only the ledger. Cross-branch cash transfers extend 3.14 S3 (D-211 Q7 refuses them today "until 3.22 and 3.18 define the entries", `docs/PHASE-3.14.md` line 147).
- **Activation-only dependencies:** 3.14 D-214 (cash movement between branches posts through the transfer path); 3.17 only where a receivable of one branch is collected by another (assessment, NOT VERIFIED against a written plan).
- **Blocks today:** no plan; the clearing-account policy (due-to/due-from mapping, who approves, both branch permissions) is not asked.
- **Independent slices startable now:** (a) PHASE-3.22 plan with one owner package (clearing mapping per company, approval rule), using playbook AR-35; (b) read-only branch balance and "clearing nets to zero" report over existing journal lines (no migration, no owner). Settlement documents and the cross-branch transfer change wait for the plan answers (Class B likely).

### 3.23 Operational reports (Medium; prerequisites 3.17, 3.14, 3.8E)

- **Scope:** RR-3 to RR-7 and RR-12 plus the SRS 13.1 suite (customer statement, cash movement, invoice movement, daily transactions, gross profitability, ageing, sales, purchases, tax, bank, cheque, branch, cost-centre) on the shared export engine.
- **Hard implementation dependencies:** per report: RR-4 cash movement already exists (3.14 S5 backend D-411 and screen D-416); branch and cost-centre reports need only the ledger and cost centres (`Ledger/CostCenter*.cs`); invoice movement and daily transactions need commercial documents (purchase side exists in the test composition; sales after 3.16 S3); RR-3 statement and ageing come from 3.17 R1/R2; RR-7 profitability needs posted COGS per invoice line (3.13 activation); tax report needs sealed tax snapshots (exist). 3.8E is still open (valuation and cost-of-sales statement).
- **Activation-only dependencies:** real data only after posting activation; OD-3, OD-4, OD-8 defaults apply; ODP-21 = B (D-528) settles the informational columns of 3.8E RR-2.
- **Blocks today:** nothing for the ledger-based reports.
- **Independent slices startable now:** branch report and cost-centre report over the ledger (no migration, no owner); tax report over sealed snapshots (read-only); invoice-movement engine against the generic commercial tables (purchase half). The rest follows 3.16/3.17.

### 3.24 Multi-company aggregation reports (High; prerequisites 3.18, 3.23)

- **Scope:** backend aggregation across authorized companies with currency conversion; never presented as formal consolidation (D-217; SRS 3 bullets 7, 8).
- **Hard implementation dependencies:** per-company statements exist (3.3); conversion of companies with different base currencies needs a translation policy (playbook AR-31, AR-38).
- **Activation-only dependencies:** 3.18 for the conversion policy; 3.23 report definitions for operational aggregates.
- **Blocks today:** translation policy not asked; no plan.
- **Independent slices startable now:** aggregation engine for trial balance and statements across authorized companies with the SAME base currency, refusing mixed currencies fail-closed; per-company authorization re-checked; no cross-database SQL (acceptance criterion); integration tests across several company databases. No migration, no owner. The conversion part waits.

### 3.25 Visual report designer (High; prerequisite 3.23)

- **Scope:** designer over stable report definitions: fields, filters, grouping, formulas, charts, PDF/XLSX, authorization-safe execution (SRS 13 bullet 3).
- **Hard implementation dependencies:** stable report definitions: the 3.3 ledger, trial balance and statements, 3.8E RR-1 and RR-4 exist today; the shared export engine exists (`Reporting/PdfReportRenderer.cs`, `XlsxReportRenderer.cs`).
- **Activation-only dependencies:** 3.23 definitions to cover the operational reports.
- **Blocks today:** nothing technical; it is security-heavy (cannot bypass permissions or company isolation).
- **Independent slices startable now:** saved-design schema and authorization-safe execution engine (whitelisted fields per definition, server-side filters, no free SQL) over the existing definitions; company migration Class A likely; designer UI after (Codex track). No owner.

### 3.26 Document and print designer (Medium; prerequisites 3.15, 3.16, 3.12)

- **Scope:** templates for invoices and documents, A4/A5/thermal, barcode, languages, historical template versions; a printed historic document reproduces its original template (SRS 13 bullet 4).
- **Hard implementation dependencies:** documents to print: journal entries, cash vouchers and purchase orders exist now; invoices after 3.15/3.16; images and logos need 3.12 storage (in progress, purge disabled).
- **Activation-only dependencies:** sales and purchase invoice types; legal invoice content (playbook AR-39; S16 PENDING-EVIDENCE; no e-invoice compliance claim).
- **Blocks today:** no plan.
- **Independent slices startable now:** template versioning model (version sealed with the document at approval or print), rendering engine for A4/A5/thermal with barcode, applied first to journal entries and cash vouchers; company migration Class A likely; no owner. Invoice templates follow 3.15/3.16.

### 3.27 Opening balances and legacy migration (Critical; prerequisites 3.17, 3.8B, 3.9C)

- **Scope:** opening-balance adapter (draft journals through normal approval), opening receivables/payables, opening stock, optional full history, reusable templates, final import approval; no duplicates on re-run; reconciliation to source totals (SRS 14.1, 14.2).
- **Hard implementation dependencies:** import framework with mapping templates (3.2D, 3.9C merged); stocktake/adjustment for opening stock (3.8B merged); **3.17 R1 open-item model** (opening receivables and payables must be documents the derived open-item view recognizes, because Q-R1 = A derives the party ledger from documents, not journal lines; this is a HARD implementation edge, not only activation).
- **Activation-only dependencies:** ODP-22 (R5-OD3 to OD5) answers; T6 tax and T8 licensing answers; independent accounting and tax review; verified recovery rehearsal (package topic 11).
- **Blocks today:** ODP-22 pending (section 2). The read-only pilot R5-C3 is authorized in principle (D-392) but its design keeps it unbuilt until the owner approves the P1 backend slice and keeps analysis disabled until T8 is answered (`docs/DATA-MIGRATION-WIZARD-DESIGN-PILOT.md` sections 4 and 11).
- **Independent slices startable now:** none that writes financial data. Docs-only: an implementation plan for R5-C3 and for the opening adapters that states the 3.17 R1 dependency. Code: R5-C3 only after the P1 backend-slice approval (owner).

---

## 2. Owner items R5-OD3, R5-OD4, R5-OD5 and the PR 477 reference

### 2.1 What they are and their status

| Item | Content | Same item elsewhere | Status (evidence) | Recommended answer |
|---|---|---|---|---|
| R5-OD3 | Migration scope, cutoff and timezone, historical modes, opening versus control balances, FX tolerance, references, trial semantics, post-cutover adjustment (package topics 1 to 8 and 12) | P1-15, OR-22, ODP-22; package `docs/OWNER-DECISION-PACKAGE-DATA-MIGRATION-2026-12-03.md` | OPEN: Revision 5 tracker table 3.2 (`docs/QA/design-enhancement/revision-5-tracker/IMPLEMENTATION-TRACKER.md` line 85); register OWNER-2026-12-09-ODP-ANSWERS ("STILL PENDING: ODP-22"); `docs/OWNER-DECISION-PACKAGE-2026-12-10.md` DP-09; `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md` P1-15 PENDING-EVIDENCE | Accept the package recommendations for topics 1 (B starting with A), 2 (A, cutover on the first day of an open period), 3 (A opening-only first; B optional; C deferred), 4 (A, one control amount, difference blocks), 5 (A, tolerance 0), 7 (A, uniqueness on source label, reference, type), 12 (A), as ODP-22 already recommends. Topic 4's owner-reserved parts: the open-item record should be an opening receivable/payable DOCUMENT read by 3.17 R1 (consistent with Q-R1 = A); the migration inventory movement should be a 3.8B adjustment-class document (team recommendation, NOT VERIFIED against a design). Topic 6 (tax): A, with the per-jurisdiction tax policy stated by a qualified reviewer before any financial adapter (ties to R-01 pending, D-550). Topic 8 (licensing): A (analysis in Trial, applying needs a paid licence); under A the D-215 counting question for migrated items arises only for paid licences (team observation; whether paid licences carry a transaction limit is NOT VERIFIED). |
| R5-OD4 | Authorization and separation of duties, retention and legal hold, evidence access, backup and restore ownership (topics 9 to 11) | part of ODP-22 | OPEN (same evidence) | Accept 9 (A: independent-approver rule unchanged; one-user fallback only for the acceptance duty), 10 (A now, B once the legal retention period is known; consistent with ODP-19 = A, D-530), 11 (A, rehearsal recorded before the first financial adapter). |
| R5-OD5 | Per-format approval after independent compatibility review; update, merge, overwrite and automatic posting deferred (topic 1) | part of ODP-22 | OPEN, "with deferral confirmed" (tracker line 87); overwrite and automatic posting stay unauthorized | Accept topic 1 = B starting with A (profile enabled only after an independent compatibility review with fixtures; unknown versions refused). |

These are ONE owner question (ODP-22), not three. Answering it does not by itself unblock 3.27 code: the hard dependency on 3.17 R1 (section 1) and the review conditions of the package stay.

### 2.2 PR 477: reconciliation

GitHub (REST 2026-12-10): PR 477 `docs(r5-c2): data migration wizard design and isolated read-only pilot`, state closed, **merged 2026-12-04T15:18:14Z**; its content is `docs/DATA-MIGRATION-WIZARD-DESIGN-PILOT.md` on main; review record `docs/review-records/PR-477-review.md`. Nothing replaced it: it IS the current design. The next step it defines (R5-C3, read-only pilot) is NOT started.

Every current citation found (grep over `docs/`, `tools/`, `scripts/`):

| File and line | Text | Action |
|---|---|---|
| `tools/roadmap/phases.js:210` | `S("3.27", "Blocked (owner items R5-OD3..OD5; no code; design pilot PR #477 open)")` | EDIT to: `Blocked (owner item ODP-22 = R5-OD3..OD5 / P1-15 pending; no code; design merged as PR #477 (docs/DATA-MIGRATION-WIZARD-DESIGN-PILOT.md); read-only pilot R5-C3 not started; hard dependency on 3.17 R1)`, then regenerate with `node tools/roadmap/generate.js` (check-docs verifies the generated files) |
| `docs/ROADMAP.md:70` | same text (generated) | regenerated from the edit above, never hand-edited |
| `docs/QA/design-enhancement/revision-5-tracker/IMPLEMENTATION-TRACKER.md:166` | R5-C2 "DESIGN DRAFTED in branch ... (Draft PR; NOT merged ...)" | EDIT to "MERGED (PR 477, 2026-12-04, `fd79ca35`); review record PR-477-review" (line 24 of the same file already says merged; the two rows contradict each other) |
| `docs/ACCOUNTING-REFERENCE-PLAYBOOK.md:175` (AR-40) | "approved P1-15/OR-22" | EDIT to "P1-15/OR-22 (ODP-22) PENDING; R5-OD3..OD5 remain owner decisions" (contradicts the register and the standards file line 51) |
| `docs/OWNER-DECISION-PACKAGE-2026-12-05.md:104`, `docs/ROADMAP-RECONCILIATION-2026-12-04.md:76,137`, `docs/MERGE-SEQUENCE-2026-12-04.md:11`, `docs/WINDOWS-PREVIEW-2026-12-05.md:178`, review records 478, 489, 499 | dated snapshots | NO edit (historical records keep the state of their date) |

The same `phases.js` edit should correct the other stale states of finding 4 (3.13 PR 471 merged; 3.14 S2b, S3b, S5 screen merged; 3.15 S3, S3 follow-up, S4a merged). `tools/roadmap/**` is not on the protected list (only `tools/verify/**` is); NOT done in this PR to keep it docs-only and single-file as briefed.

### 2.3 Other inconsistencies found

- Playbook AR-40 versus register (above).
- `docs/OWNER-DECISION-REPORT-3.13-2026-12-08.md` section 2 still calls PR 471 "stale" in phases.js; nobody fixed the source; the fix belongs to the phases.js edit.
- PR 719 (Draft, docs) asks for registry authorizations for PRs 714, 717 and 718; PR 717 is already merged (2026-12-10T13:29Z). The lead should confirm whether the 717 part is moot (NOT VERIFIED what 719 contains beyond its title).

---

## 3. Genuinely unresolved owner decisions affecting 3.13 to 3.27

Checked against D-527 to D-551 and the register rows; anything answered there is NOT re-asked (ODP-01 to 08, 10 to 21, 23 to 25; PA-1 to PA-8; Q-E 1 to 5; QE-4 O2; O4; R-01 direction; OQ-8/OQ-9; DP-01 to DP-10). Three kinds remain.

**(a) Open questions (an answer is needed):**

| # | Item | Affects | Recommended answer |
|---|---|---|---|
| 1 | ODP-22 = R5-OD3/OD4/OD5 = P1-15 (twelve migration topics) | 3.27 | As section 2.1 (accept the package recommendations; topics 6 and 8 as stated there). |
| 2 | O2 design OQ-1: cancel a HELD shape-2 invoice with no live journal and re-issue it in the control period | 3.13 shape 2 activation, 3.16 B3 | Yes, limited as the design recommends (reason, number voided per D-050, audit, separate permission, SoD). |
| 3 | O2 design OQ-2: conditional right on a shape-2 type | same | B for Release 1 (stay Pending with a clear message; contract-asset two-step path as a recorded future slice). |
| 4 | O2 design OQ-3: adopt the P-2 close blocker for evidenced, uninvoiced shape-2 deliveries | same | A only if returns (S4d3-6) exist before activation; otherwise keep shape 2 inactive (recommendation, team judgment). |
| 5 | 3.17 IFRS 9 expected-credit-loss and IAS 32 gaps (retained open by D-530) | 3.17 release scope | Record as a Release 1 compliance gap with no automatic write-off (Q-R8 = A already); revisit with V-13 professional validation. |
| 6 | 3.8C ODP-18 Q-R7 (reservation conflicts and mandatory reversals) | 3.16 Q-S9 (reserved stock), indirectly | Commission the separate reviewed design the owner asked for; 3.16 keeps "no reservation" (D-257). |

**(b) Exact-change authorizations (direction already approved; the owner authorizes the exact diff when it is presented, not now):** 5k guard replacement (ODP-10, D-529); S4d-7 tax migration and second guard replacement (ODP-09; also needs Syrian tax evidence); additive tax categories (ODP-11); 0055/0058 gap guard (ODP-15); 3.14 PA-3 reversal-line guard (PR 724 draft, number 0067 proposed, NOT allocated) and PA-4 replacement migration (drafting only); O2-2 (M-1, unless classified A), O2-3 (M-2), O2-7 (M-3); S4d-8 R5 resolution record; 3.15 S5 to S8 and S10 company migrations (Class B likely); D-214 opening for 3.14 (after the independent accounting and security reviews, PA-2 validation per D-551 and PA-8 revocation design). Recommendation: present them one at a time in dependency order (section 5), never bundled with unrelated diffs.

**(c) Future-phase questions not yet written (to be collected ONCE per phase plan, not asked now):** 3.18 revaluation method and rate source; 3.19 endorsement and dishonour treatment (legal evidence); 3.21 auto-posting policy; 3.22 clearing mapping and approval; 3.24 translation policy for different base currencies. Release-level items unchanged: V-13 professional validation (ODP-24), R-01 Syrian applicability (D-550), V-10/V-11 (ODP-23).

---

## 4. Completion estimate by implementation slices

**Method.** Merged slices counted from the phase trackers and GitHub merge commits on main (`git log --grep`, REST). Remaining slices counted from the slice tables of the phase plans (3.13 S4d, S4d3-5, S4d-8 R0-R7, O2 11.3, S5b; 3.14 section 5 and the PA list of PR 714's audit; 3.15 section 5; 3.16 and 3.17 section 5). For 3.18 to 3.27 no plan exists: the figure is an ANALOGY estimate (similar-risk phases had 6 to 13 slices). Slices differ in size by a factor of about 3 (a pure planner versus a Class B migration slice), so these are counts, not effort-weighted.

| Phase | Merged slices (evidence) | Remaining slices | Of which owner-gated before merge | Uncertainty |
|---|---|---|---|---|
| 3.13 | about 45 code sub-slices (phases.js "40 merged" plus S4d-5b PR 675, D-348 3(h) PR 669 and later ones; 55 code PRs) | 26 to 32: O2-0b to O2-8 (8 net; O2-6 sits inside R3), S4d-8 R1 to R7 (7), 5k (1), S4d-7 (1 to 2), S5b (3: pure margin, cost storage, bonus allocation), ODP-08 B cumulative-rounding planner variant (1 to 2), presets OR-16/ODP-03 C (1 to 2), ODP-11 and ODP-15 (2), S4d3-6 returns (1+, NOT VERIFIED), activation (1) | about 9 | medium; 3.13 keeps growing as designs land (O2 added 9) |
| 3.14 | 9 (S1 #206, presets #229, S2a #247, S3a #250, S4 screens #252, S5 backend D-411, S5 screen D-416, S2b #662, S3b #702) | 10 to 12: PR 714, PA-2 validation, PA-1, PA-3, PA-4 draft, PA-5 policy engine, PA-7 presets, PA-8 command plus revocation design (1 to 2), S5 voucher navigation and type filter, S6 hardening, activation | about 3 plus D-214 | low |
| 3.15 | 5 (S1 #301, S2 #314, S3 #632, S3 follow-up #696, S4a #712) | 10 to 13: S4, S5, S6, S7, S8, S9, S10, S11 (1 to 3 UI slices), S12, approver preset, activation | about 6 | medium (S10 landed cost is large) |
| 3.16 | 0 | 12 to 13: S1 to S5, B2 to B7, P-TERMS sales side | about 6 | medium |
| 3.17 | 0 | 12 to 14: R1 to R6, B2 to B7, P-TERMS/P-FX if placed here | about 6 | medium |
| 3.18 to 3.27 | 0 | 57 to 81 (estimate: 3.18 6-8, 3.19 7-9, 3.20 5-7, 3.21 5-7, 3.22 4-6, 3.23 8-12, 3.24 3-5, 3.25 6-8, 3.26 5-7, 3.27 8-12) | unknown | high (no plans) |
| **Total 3.13 to 3.27** | **about 59** | **about 127 to 165** | at least 30 | |

By slice count, 3.13 to 3.27 is about 27 to 32 percent implemented (59 of 186 to 224), and the merged part is almost entirely INERT (not activated). **Remaining effort (ESTIMATE, not a commitment):** GitHub shows roughly 8 to 15 merged PRs per day on 2026-12-09 and 2026-12-10 across all phases and both tracks, of which about 4 to 8 per day were phase implementation slices (the rest docs, UI, CI, tests). At 4 to 8 slices per day, 127 to 165 slices are roughly 16 to 41 working days of agent capacity, equivalent to about 65 to 165 agent-sessions if one Critical slice takes 0.5 to 1 agent-session including its independent review and CI rounds. Owner waiting time (at least 30 owner-gated merges, ODP-22, Syrian evidence, V-13) is NOT included and is likely to dominate the calendar.

---

## 5. Critical path to close 3.13, 3.14, 3.15 and what it unblocks

"Close" below means implementation complete and ready for activation; activation itself needs the owner gates named.

**3.14 (shortest; do first).**
1. PR 714 (pre-activation (e), (h), (i); open, Draft, head `a8bdb437`): all test checks green on that head but `merge-gate` failed and GitHub reports `mergeable_state: dirty` (conflict with main) at reading. Merge main, re-pin the registry per D-543, rerun CI, independent review.
2. PA-2 validation suite (D-551: physical cash, bank, overdraft limits, insufficient funds, concurrency, reversals, period boundaries) after 714 merges; no overdraft activation.
3. PA-1 soft-closed permission build (service only); PA-5 policy engine (service first).
4. PA-7 preset slice (least privilege, SoD tests; system migration, queued behind PR 704's 0045).
5. PA-8 offline review-recording command and the revocation design.
6. PA-3 guard (PR 724; exact migration authorization) and PA-4 drafting.
7. S6 hardening; then the two independent reviews of D-214; the owner opens D-214.
Unblocks: 3.16 B6 and 3.17 B2/B3 activation; 3.19/3.20/3.22 posting.

**3.15.**
1. S4 purchase-aware stock journal builder (no migration expected; depends on S4a merged and 3.13 S3/S4 code, both on main; D-313 condition "3.13 S3 and S4 safe and reviewed" is met as code, NOT VERIFIED as a recorded finding).
2. S5 goods receipt posting (company migration, Class B likely, owner authorization), S6, S7, S8 (each a company migration), S9, S10 landed cost (contract gates, LQ-16), S11 screens, S12 hardening.
Unblocks: 3.17 payables half (with P-TERMS), 3.21 recurring purchase documents, 3.23 purchase reports, 3.26 purchase document templates.

**3.13 (longest).**
1. O2-0b (docs) then O2-1 pure classifier, in parallel with S4d-8 R1 (pure) and R2 (read-only recheck).
2. O2-2 (evidence record; Class B until classified) then O2-3 (guards, Class B): two authorizations.
3. O2-4 shape-2 pair writer, O2-5 probes (P-2 only after OQ-3), S4d-8 R3 with O2-6, R4, R5 (migration, authorization), R6 UI (Codex track), R7 activation checks.
4. ODP-08 B cumulative-rounding planner variant (needed before activation, ODP-08 text).
5. 5k branch (build allowed; merge only on exact authorization), then S4d-7 tax (after 5k; needs Syrian tax evidence).
6. S5b (ODP-12 A, ODP-13 A) in parallel; presets (ODP-03 C).
7. Activation: S4d-8, with OQ-1 to OQ-3 answered or explicitly accepted fail-closed (O2 design 11.3).
Unblocks: 3.16 B2 to B5 and 3.17 B4/B5 activation. Serial depth about 15 slices with at least 5 owner authorizations on the path.

**What can start in 3.16 and 3.17 without waiting for any of this:** 3.16 S1, S2, S3, S4, P-TERMS; 3.17 P-FX, P-TERMS purchase side, R1 and R2 purchase half, R3 (needs one Class B authorization), R5 purchase half. PR 717 named in the brief is Phase 3.8D (E2c, merged); it is on the 3.8E to 3.23 path, not on the 3.13 to 3.15 path.

---

## 6. Recommended agent allocation for the next sessions

Within the strict maximum of five agents including the lead (D-541; D-552 allocation pending in PR 728). One writer per worktree; one migration-bearing PR per database at a time; Sonnet by default, Opus for the Critical accounting and security reviews (D-466).

| Agent | Track | Next slices, in order | Migration slot use |
|---|---|---|---|
| Lead | coordination, merges, owner packages | land PR 714 path decisions; present exact authorizations one at a time (PA-3, 3.15 S5, O2-2); fix the stale phases.js states (section 2.2) in a small docs/tools PR; ODP-22 reminder in the next owner package | allocates 0067 in merge order |
| Agent 1 | 3.13 | O2-0b, O2-1, S4d-8 R1, R2, ODP-08 B planner variant, then O2-4 once O2-2/O2-3 are authorized | O2-2 needs the company slot after 3.15 S5 or before it, lead decides |
| Agent 2 | 3.14 | PR 714 to merge, PA-2 validation, PA-1, PA-5, PA-8, S6 | PA-3 0067 candidate; PA-7 system after 0045 |
| Agent 3 | 3.15 | S4 (no migration), S5 owner package and build, then S6 to S8 serially | 3.15 S5 company migration |
| Agent 4 | independent reviews first; otherwise dependency-ready work | full-diff reviews of agents 1 to 3 (Opus for Critical); in idle time: P-FX gate (pure, no migration), then 3.16 S1 to S4 (S1 needs the slot) or 3.17 R1 purchase half after P-TERMS | 3.16 S1 or P-TERMS only when the slot is free |

UI slices (3.16 S5, 3.17 R6, O2-8, S4d-8 R6, 3.15 S11) go to the Codex track per D-461 or to a lead-registered Claude row in `docs/COORDINATION.md`; the ChatGPT temporary cover ended 2026-12-10 per the 2026-12-08 register sync (NOT VERIFIED whether extended).

---

## 7. NOT VERIFIED (consolidated)

- Slice counts for 3.13 merged work (about 45) rely on `tools/roadmap/phases.js` plus later merge commits; no per-PR mapping was redone.
- Classes A/B are planning guesses; the database-safety review classifies each migration.
- Whether paid licences carry transaction limits (topic 8 remark); the content of PR 719; whether the S4d-8 Q3 answer retained by ODP-25 provides the exit of state XR named in the O2 design; S4d3-6 returns scope and blocker; the ChatGPT cover status after 2026-12-10.
- 3.18 to 3.27 slice counts are analogy estimates; no plan exists for any of them.
- Throughput and agent-session figures are estimates from merge history, not measurements.
- No code, test or product build was run for this document; `tools/verify/check-docs.js` and `tools/verify/check-qa.js` were run (see the PR).
