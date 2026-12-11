# Execution plan, phases 3.16 to 3.27 (PLAN, docs only, 2026-12-10)

Status: planning aid. Not an owner decision, migration allocation or activation. Sources (read, not restated): `docs/ROADMAP.md`, `docs/ROADMAP-AUDIT-3.16-3.27-2026-12-10.md` (audit), `docs/PHASE-3.16.md`, `docs/PHASE-3.17.md`, `docs/ACCOUNTING-REFERENCE-PLAYBOOK.md` (AR-n). Where they differ, the register, `docs/DECISIONS.md` and the phase plans win. Classes A/B are PLANNING GUESSES (the database-safety review classifies; Class B = exact-migration owner authorization, D-528). Migration slots are allocated by the lead in merge order in `docs/INTEGRATION-STATUS.md` (one migration-bearing PR per database at a time; next free company 0067 per the audit, NOT VERIFIED). No accounting rule is invented here: unknowns are "OQ" (owner question) or "ARQ" (accounting-reference question, to be answered from IAS/IFRS and Syrian-law evidence).

**Common completion criteria (every slice).** Targeted backend and frontend tests for the change; PostgreSQL tests only on the isolated 5433 cluster; `tools/verify/check-docs.js` and `check-qa.js` for docs/UI; registry count bumped by exactly the slice's tests (DP-02 limits); independent full-diff review recorded in `docs/review-records/`; exact-head CI green via `verify-head.js`. UI slices: AR RTL + EN LTR, 3 sizes, screenshots inspected, Playwright smoke, Tauri compile check, design-fidelity evidence. NOTE: no `local-ci.sh` exists on this base (searched); if the lead provides one, "local-ci.sh green" is added to every slice; until then run the targeted suites above and report only what ran. Review type: Opus/Critical accounting+security review for Critical slices that post or guard; Sonnet independent review otherwise (D-466).

## 1. Dependency map

| Phase | Class | Hard build deps | Activation-only deps | Runs in parallel with |
|---|---|---|---|---|
| 3.16 Sales | Critical | merged 3.13 parts, 3.11, 3.9B | 3.13 activation (B2-B5), D-214 (B6) | 3.17 P-FX/P-TERMS/purchase half, 3.18(a,b), 3.19(b,c), 3.20(a,b), 3.21(b,c), 3.22(b), 3.23 ledger reports, 3.24(same-currency), 3.25, 3.26 |
| 3.17 AR/AP | Critical | 3.15 S1-S3 (merged), 3.16 S1-S3 for sales half, P-TERMS, P-FX | D-214, 3.15 S5-S8, 3.16 B2-B4 | as 3.16 |
| 3.18 FX | Critical | 3.17 R3 (realized); ledger+rates (unrealized) | 3.17 Block B; D-459 interim guard | 3.19-3.26 early slices |
| 3.19 Cheques | Critical | 3.14 S1 (merged); 3.17 R1/R3 for links | D-214, 3.17 B | 3.20(a,b), 3.21, 3.22, 3.25, 3.26 |
| 3.20 Bank rec. | High | 3.2D/3.9C import (merged), 3.14 S1; 3.19 for cheque match | D-214, 3.17, 3.19 | 3.21, 3.22, 3.25, 3.26 |
| 3.21 Recurring | High | journal service (merged), Windows service host; 3.15/3.16/3.17 types for commercial/payments | auto-post policy (OQ) | most |
| 3.22 Inter-branch | High | ledger `BranchId` (merged) | D-214; plan answers | most |
| 3.23 Op. reports | Medium | per report (section 3.23) | posting activation for real data | 3.24, 3.25 partly |
| 3.24 Aggregation | High | 3.3 statements; 3.18 + 3.23 for conversion | 3.18 translation policy | 3.25, 3.26 |
| 3.25 Report designer | High | 3.3/3.8E definitions, export engine | 3.23 definitions | 3.26 |
| 3.26 Print designer | Medium | 3.12 storage, existing documents; invoices after 3.15/3.16 | invoice legal content (PENDING-EVIDENCE) | 3.25 |
| 3.27 Opening/legacy | Critical | 3.17 R1 (HARD), 3.8B, 3.9C | ODP-22 (= R5-OD3..OD5 = P1-15, OPEN), T6, T8, recovery rehearsal | nothing that writes data until ODP-22 |

Shared prerequisites, build once: **P-FX** (pure gate `fx_settlement_not_supported`, no migration, no owner) and **P-TERMS** (seal due date at approval; likely company migration, Class A).
Parallel groups: G1 = {P-FX, 3.16 S1-S4, 3.17 purchase half after P-TERMS}; G2 = {3.18 plan/arithmetic, 3.19 plan/register, 3.20 import/matching, 3.21 scheduler, 3.22 plan/report}; G3 = {3.23 ledger reports, 3.24 same-currency engine, 3.25 engine, 3.26 engine}. Only ONE migration-bearing PR integrates at a time across all groups; sequence them by the lead.

## 3.16 Sales (Critical) - detailed plan `docs/PHASE-3.16.md` section 5
- Slices: S1 foundation (company mig, Class A likely, High); S2 quotation/order role 0 (none, High); S3 delivery/invoice/return skeletons, test composition (none, High); S4 inert credit-limit seam (none, Medium); P-TERMS sales side (company mig, Class A likely, High); S5 screens (UI, Codex track D-461 or lead-registered row). Block B: B2 direct invoice, B3 separate-mode delivery, B4 returns, B5 margin (S5b, OR-12/13), B6 cash/mixed (D-214), all Critical, company migs Class B likely.
- Completion: scenario 21.1 (direct half after B2, separate half after B3); no duplicate stock/ledger effect; historic prices never recomputed; FX settlement refused (P-FX); counting hook called on posting.
- Invariants to test: one approval = one stock effect + one revenue/receivable entry; delivery+invoice never double revenue or stock; snapshots immutable; no client price; branch/permission scope; sales permission codes in no preset.
- Review: Sonnet for S1-S5; Opus Critical for B2-B6.
- Open: Q-S1..Q-S10 answered as A by D-530 (re-read before use); shape 2 needs P1-1R (O2). No new questions.
- START NOW: S1 (needs migration slot), then S2, S3, S4 sequentially; P-FX immediately (no slot).

## 3.17 Receivables and payables (Critical) - detailed plan `docs/PHASE-3.17.md` section 5
- Slices: P-FX (High), P-TERMS purchase side (High); R1 open-item read model (High); R2 ageing/statements (Medium); R3 allocation records, no posting (company mig, Class B likely, Critical); R4 credit-limit seam (Medium); R5 note skeletons (High); R6 screens (UI); Block B: B2 voucher linkage, B3 advances, B4 note posting, B5 control reconciliation + close probes, B6 limit enforcement, B7 counting hook + E2E (all Critical except B6/B7 High; D-214 and 3.13 activation).
- Completion: linking never creates a second entry; subledger = control account; ageing correct (Q-R7 buckets = A, D-530); cross-currency/rate allocation refused; counting hook once per posted effect.
- Invariants: allocation sums <= voucher/document open amount; same party, direction, currency; concurrent allocations of one voucher serialize; un-allocation audited; reconciliation finding blocks period close; no auto repair of posted records.
- Review: Opus Critical for R3 and all Block B; Sonnet for R1, R2, R4-R6.
- Open: IFRS 9 expected credit loss and IAS 32 gaps retained open by D-530 (OQ #5 of audit section 3a).
- START NOW: P-FX; P-TERMS purchase side; then R1 and R2 purchase half. R3 waits for R1 + P-FX and a Class B authorization.

## 3.18 Foreign-exchange differences (Critical) - NO plan exists
- Slices: (a) PHASE-3.18 plan + one owner/ARQ package (docs, High); (b) pure realized/period-end difference arithmetic library, unwired, playbook AR-29..31 as unit tests (none, Critical arithmetic); (c) rate-source record (company mig, Class B likely); (d) realized difference posting at settlement (Class B, Critical); (e) unrealized remeasurement/revaluation posting (Class B, Critical); (f) year-end/opening balances for FX companies (Class B, Critical); (g) screens.
- Completion: unit arithmetic exact; PostgreSQL settlement/revaluation tests; rate source recorded per entry; D-459 guard replaced only with exact authorization; Opus Critical review of d-f.
- Invariants: difference entry balances; re-running revaluation is idempotent; no difference on base-currency items; realized + unrealized reconcile to ledger; rounding residual (OR-20, AR-30) handled per approved policy.
- Open (ARQ/OQ, collect once in the plan): revaluation by reversal vs delta; monetary/non-monetary classification source; rate source; residual rounding.
- START NOW: (a) and (b). (d)-(f) wait for plan answers and 3.17 R3.

## 3.19 Cheques (Critical) - NO plan exists
- Slices: (a) PHASE-3.19 plan (docs); (b) cheque register + state machine without entries, draft/transition/audit/idempotency (company mig, Class A likely, High); (c) per-company cheque policy settings per OD-13 (APPROVED), validated against the chart, inert (company mig, Class B likely, High); (d) links to parties/invoices/receivables (after 3.17 R1/R3); (e) entries for each transition (Class B, Critical; D-214, 3.17 B); (f) due dates/notices/reports; (g) screens.
- Completion: PostgreSQL state-machine and reconciliation tests; no entry without approved policy; Opus review for (c), (e).
- Invariants: illegal transitions refused; one cheque cannot be deposited/endorsed twice; entry balances per transition; returned-cheque restores receivable exactly once.
- Open: endorsement and dishonour treatment need Syrian legal evidence (AR-32 ENG/LAW, R-01 pending D-550): endorsement stays REFUSED until answered; "receipt equals settlement" is PENDING-EVIDENCE.
- START NOW: (a), then (b); (c) after the 3.15 S4a pattern review.

## 3.20 Bank reconciliation (High) - NO plan exists
- Slices: (a) bank-statement import adapter with staging, mapping, duplicate detection (company mig, Class A likely, High); (b) pure matching-suggestion function (amount, currency, date, reference; partial and one-to-many; none, Medium); (c) read-only match records against bank-bound journal lines (Class A likely, Medium); (d) manual/smart reconciliation workflow + approval (High); (e) separate adjustment documents for fees/differences (Class B, Critical, needs posting); (f) cheque matching (after 3.19); (g) screens.
- Completion: PostgreSQL matching and duplicate tests; re-import creates no duplicate; matched total equals statement total or a visible difference remains.
- Invariants: a ledger line matched at most up to its amount; unmatched difference never silently written off; adjustments only through approved documents.
- Open: none new beyond plan; tolerance defaults in the plan as ARQ.
- START NOW: (a) and (b) in parallel (different files).

## 3.21 Recurring documents and scheduler (High) - NO plan exists
- Slices: (a) PHASE-3.21 plan (docs); (b) scheduler core: run ledger with idempotency key per (template, cycle), pause, failure reason retained, clock/timezone rules (company mig, Class A likely, High); (c) recurring journal templates producing DRAFT journals only (Class A likely, High); (d) recurring commercial documents as drafts (after 3.15/3.16 Block A); (e) scheduled payments (after 3.17); (f) conditional auto approval/posting (Class B, Critical, OQ); (g) alerts/history screens.
- Completion: PostgreSQL idempotency and gate tests (scenario 21.7); two runner instances never create a duplicate; a failed run keeps its reason and can resume.
- Invariants: one document per (template, cycle); drafts only by default; SoD and closed periods honoured; no bank transfer ever.
- Open (OQ): auto approval/posting policy (AR-34: a scheduler is no evidence an obligation occurred); keep draft-only until answered.
- START NOW: (a) then (b), (c).

## 3.22 Inter-branch settlements (High) - NO plan exists
- Slices: (a) PHASE-3.22 plan + one owner package (clearing mapping per company, approval rule; AR-35); (b) read-only branch balance and "clearing nets to zero" report over existing journal lines (none, Medium); (c) settlement document + clearing entries (Class B, Critical); (d) cross-branch cash transfer extension of 3.14 S3 (D-211 Q7 refuses today; Class B, Critical; D-214); (e) branch financial reports (3.23 overlap); (f) screens.
- Completion: PostgreSQL tests; clearing accounts net to zero across branches per company.
- Invariants: both branch sides posted in one transaction; both branch permissions required; settlement idempotent.
- Open (OQ): clearing-account mapping, approver, whether 3.17 receivable collection by another branch is in scope (NOT VERIFIED).
- START NOW: (a), (b).

## 3.23 Operational reports (Medium) - NO plan exists
- Slices (one per report family, no migration expected): (a) branch and cost-centre reports over ledger (Medium); (b) tax report over sealed snapshots (OD-8 default, Medium); (c) invoice movement + daily transactions (purchase half now, sales after 3.16 S3); (d) customer/supplier statement and ageing (reuses 3.17 R2); (e) sales and purchases reports; (f) gross profitability (needs posted COGS, 3.13 activation; 3.8E valuation open); (g) bank and cheque reports (after 3.20/3.19); (h) RR-4 cash movement already merged (D-411, D-416).
- Completion: PostgreSQL correctness/authorization tests; export equals screen; both languages; shared `DataTable`/export engine only.
- Invariants: report totals equal ledger/subledger; company and branch scope enforced; no free SQL.
- Review: Sonnet. Open: none new (OD-3, OD-4, OD-8 defaults apply).
- START NOW: (a), (b).

## 3.24 Multi-company aggregation reports (High) - NO plan exists
- Slices: (a) aggregation engine for trial balance/statements across authorized companies with the SAME base currency, mixed currencies refused fail-closed, per-company authorization re-checked, no cross-database SQL (none, High); (b) currency conversion (after 3.18; needs translation policy, AR-31, AR-38; OQ); (c) operational aggregates (after 3.23); (d) screens with wording "aggregation, not consolidation" (D-217).
- Completion: integration tests across several company databases; unauthorized company excluded and never leaked; label never claims formal consolidation.
- Invariants: aggregate = sum of per-company reports; same base currency enforced.
- Review: Opus for the authorization boundary (security); Sonnet otherwise.
- START NOW: (a).

## 3.25 Visual report designer (High) - NO plan exists
- Slices: (a) saved-design schema + authorization-safe execution engine: whitelisted fields per definition, server-side filters, no free SQL (company mig, Class A likely, High/security); (b) formulas, grouping, charts (High); (c) PDF/XLSX through the existing renderers; (d) designer UI (Codex track); (e) security test suite.
- Completion: security tests (cannot bypass permissions or company isolation, no injection), designer tests, both languages.
- Invariants: a design never widens the executing user's rights; execution equals the base report for the same filters.
- Review: Opus security review of (a). Open: none. START NOW: (a).

## 3.26 Document and print designer (Medium) - NO plan exists
- Slices: (a) template versioning model: version sealed at approval/print (company mig, Class A likely, High); (b) rendering engine A4/A5/thermal + barcode, applied to journal entries and cash vouchers first (Medium); (c) invoice templates (after 3.15/3.16 types); (d) logos/images via 3.12 storage (after 3.12 purge decision); (e) designer UI (Codex track).
- Completion: rendering tests and visual checks; reprint of a historic document reproduces its original template byte-for-byte equivalent layout.
- Invariants: template edits never alter prior versions; both languages/RTL render.
- Open (ARQ): legal invoice content (AR-39, S16 PENDING-EVIDENCE); no e-invoice compliance claim. START NOW: (a), (b).

## 3.27 Opening balances and legacy migration (Critical) - BLOCKED, no code
- Slices: (a) implementation plan for R5-C3 read-only pilot and the opening adapters stating the 3.17 R1 hard dependency (docs only); (b) R5-C3 read-only pilot (after owner approval of the P1 backend slice and T8); (c) opening-balance adapter creating DRAFT journals through normal approval (Class B, Critical); (d) opening receivables/payables as documents recognized by 3.17 R1; (e) opening stock via 3.8B adjustment; (f) optional full history; (g) reusable templates, final import approval, reconciliation to source totals.
- Completion: PostgreSQL import tests with reconciliation; re-run creates no duplicates; difference blocks approval; verified recovery rehearsal recorded before the first financial adapter.
- Invariants: opening journals balance; control total = sum of party openings; idempotent on (source label, reference, type); cutover date in an open period.
- Open: ODP-22 = R5-OD3/OD4/OD5 = P1-15 = OR-22 is ONE OPEN owner question (12 topics; audit section 2.1 gives recommended answers); T6 tax, T8 licensing; independent accounting/tax review. Roadmap row text for 3.27 is stale (PR 477 is merged; fix in `tools/roadmap/phases.js`, audit section 2.2; not done here).
- START NOW: (a) docs only. Nothing that writes financial data.

## 4. First dependency-ready slices (assign now; verify-owner --for assign and `docs/COORDINATION.md` reservations first)
1. P-FX gate (pure, no migration, no owner).
2. 3.16 S1 sales foundation (takes the single company migration slot; new `Sales/` folder).
3. P-TERMS purchase side (second migration-bearing: queue behind S1 or allocate order).
4. PHASE-3.18 plan + arithmetic library (docs + pure code, no slot).
5. 3.20(a) statement import adapter and 3.20(b) matching function (one migration, Class A likely, queued).
6. 3.21(b) scheduler core (queued migration) and 3.19(b) cheque register (queued migration).
7. No-migration starters: 3.22(b) branch clearing report, 3.23(a) branch/cost-centre reports, 3.24(a) same-currency aggregation, 3.25(a) engine design, 3.26(b) rendering engine.
8. After S1 merges: 3.16 S2, S3, S4; then 3.17 R1/R2 purchase half.
Migration-bearing queue order proposal (lead decides): 3.16 S1, P-TERMS, 3.17 R3 (Class B), 3.20(a), 3.21(b), 3.19(b), 3.26(a), 3.25(a).
