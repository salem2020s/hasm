# Batch 0: central question register (single source of truth for questions AND answers)

Status: PREPARATION for Batch 0 (questions, answers, decisions), prepared 2026-12-14 on `origin/main` `bdaf9a996e02c44a602d6ae9555453079d28e5a8` (merge of PR #817). Documentation only. NOTHING in this file is an owner decision, an authorization, an activation or a professional accounting sign-off. Every answer marked PROPOSED is the preparing agent's recommendation from the cited sources; only the Product Owner (or, for TECH items, the lead under D-048) turns it into a decision, recorded in `docs/DECISIONS.md` / the owner-decision register of `docs/INTEGRATION-STATUS.md` through a later PR. How to answer: `README.md` in this folder.

## Owner acceptance of review recommendations — 2026-12-14

Owner statement in the project conversation: "تمام فينا نعتمدها" (acceptance of the presented review recommendations). Reviewed recommendation baseline: commit `f2c1ccc2d01670efa0a4cf638f584c8364356204` on `docs/batch0-chatgpt-review`.

Scope: accept the proposed product/business and technical directions as a basis for Batch 0 consolidation, including the recommended interim handling of unresolved questions. Preserve the 54 previously approved answers. For the 93 RECOMMEND entries, Cloud may record the accepted direction after checking consistency with the approved SRS, decisions and relevant source. For the 51 CONDITIONAL entries, acceptance is of the recommended direction only; every stated condition remains binding. The 25 OPEN entries are not closed by this acceptance. The original source classifications and evidence are retained until reconciled by Cloud. The 69 tailored entries and the other 154 baseline-preserving dispositions must be distinguished in the review; no claim that every reference was independently verified.

This acceptance does NOT authorize exact migration/guard/protected-file bytes, any D-214 or other activation, external procurement or expenditure, legal or professional sign-off, production data access, release, or a change to the development environments, tooling, CI/merge protections or agent limits. A conflicting or materially changed previously approved requirement must be explicitly reconciled and recorded; no silent supersession. Open external evidence and owner acts remain tracked.

Cloud next session: verify the referenced review revision and current main; independently review the recommendation overlay and factual/source claims, reconcile the accepted answers into the canonical Batch 0 register and existing decision/answer/owner/plan documents, and report only genuine residual owner decisions and external evidence. Recompute the Batch 1/2 dependencies, practical Local/Cloud allocation and schedule. No new implementation until the final allocation and plans are accepted by the owner under the existing strategy. No new primary batch, tool, environment or coordination mechanism is requested.

## ChatGPT review overlay (2026-12-14; owner review draft)

Base: 7df6acaa4da9b687b9e0d37c09701e74f8098fc5. This review covers every existing question by ID, preserving the original 13 fields and all original statuses. The additional **ChatGPT review** line is a recommendation, not an owner decision, exact-hash authorization, independent review, test evidence, professional opinion or release clearance. No implementation or CI is authorized. PRESERVE = previously approved direction retained; RECOMMEND = proposed response retained or refined; CONDITIONAL = proposed direction subject to exact artifact, activation, evidence or professional gate; OPEN = external evidence/act or unresolved issue remains, with recommended interim handling. Existing approved decisions are not silently superseded. Default proposals are a screening disposition based on the existing register, not independent source re-verification of every claim. External links are research leads or official standard summaries, not complete legal source packages. Cloud must reconcile against the current main, independently review changes, update the existing decision/answer/plan records only after explicit owner acceptance, and preserve all current gates. No PR or merge is requested by this document.

## Conventions

- **Id:** `Q-<AREA>-<NNN>`; areas ACC, CDF, SAL, PUR, INV, AR, CASH, FX, TAX, RPT, PRT, MIG, ADM, IDN, SEC, LIC, BKP, UPD, WIN, LNX, DSK, UI, QA (scheme fixed with the companion batch document). Ids are never reused or renumbered.
- **The 13 owner fields** map to each entry as: (1) heading id; (2) Phase/task; (3) Question; (4) Why; (5) Decisions; (6) Evidence; (7) Options; (8) Answer; (9) References; (10) Dependencies; (11) PO approval; (12) Blocks; (13) Batch. Classification and status are on the first line.
- **Status:** APPROVED = an existing decision answers it (cited; not reopened, D-619); PROPOSED = a recommended answer is given here, not yet decided; OPEN = no responsible proposal is possible without evidence or an owner act.
- **Class:** TECH (Claude can resolve under D-048), ACCT-RESEARCH, LEGAL-REG-RESEARCH, PRODUCT-BEHAVIOUR, COMMERCIAL, OWNER-AUTHORIZATION (exact SQL/diff hash, activation instruction, protected change), PROFESSIONAL-VALIDATION/EXTERNAL-EVIDENCE.
- **PO approval:** Y = the Product Owner must decide or authorize (or confirm a finding); N = answered already or resolvable by the lead.
- **Blocks:** implementation / activation / validation / release / none (answered or deferrable).
- **Batch:** `BATCH-1`, `BATCH-2` or `both` followed by the workstream tag `[WS-x]` (WS-POST posting chain 3.13-3.17, 3.19, 3.22; WS-INV 3.8C/3.8D/3.8E; WS-FX 3.18, 3.24; WS-RPT 3.23, 3.25, 3.26 and report/print reads; WS-OPS 3.20, 3.21, Notification Center; WS-MIG 3.27; WS-SEC 4.1, 5.2, 3.12; WS-LIC 4.2; WS-PLAT 4.3-4.6, Windows, Linux; WS-DSK desktop, 4.7; WS-UI 4.8 and UI scope; WS-REL 5.1, 5.3 and validation; WS-GOV CI, protected files, identity governance and numbering registers). The mapping rule is in [README.md](README.md) section 4; the batches are defined in [`../README.md`](../README.md), [`../BATCH-1-PLAN.md`](../BATCH-1-PLAN.md) and [`../BATCH-2-PLAN.md`](../BATCH-2-PLAN.md).
- **DP:** cross-reference to `docs/owner-requests/OWNER-DECISION-PACKAGE-2026-12-14.md` (merged into main with the strategy set) and to audit ids OD-n of `docs/PROGRESS-AUDIT-2026-12-14.md` section 15/20.8. Every DP-01..DP-25 is absorbed by at least one entry (index in OWNER-DECISIONS-OUTSTANDING.md).
- **Labels:** VERIFIED(path) = read today in that file on main (or the named ref); PROPOSED = recommendation; UNVERIFIED = not confirmed. Professional or legal points that need external evidence are marked PENDING-EVIDENCE, like V-13/V-48/R-01.

## Findings while building the register (tracker contradictions; no decision is reopened)

1. **3.8D revaluation RQ-1..RQ-16 are ANSWERED** by D-255 (2026-11-22; also listed as decided in `docs/OWNER-DECISION-REPORT-2026-12-13.md` line 205), but DP-09 and audit OD-10 present them as open. Only the RQ-9 pre-implementation evidence and the Q4 guard diff remain (Q-INV-007, Q-INV-008).
2. **AR-35 / P11 inter-branch clearing mapping is ANSWERED** by row P11 of `docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md` (explicit company mapping, maker-checker, no preset grants); the "still open" remark of the 2026-12-14 register row contradicts it. A one-line owner confirmation of the governing record is requested (Q-ACC-009).
3. **Q-FX-1..3 are ANSWERED** (2026-12-11 consolidated), but `docs/PHASE-3.18.md` still lists them as owner-reserved and F10 still describes "one rate per currency and date" although configurable rate types were decided (Q-FX-001, Q-FX-002). The 3.18 (c) design must follow the decision.
4. **Installer layout Q1-Q12 have an owner direction** (D-544, 2026-12-10); DP-23 and the register row describe them as undecided. What remains is acceptance of the S1b concrete solutions for Q4/Q6/Q9/Q11 and real-Windows verification (Q-WIN-002).
5. **S3e zero-amount receipt is ANSWERED** by D-608 (E-8 = A, "answers register row S3E-ZERO-AMOUNT-2026-12-04") but `hasm-query owner-open` still lists the row as open (Q-CDF-017). Same pattern: OWNER-2026-12-11-L4A-LICENSED-OVER-LIMIT is listed open although D-595 decided it.
6. **AD/Kerberos is deferred beyond Release 1** by D-080 (7); audit B-13 and CP-7 item 9 still list "AD sign-in" as remaining work (Q-IDN-003).
7. **Late landed cost (DP-06 item 5 / Q-CP4a-5)** was answered by D-258 LQ-8 (no early capitalization; reviewed amendment first) (Q-PUR-005).
8. **ODP-22 (3.27 twelve topics)** was kept pending by D-529 and later answered by the 2026-12-11 topics 1-12 (Q-MIG-004).
9. **"LW-M15" naming:** the audit's LW-M15 is a Linux package; the actual LW-M15 package on `origin/docs/lw-m15-package` is an API/CLI reference package. Linux scope is still unconfirmed (Q-LNX-001).
10. **Material unresolved requirement:** the accepted default Q-S9 (refuse tracked items in sales) would leave SRS 9.1 lots/serials unusable for sales in Release 1 (Q-SAL-004).
11. **Material usability gap:** no operational preset roles exist (only administrator/approver presets), and D-254 forbids widening Company Administrator, so wired features stay unusable without a preset matrix (Q-ADM-001). Related: SRS 4.2 cost and date permissions have no catalogue codes (Q-ADM-002, Q-ACC-008).
12. **Default approval coverage:** with D-141 an unmatched document needs no approval; new companies get no seeded policy (Q-ADM-003).

## ACC: accounting, journal posting, reversals, periods, closing

### Q-ACC-001 Order and form of the instruction that opens the D-214 posting gates
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-POST] · **DP:** DP-11 (audit OD-1)
- **Phase/task:** 3.13 effects, 3.14 S2b/S3b, 3.15 S7-S12, 3.16 B2-B6, 3.17 B1-B6, 3.19 entries, 3.22 posting; audit B-19, package CP-3.
- **Question:** In which order may posting paths be activated, and is one staged instruction (each gate opened only when its own review record is bound to the exact head) acceptable, or does every gate need its own instruction?
- **Why:** Nothing posts in production today; every financial path is merged inert or wired-gated. Without an activation instruction Customer Beta is impossible.
- **Decisions:** D-214 (posting closed until recorded independent accounting and security reviews), P2 of 2026-12-11 (stays closed until PA-3, PA-7, authorization and review prerequisites are done; do not re-ask), D-618 (activation gates closed), D-619 (no blanket authorization).
- **Evidence:** VERIFIED(docs/DECISIONS.md D-214, D-618, D-619); VERIFIED(docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md row P2); VERIFIED(src/backend/Hasm.Api/Company/CommercialEndpoints.cs registers only `purchase_order`, per docs/PROGRESS-AUDIT-2026-12-14.md 7.1).
- **Options:** A one consolidated staged instruction (3.14 vouchers and transfers, 3.13 effects, purchase, sales, receipts/payments, cheques, clearing), each gate opened only after its review record is bound to the exact head; B a separate instruction per gate; C keep everything closed until V-13 professional validation.
- **Answer:** PROPOSED: A with the evidence discipline of B (D-619 is respected because each gate still needs its exact-head evidence); C only as a Production (not Beta) condition. P2 forbids re-asking whether to open; this question asks only order and form.
- **ChatGPT review:** CONDITIONAL — Recommend one staged authorization package, but only actual gate-by-gate exact-head evidence and explicit recorded authorization may open posting. No blanket activation; retain D-214/D-619.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: ACT · Responsible: Owner (instruction), Cloud (evidence pack T-ACC-008). Binding conditions: Gate-by-gate exact-head evidence AND explicit recorded owner instruction per gate; nothing opened by the acceptance Evidence to close: Per-gate review record bound to exact head + owner instruction
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding. Entries citing OD-n/T-n remain owner-only and OPEN.
- **References:** SRS 5.2, 19.2-19.3; docs/PHASE-3.14.md; docs/PHASE-3.14-PRE-ACTIVATION-GAP-AUDIT.md.
- **Dependencies:** Q-CASH-002, Q-ACC-005, Q-ADM-001 (presets), Q-ACC-017 (V-13), every per-module activation question.

### Q-ACC-002 Correction of posted entries: reversal versus adjustment
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** all posting phases.
- **Question:** May a posted entry or posted document be edited or deleted, and how is it corrected?
- **Why:** Every posting module needs the correction path.
- **Decisions:** SRS 5.3, 19.3, 21.2; D-009; D-051 (cancel only before any effect); D-044 (back-dated compensation by separate entries).
- **Evidence:** VERIFIED(docs/SRS.md section 5, 19); VERIFIED(docs/DECISIONS.md D-009, D-051, D-044).
- **Options:** n/a (answered).
- **Answer:** APPROVED: never edited or deleted; corrected by an independent reversal or adjustment document with references, approvals and audit.
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: per entry · Responsible: Cloud (implementation). Binding conditions: Original implementation/authorization conditions in the entry stay binding Evidence to close: n/a for the decision; implementation evidence per entry
- **References:** SRS 21.2.
- **Dependencies:** Q-ACC-003, Q-CDF-001.

### Q-ACC-003 Date of a reversal journal
- **Status:** APPROVED · **Class:** ACCT-RESEARCH · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.2C ledger (done), every reversal family.
- **Question:** May a reversal be dated before its original, and how are year-end closing and opening entries reversed?
- **Why:** Reversal families of later modules (vouchers, commercial, cheques) reuse the rule.
- **Decisions:** P1-6 (ACCOUNTING-STANDARDS entry), D-455 (R1/R2, company 0055), D-476 (R3, company 0058, `reversal_before_original`).
- **Evidence:** VERIFIED(docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md P1-6); VERIFIED(docs/DECISIONS.md D-455, D-476).
- **Options:** n/a (answered).
- **Answer:** APPROVED: never before the original; closed periods respected; closing and opening reversals carry the date of the reversed entry.
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: per entry · Responsible: Cloud (implementation). Binding conditions: Original implementation/authorization conditions in the entry stay binding Evidence to close: n/a for the decision; implementation evidence per entry
- **References:** IAS 8 (recollection only, see Q-ACC-004).
- **Dependencies:** Q-ACC-004, Q-ACC-021.

### Q-ACC-004 Prior-period errors: correction only, or restatement of comparatives
- **Status:** PROPOSED · **Class:** ACCT-RESEARCH · **PO approval:** Y · **Blocks:** validation · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.2C closing (done), 3.3 statements; release validation.
- **Question:** When an error in a Final Closed year is found, does Release 1 only post a correction in the current open period, or must it also restate comparatives (IAS 8 retrospective restatement)?
- **Why:** P1-6 records the restatement procedure as PENDING-EVIDENCE; Final Closed periods accept no posting (SRS 19.5), so a restatement can only be a presentation feature.
- **Decisions:** P1-6 ("prior-period errors go through separately controlled correction and restatement procedures"; restatement PENDING-EVIDENCE); SRS 19.5.
- **Evidence:** VERIFIED(docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md P1-6). UNVERIFIED: whether any restatement presentation exists in the statement engine (not found by name).
- **Options:** A correction in the current open period with a reference to the original and a disclosure note only; B A plus a presentation-only restated comparative column in statements; C reopen the closed year.
- **Answer:** PROPOSED: A for Release 1, B recorded as a compliance gap for V-13 review; C contradicts SRS 19.5 for Final Closed periods.
- **ChatGPT review:** CONDITIONAL — Recommend B, subject to owner approval and V-13: preserve Final Closed ledger immutability, post a separately controlled correction and provide reproducible presentation-only retrospective comparatives for material errors when IAS 8 applies; if unavailable, disclose and block claims of IAS 8 compliance. Never reopen the closed year by default. IAS 8 official summary: https://www.ifrs.org/issued-standards/list-of-standards/ias-8-basis-of-preparation-of-financial-statements/ . Test a material prior-year error, restated opening equity/comparatives, reconciliation to immutable ledger, and impracticability disclosure.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: validation · Needed at: REL (compliance claim) / IMPL for B · Responsible: Specialist (V-13), Owner (scope of B in Release 1), Cloud (design). Binding conditions: Owner approval of B; V-13 specialist; closed year never reopened by default; presentation-only; reconcile to immutable ledger; if unavailable disclose and block any IAS 8 compliance claim; tests: material prior-year error, restated opening equity/comparatives, impracticability disclosure Evidence to close: Recorded V-13 view + owner scope decision + passing reconciliation tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the validation gate (table E) is outstanding.
- **Owner decision (2026-12-14):** D1: Retain current-period controlled correction and disclosure for Beta; include presentation-only restated comparatives as a Release 1 target where the qualified specialist confirms applicability; never reopen or modify Final Closed ledger periods; no IAS 8 compliance claim without supporting functionality and evidence. (recorded once in D-634 and `OWNER-DECISIONS-OUTSTANDING.md`; nothing here authorizes exact SQL, activation, spending or sign-off.)
- **Record (lead's application of the decision; not owner wording):** the T-RPT-007 target is conditional on the specialist's confirmation of applicability.
- **References:** IAS 8 (text not recorded as read in S-2 for this point: PENDING-EVIDENCE); Syrian applicability R-01.
- **Dependencies:** Q-ACC-017.

### Q-ACC-005 Posting into Soft Closed periods (PA-1)
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.14 S2b/S3b soft-closed rule (gap (b) of the pre-activation audit).
- **Question:** Who may approve or reverse a voucher or transfer dated in a Soft Closed period?
- **Why:** Both cash posting services refuse soft-closed periods outright today; the approved rule is not built.
- **Decisions:** D-157; D-545 (PA-1 "yes").
- **Evidence:** VERIFIED(docs/PHASE-3.14-PRE-ACTIVATION-GAP-AUDIT.md rows (b), PA-1; `CashVoucherPostingService.cs` 128 calls `allowSoftClosed: false`).
- **Options:** n/a (answered).
- **Answer:** APPROVED: the approver or reverser must hold the existing `company.journalsoftclosed.post` (company scope); no new code. Implementation still open (TECH).
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: implementation · Needed at: IMPL · Responsible: Cloud (implementation). Binding conditions: Original implementation/authorization conditions in the entry stay binding Evidence to close: n/a for the decision; implementation evidence per entry
- **References:** SRS 5.4.
- **Dependencies:** Q-ACC-001.

### Q-ACC-006 What blocks a period close, and is there a materiality threshold
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.2C closing; close-readiness for 3.13 Pending, 3.17, 3.18, 3.20, 3.8C/3.8D.
- **Question:** Which unresolved items block Soft or Final close (accounting Pending documents, V-12 rounding residuals, unacknowledged reconciliation reversal flags, FX base residuals D-459, failed revaluation documents, pending recurring runs), and is any amount below a threshold "immaterial"?
- **Why:** SRS 5.5 and 21.4 require material pending differences to block close but name no threshold; each module adds its own blocker and they must be presented together.
- **Decisions:** SRS 5.5, 9.6, 21.4; D-216 (T-1); D-459; D-571 (S6 rounding tolerance zero); D-572 (reconciliation tolerance zero); D-548 (prevent period closure while effects unresolved).
- **Evidence:** VERIFIED(docs/DECISIONS.md D-459, D-571, D-572, D-548). UNVERIFIED: a single close-readiness report that lists every blocker family (not found).
- **Options:** A every unresolved item blocks (zero threshold), with one consolidated close-readiness report; B a configurable materiality threshold per company; C warning only.
- **Answer:** PROPOSED: A, consistent with the zero tolerances already decided; B would be a new accounting policy and is not recommended.
- **ChatGPT review:** RECOMMEND — Recommend A for unresolved accounting effects, unexplained differences and existing hard gates. Distinguish harmless unposted drafts or future scheduled runs from actual unresolved effects; Cloud must enumerate blockers and preserve existing close rules. No rounding write-off threshold; this is a control rule, not an IFRS materiality conclusion.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: activation · Needed at: IMPL · Responsible: Owner (confirmation) + Cloud. Binding conditions: Accepted direction A: distinguish harmless unposted drafts or future scheduled runs from actual unresolved effects; Cloud enumerates the blockers and preserves existing close rules; NO rounding write-off threshold; control rule, not an IFRS materiality conclusion; lead confirms compatibility with current code before implementation Evidence to close: Tests and review record at implementation
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later activation gate stays tracked separately.
- **References:** SRS 5.5; IAS 1/IAS 8 materiality (not read: PENDING-EVIDENCE).
- **Dependencies:** Q-ACC-015 (V-12), Q-FX-001, Q-CASH-012.

### Q-ACC-007 Year-end carry-forward of inventory layers, open items and open documents
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.2C year end, 3.8D, 3.17, 3.18 (f).
- **Question:** SRS 5.6 requires carrying balances, layers and open documents without duplication or loss. Are cost layers and open receivable items carried by re-creation at year end, or do they continue unchanged while only the GL is closed and reopened by the opening entry?
- **Why:** 3.18 (f) and 3.17 allocation need a definite rule before year-end code changes.
- **Decisions:** SRS 5.6; D-455; D-459; D-018 (cost per item x warehouse).
- **Evidence:** VERIFIED(docs/SRS.md 5.6); VERIFIED(docs/PHASE-3.18.md row (f) "carry-forward of foreign + base"). UNVERIFIED: whether 3.2C re-creates anything besides the opening journal.
- **Options:** A layers, open items and open documents are continuous (no re-creation); only GL balances move through the closing/opening entries; B re-create opening layers and items per year.
- **Answer:** PROPOSED: A (no duplication by construction; B would create a second source of truth).
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: A (no duplication by construction; B would create a second source of truth).. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: IMPL · Responsible: Cloud (lead, D-048). Binding conditions: Lead confirms compatibility with current code before implementation Evidence to close: Tests and review record at implementation
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** SRS 5.6.
- **Dependencies:** Q-FX-001, Q-FX-011.

### Q-ACC-008 Back-dated posting: date permissions and limits
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** every posting module; 3.2C approval policy conditions (OD-14); 3.8D.
- **Question:** SRS 4.2 requires permissions over "dates". Is back-dating into an Open period free for any poster, or does it need a permission or an approval condition (for example more than N days before today)?
- **Why:** The only date-related permission in the catalogue is `company.journalsoftclosed.post`; OD-14 lists back-dated posting as a risk class without a rule.
- **Decisions:** SRS 4.2, 9.5-9.7; OD-14 (risk classes added per module); D-020; D-044.
- **Evidence:** VERIFIED(src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs lines 120, 297: only `company.journalsoftclosed.post` is date-related); VERIFIED(docs/ROADMAP.md OD-14).
- **Options:** A no restriction inside Open periods; B a company-configurable approval condition "document date older than N days" in the existing policy engine (default off); C a dedicated back-date permission.
- **Answer:** PROPOSED: B (reuses the engine, no new permission, default off preserves current behaviour).
- **ChatGPT review:** RECOMMEND — Recommend B+C: separate permission to back-date, configurable age threshold and approval using the existing policy engine. Never bypass closed-period rules; audit the effective date and actor. Default restrict back-dating to authorized users; company chooses approval threshold.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: ACT · Responsible: Cloud (lead: design and catalogue-only code), Owner (preset grant authorization only). Binding conditions: B+C accepted as direction. C = new catalogue-only date permission (lead, D-048, D-554 precedent; privileged, in no preset). Any preset grant of it goes through D-254 with exact-hash authorization (R-4). Default per the accepted direction: back-dating restricted to holders of the permission; whether existing behaviour changes for current users is reported once as a tension with the register answer B "default off". Configurable age threshold and approval via the existing policy engine; audit effective date and actor; never bypass closed periods Evidence to close: Policy-engine tests incl. closed-period non-bypass; catalogue-only code reviewed; owner exact-hash authorization only if a preset grant is requested
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- **References:** SRS 4.2, 9.7.
- **Dependencies:** Q-ADM-003.

### Q-ACC-009 Inter-branch clearing account mapping and approver (AR-35 / P11)
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST] · **DP:** DP-07 (audit OD-8)
- **Phase/task:** 3.22 (a) mapping, posting, settlements; audit B-25.
- **Question:** How are inter-branch clearing accounts mapped and who approves the mapping?
- **Why:** 3.22 posting waits for it. The progress audit and DP-07 treat it as OPEN because `docs/INTEGRATION-STATUS.md` (row OWNER-2026-12-14-CLEARING-BALANCE-MOVEMENT) says "still open".
- **Decisions:** P11 of the 2026-12-11 consolidated directive: "Explicit company-level inter-branch clearing mappings, maker-checker, no preset grants" (design); OWNER-2026-12-14-CLEARING-BALANCE-MOVEMENT (report semantics only).
- **Evidence:** VERIFIED(docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md row P11); VERIFIED(docs/OWNER-DECISIONS-FINAL-2026-12-10.md row P11 "3.22 waits", which predates the answer).
- **Options:** n/a (answered).
- **Answer:** APPROVED (direction, 2026-12-11): explicit company-level mapping, maker-checker, no preset grants. FINDING: the "still open" remark of 2026-12-14 contradicts the 2026-12-11 record; the owner is asked only to confirm that P11 of 2026-12-11 is the governing record (one-line confirmation, see OWNER-DECISIONS-OUTSTANDING).
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: implementation · Needed at: IMPL · Responsible: Cloud (implementation). Binding conditions: Original implementation/authorization conditions in the entry stay binding Evidence to close: n/a for the decision; implementation evidence per entry
- **References:** docs/ACCOUNTING-REFERENCE-PLAYBOOK.md AR-35 (ENG proposal).
- **Dependencies:** Q-ACC-010, Q-ACC-011.

### Q-ACC-010 Which transactions create inter-branch clearing entries
- **Status:** PROPOSED · **Class:** ACCT-RESEARCH · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.22 posting.
- **Question:** Which events produce automatic due-to/due-from lines between branches: stock transfers between warehouses of different branches, cash transfers between branch cashboxes, a voucher of branch A settling a document of branch B, manual journals with lines in several branches?
- **Why:** D-156 posts every voucher line to the voucher's own branch "until 3.22"; 3.22 must define the replacement.
- **Decisions:** SRS 3.6 (settlements between branches); D-007; D-156; P11.
- **Evidence:** VERIFIED(docs/DECISIONS.md D-156 "every line posts to the voucher's own branch until 3.22 (Q11)").
- **Options:** A clearing lines only for explicitly cross-branch documents (transfers and cross-branch settlement), manual journals must balance per branch; B automatic clearing lines for any journal whose lines span branches; C no automatic lines, users post clearing manually.
- **Answer:** PROPOSED: A (deterministic, auditable, no hidden lines in manual journals); B only if the owner wants per-branch balanced trial balances for every journal (see Q-ACC-011).
- **ChatGPT review:** CONDITIONAL — Recommend A: explicit cross-branch transfers and settlements with configured reciprocal clearing accounts and deterministic source linkage; manual journals must follow approved branch policy, no hidden automatic lines. Independent accounting review must validate the combination with Q-ACC-011.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: IMPL · Responsible: Cloud + independent reviewer. Binding conditions: Independent accounting review validates Q-ACC-010+011 together; no hidden lines in manual journals Evidence to close: Review record on 3.22 design
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- **References:** AR-35 (ENG proposal only).
- **Dependencies:** Q-ACC-009, Q-ACC-011, Q-INV-011.

### Q-ACC-011 Must each branch have a self-balancing trial balance
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.22, 3.23 branch reports.
- **Question:** Is a branch-level balance sheet / trial balance required to balance on its own (which forces clearing lines on every cross-branch effect), or is branch reporting only an analytical filter?
- **Why:** Decides whether 3.22 needs B of Q-ACC-010 and how 3.23 branch reports are labelled.
- **Decisions:** SRS 3.5-3.6, 13.1 (branch reports); REPORTING-REQUIREMENTS 10 ("branch-level reporting where authorized").
- **Evidence:** VERIFIED(docs/REPORTING-REQUIREMENTS.md section 3A item 10).
- **Options:** A analytical filter only (labelled "not self-balancing"); B self-balancing branches.
- **Answer:** PROPOSED: A for Release 1 unless the owner requires branch balance sheets; B is a larger posting change.
- **ChatGPT review:** RECOMMEND — Recommend analytical branch reports for Release 1, labelled as not necessarily self-balancing; no claim of separate branch financial statements. Explicit cross-branch documents still reconcile company-wide. Require an explicit later scope decision for full branch balance sheets.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: IMPL · Responsible: Owner (confirmation) + Cloud. Binding conditions: Accepted direction: analytical branch reports for Release 1 labelled as not necessarily self-balancing; no claim of separate branch financial statements; explicit cross-branch documents still reconcile company-wide; full branch balance sheets need an explicit later scope decision; lead confirms compatibility with current code before implementation Evidence to close: Tests and review record at implementation
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** none authoritative (management accounting choice).
- **Dependencies:** Q-ACC-010.

### Q-ACC-012 Formal consolidation versus simple aggregation
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-FX]
- **Phase/task:** 3.24.
- **Question:** Is formal consolidation (eliminations, intercompany, FX consolidation) part of Release 1?
- **Why:** Scope of 3.24.
- **Decisions:** OD-1 / D-217.
- **Evidence:** VERIFIED(docs/ROADMAP.md OD-1; docs/DECISIONS.md D-217).
- **Options:** n/a (answered).
- **Answer:** APPROVED: simple aggregation only; never presented as consolidated statements.
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: per entry · Responsible: Cloud (implementation). Binding conditions: Original implementation/authorization conditions in the entry stay binding Evidence to close: n/a for the decision; implementation evidence per entry
- **References:** SRS 3.7-3.8.
- **Dependencies:** Q-FX-008.

### Q-ACC-013 Revenue recognition timing and Shape-2 (invoice-carried revenue)
- **Status:** APPROVED · **Class:** ACCT-RESEARCH · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.13 S4d3-5i/5j, 3.16 B3.
- **Question:** When is revenue recognised and which document carries it in separate mode?
- **Why:** Governs every sales posting path.
- **Decisions:** D-527 (ODP-02 = A, transfer of control, COGS per IAS 2.34); D-548 (O2 for Shape 2); P6/ESC-1 of 2026-12-11; D-471 P1-1; D-546.
- **Evidence:** VERIFIED(docs/DECISIONS.md D-527, D-548, D-546); VERIFIED(docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md P6/ESC-1).
- **Options:** n/a (answered).
- **Answer:** APPROVED: recognition at the evidenced transfer-of-control date, no forced invoice re-dating, no duplicate revenue, later invoicing is a reclassification; Syrian applicability PENDING-EVIDENCE (R-01).
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: per entry · Responsible: Cloud (implementation). Binding conditions: Original implementation/authorization conditions in the entry stay binding Evidence to close: n/a for the decision; implementation evidence per entry
- **References:** IFRS 15.31, 15.38, 15.105-108; IAS 2.34 (EVIDENCE READ, S-2).
- **Dependencies:** Q-ACC-017, Q-ACC-020.

### Q-ACC-014 Right-of-return model (ESC-2): how are expected returns estimated
- **Status:** PROPOSED · **Class:** ACCT-RESEARCH · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.16 returns / ESC-2 design (`docs/ESC-1-ESC-2-ACCOUNTING-DESIGN.md`).
- **Question:** ESC-2 puts the IFRS 15 B20-B27 refund liability and recovery asset into Release 1 scope. Who determines the expected-return amount: a manual, approved company estimate per period, or a computed historical rate?
- **Why:** The model cannot be implemented without a measurement input; an invented statistical rule would be a new accounting policy.
- **Decisions:** ESC-2 of 2026-12-11 (in scope, separate from actual returns and statutory tax); D-203.
- **Evidence:** VERIFIED(docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md row ESC-2). UNVERIFIED: the measurement section of docs/ESC-1-ESC-2-ACCOUNTING-DESIGN.md (not read in full).
- **Options:** A manual estimate document per period and product group, independently approved, adjusted at each period end; B computed from historical return rates; C defer measurement (refund liability only on actual returns).
- **Answer:** PROPOSED: A (no invented algorithm, auditable); C would contradict ESC-2.
- **ChatGPT review:** CONDITIONAL — Recommend A with documented estimation method, evidence, approval, period-end reassessment and linkage to refund liability/recovery asset; no fabricated default rate. IFRS 15 B20-B27 as already cited. Test estimate changes and actual return settlement without double counting.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: IMPL · Responsible: Cloud, Specialist. Binding conditions: Documented method, evidence, approval, period-end reassessment; no default rate; Syrian applicability pending Evidence to close: Examples + tests; specialist view
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- **References:** IFRS 15 B20-B27 (EVIDENCE READ per D-527 record); Syrian applicability PENDING-EVIDENCE.
- **Dependencies:** Q-SAL-008, Q-ACC-017.

### Q-ACC-015 Rounding-residual reconciliation mechanism for partial deliveries (V-12)
- **Status:** PROPOSED · **Class:** ACCT-RESEARCH · **PO approval:** Y · **Blocks:** release · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.13 S4d-8 recovery, V-12.
- **Question:** How is an unresolved partial-delivery rounding residual (a document left Pending by the cumulative rule) resolved: which account, which approval, which document?
- **Why:** V-12 is a Release 1 acceptance item; internal development accepts the Pending state but release does not.
- **Decisions:** D-471 P1-3 and D-528 ODP-08 = B (cumulative rounding, unsupported composition Pending); D-353; FE-2 (configurable rounding handling as a future enhancement, D-313).
- **Evidence:** VERIFIED(docs/VERIFICATION-BACKLOG.md V-12 "OPEN: NOT IMPLEMENTED"); VERIFIED(docs/DECISIONS.md D-528).
- **Options:** A a dedicated base-only residual correction document posting to a company-mapped rounding account, maker-checker, mandatory reason, no automatic tolerance (mirrors Q-FX-001); B automatic write-off under a threshold; C keep Pending forever (blocks close).
- **Answer:** PROPOSED: A; B conflicts with the zero-tolerance decisions; C makes affected periods unclosable.
- **ChatGPT review:** CONDITIONAL — Recommend A only for independently verified arithmetic residuals, not unresolved tax or source mismatch. Use a mapped rounding account, maker-checker, explicit reason and source references; test exact residual and prohibition of automatic write-offs.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: release · Needed at: REL · Responsible: Cloud, Owner (exact SQL if any). Binding conditions: Only independently verified arithmetic residuals; mapped rounding account, maker-checker, reason; no automatic write-off; V-12 stays open Evidence to close: V-12 closure evidence
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the release gate (table E) is outstanding.
- **References:** OR-2 (IFRS contains no rounding rule; tax rounding PENDING-EVIDENCE).
- **Dependencies:** Q-TAX-002, Q-FX-001, Q-ACC-006.

### Q-ACC-016 Applicability of IFRS to Syrian unlisted entities (R-01 to R-03)
- **Status:** OPEN · **Class:** LEGAL-REG-RESEARCH · **PO approval:** Y · **Blocks:** release · **Batch:** both [WS-REL]
- **Phase/task:** all accounting phases; V-13, V-48.
- **Question:** Which accounting framework is legally required for the target customers (unlisted companies, traders, sole proprietors) in Syria: full IFRS, IFRS for SMEs, or national rules?
- **Why:** Every IFRS-based design conclusion is labelled "Syrian applicability PENDING-EVIDENCE"; a commercial release may not claim compliance without it (D-550, ODP-24).
- **Decisions:** D-550 (IFRS is the design reference, applicability pending); D-609; D-528 ODP-24; P14 of 2026-12-11.
- **Evidence:** VERIFIED(docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md F-1 "UNRESOLVED"); VERIFIED(docs/ACCOUNTING-EXTERNAL-RESEARCH-REQUESTS.md R-01 to R-03, hosts refused).
- **Options:** none can be proposed without the sources.
- **Answer:** OPEN: obtain R-02 (Companies Law 29/2011 financial-statement articles) and R-03 (Law 33/2009) texts; then the specialist confirms (Q-ACC-017). PENDING-EVIDENCE.
- **ChatGPT review:** OPEN — Keep legal applicability pending. IFRS Foundation Syria profile explicitly reports full IFRS for commission-supervised entities and no IFRS for SMEs adoption, but the profile is historical and cannot establish current law for every unlisted trader. Source: https://www.ifrs.org/use-around-the-world/use-of-ifrs-standards-by-jurisdiction/view-jurisdiction/syria/ . Continue IFRS-informed design; obtain current consolidated Laws 29/2011 and 33/2009, relevant decrees and specialist determination by entity type; no universal IFRS compliance claim.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: release · Needed at: REL · Responsible: Owner (obtain texts), Specialist. Binding conditions: Legal applicability stays pending; no universal IFRS compliance claim; profile is historical (2016), internally inconsistent about unlisted entities (F-1), and not current law Evidence to close: Current consolidated laws R-02/R-03 + specialist determination by entity type
- **Final resolution (PO 2026-12-14/15, D-637):** Accounting requirements configurable (company-level reporting framework settings); no unsupported legal/IFRS compliance claim anywhere in product text; unsupported framework features fail closed. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- **Owner decision (2026-12-14):** D9: Prepare the consolidated professional accounting and legal research package; actual specialist engagement, legal applicability confirmation and professional sign-off remain outstanding and must not be marked complete; unaffected implementation continues. (recorded once in D-634 and `OWNER-DECISIONS-OUTSTANDING.md`; nothing here authorizes exact SQL, activation, spending or sign-off.)
- **References:** F-1 (IFRS Syria profile, 2016), R-01..R-03.
- **Dependencies:** Q-ACC-017, Q-FX-003.

### Q-ACC-017 Engagement of a qualified Syrian accounting specialist (V-13, V-48)
- **Status:** PROPOSED · **Class:** PROFESSIONAL-VALIDATION/EXTERNAL-EVIDENCE · **PO approval:** Y · **Blocks:** release · **Batch:** BATCH-2 [WS-REL] · **DP:** DP-22 (audit OD-2)
- **Phase/task:** V-13, V-48; audit B-08.
- **Question:** When is the specialist engaged, and which sources does the owner supply?
- **Why:** Mandatory before commercial release (ODP-24, P14); calendar lead time is weeks; nothing in the repository can substitute it.
- **Decisions:** D-472, D-528 ODP-24, D-550, D-609, P14/ODP-24 of 2026-12-11.
- **Evidence:** VERIFIED(docs/VERIFICATION-BACKLOG.md V-13, V-48); VERIFIED(docs/ACCOUNTING-EXTERNAL-RESEARCH-REQUESTS.md R-09).
- **Options:** A engage now for a staged review (revenue, purchasing, tax, FX, valuation, opening balances); B engage at release candidate; (dropping it contradicts D-472 and is not offered).
- **Answer:** PROPOSED: A; Cloud prepares the consolidated package (about 24 agent-hours, audit B-08).
- **ChatGPT review:** CONDITIONAL — Recommend engaging a qualified Syrian accountant early, with legal/tax counsel where required; Cloud prepares V-13/V-48 evidence and examples. No engagement or signature is claimed; commercial release remains gated.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: release · Needed at: REL · Responsible: Owner (procurement), Cloud (package). Binding conditions: No engagement or signature claimed; commercial release gated Evidence to close: Signed specialist report on file
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the release gate (table E) is outstanding.
- **Owner decision (2026-12-14):** D9: Prepare the consolidated professional accounting and legal research package; actual specialist engagement, legal applicability confirmation and professional sign-off remain outstanding and must not be marked complete; unaffected implementation continues. (recorded once in D-634 and `OWNER-DECISIONS-OUTSTANDING.md`; nothing here authorizes exact SQL, activation, spending or sign-off.)
- **References:** RESEARCH-PLAN.md RP-01.
- **Dependencies:** most ACCT-RESEARCH questions.

### Q-ACC-018 Guard gap in migrations 0055/0058 for reversal rows inserted in status 5 or 6
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** OR-15; ODP-15.
- **Question:** Authorize the exact Class B guard migration that closes the gap when it is presented.
- **Why:** Direction approved, bytes not yet authorized; reversal integrity must hold before posting activation.
- **Decisions:** D-529 ODP-15 = A (direction only).
- **Evidence:** VERIFIED(docs/DECISIONS.md D-529); VERIFIED(docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md OR-15).
- **Options:** authorize the exact hash / request changes.
- **Answer:** PROPOSED: authorize after the independent database-safety review of the generated file; template "I authorize exact bytes sha256 <hash> of <path>".
- **ChatGPT review:** CONDITIONAL — Recommend the existing proposed answer: authorize after the independent database-safety review of the generated file; template "I authorize exact bytes sha256 <hash> of <path>".. Preserve all exact-head, independent-review, legal/professional and activation prerequisites; no authorization or evidence is asserted.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: ACT · Responsible: Owner, Cloud. Binding conditions: Exact-bytes SHA-256 authorization only after independent database-safety review; acceptance authorizes NO bytes Evidence to close: Owner exact-hash instruction + review record
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- **References:** docs/MIGRATION-GUARD.md.
- **Dependencies:** Q-ACC-001.

### Q-ACC-019 Manual journals that credit a cash or bank account (overdraft check)
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.14 PA-2.
- **Question:** The rule that refuses a manual journal overdrawing a ledger account bound to a cash or bank account is already live. PA-2 was confirmed only "conditionally after validating bank overdraft and cash-account scenarios". Which scenarios must pass before the condition is lifted?
- **Why:** D-545 leaves PA-2 conditional; the test list is not defined.
- **Decisions:** D-213; D-545 (PA-2 conditional); D-551; P13 (overdraft only via authorized facilities).
- **Evidence:** VERIFIED(docs/PHASE-3.14-PRE-ACTIVATION-GAP-AUDIT.md PA-2 and "behaviour change" note); VERIFIED(docs/DECISIONS.md D-545).
- **Options:** A the validation set: physical cashbox never negative, bank account with and without a facility, concurrent payments and transfers, reversal of a receipt that would overdraw, manual journal with mixed lines; B ratify without further tests.
- **Answer:** PROPOSED: A, recorded in docs/PHASE-3.14-PA2-VALIDATION-REPORT.md (exists; content not re-read: UNVERIFIED whether it already covers all five).
- **ChatGPT review:** RECOMMEND — Recommend option A and rerun the documented PA-2 scenarios against the actual head, including simultaneous payments and reversal overdraft. Do not lift the condition on the strength of this review.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: activation · Needed at: ACT · Responsible: Cloud. Binding conditions: Rerun PA-2 scenarios on the actual head incl. concurrent payments and reversal overdraft; condition not lifted by this review Evidence to close: Executed scenario results on exact head
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later activation gate stays tracked separately.
- **References:** SRS 10.1; D-213.
- **Dependencies:** Q-CASH-003.

### Q-ACC-020 Shape-2 recovery questions (S4d-8 Q1-Q10)
- **Status:** APPROVED · **Class:** ACCT-RESEARCH · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.13 S4d-8 R3-R7.
- **Question:** Recovery of approved, stock-issued documents that cannot post (creator attribution, mapping version, permissions, cancellation).
- **Why:** Activation criteria of S4d-8 depend on them.
- **Decisions:** ODP-25 (OR-3..OR-6 retained); P3, P4, P5 of 2026-12-11; D-528 ODP-04, ODP-05; D-554.
- **Evidence:** VERIFIED(docs/OWNER-DECISION-REPORT-2026-12-13.md line 205 "S4d-8 Q4/Q9/Q10 ... Q1-Q3 ... already decided"); VERIFIED(docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md P3-P5).
- **Options:** n/a (answered).
- **Answer:** APPROVED: keep D-348 creator attribution with separate audit of the recovery actor; refuse on mapping-version conflict; separate recover/resolve permissions, no preset grants, independent actors. Remaining S4d-8 Q5/Q8 per OR-8 stay PENDING-EVIDENCE/owner as recorded there (UNVERIFIED whether any is still live).
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: per entry · Responsible: Cloud (implementation). Binding conditions: Original implementation/authorization conditions in the entry stay binding Evidence to close: n/a for the decision; implementation evidence per entry
- **References:** OR-3..OR-8.
- **Dependencies:** Q-CDF-008.

### Q-ACC-021 Year-end close with foreign-currency base residuals (D-459 interim guard)
- **Status:** APPROVED · **Class:** ACCT-RESEARCH · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-FX]
- **Phase/task:** 3.2C year end; 3.18 (f).
- **Question:** May a year be closed while a settled foreign position leaves a base residual?
- **Why:** Interim rule until 3.18 (f).
- **Decisions:** D-459; D-528 ODP-20 (policy part: D-459 stays the interim safeguard).
- **Evidence:** VERIFIED(docs/DECISIONS.md D-459, D-528).
- **Options:** n/a (answered).
- **Answer:** APPROVED: no; the guard stays until 3.18 (f) replaces it under exact authorization (Q-FX-011).
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: per entry · Responsible: Cloud (implementation). Binding conditions: Original implementation/authorization conditions in the entry stay binding Evidence to close: n/a for the decision; implementation evidence per entry
- **References:** IAS 21.23, 21.28 (EVIDENCE READ).
- **Dependencies:** Q-FX-001, Q-FX-011.
## CDF: commercial document lifecycle, numbering, recurring documents, notifications

### Q-CDF-001 Cancellation versus reversal of a commercial document
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.13 framework, 3.15, 3.16.
- **Question:** When may an approved document be cancelled instead of reversed?
- **Why:** Every document type needs the boundary.
- **Decisions:** D-051 (cancel only before any stock or ledger effect, explicit permission, reason, audit); SRS 19.3.
- **Evidence:** VERIFIED(docs/DECISIONS.md D-051).
- **Options:** n/a (answered).
- **Answer:** APPROVED: cancel only before any effect; afterwards only a reversal or return/credit document.
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: M-3.13 · Responsible: Lead. Binding conditions: n/a Evidence to close: n/a
- **References:** SRS 4.4.
- **Dependencies:** Q-ACC-002.

### Q-CDF-002 Official number allocation and voided numbers
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.13, numbering service.
- **Question:** When is the official number allocated and may a voided number be reused?
- **Why:** Needed by every registered type.
- **Decisions:** D-015, D-050, D-067, D-068.
- **Evidence:** VERIFIED(docs/DECISIONS.md D-050, D-067, D-068).
- **Options:** n/a (answered).
- **Answer:** APPROVED: allocated at first approval inside the approval transaction (per fiscal year of the document date), kept through re-approval, never reused; the document date stays inside the numbered fiscal year.
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: M-3.13 · Responsible: Lead. Binding conditions: n/a Evidence to close: n/a
- **References:** SRS 7.6.
- **Dependencies:** Q-CDF-003, Q-CDF-004.

### Q-CDF-003 Numbering per branch and configurable prefixes for commercial types
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** activation · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.13/3.16 S2 default prefixes `QT`, `SO`, `DN`, `INV`, `RTN`; numbering register (LW-M14 M-H).
- **Question:** SRS 7.6 requires numbering flexible by company, branch, type and fiscal year. Commercial types use the default `year-sequence` rule because the built-in registry cannot configure them (D-067). What is the Release 1 default and when may a rule be changed?
- **Why:** Activation of sales/purchase types exposes their numbering rule; a later change of a rule mid-year breaks continuity.
- **Decisions:** SRS 7.6; D-015; D-067 (rule of a commercial type not configurable yet).
- **Evidence:** VERIFIED(docs/DECISIONS.md D-067); VERIFIED(docs/PHASE-3.16.md row S2 default prefixes, "TEAM choices, configurable once the type is listed").
- **Options:** A per company per type per fiscal year, optional branch segment configurable per type, rule changes allowed only before the first number of a fiscal year; B mandatory per-branch sequences; C keep the non-configurable default.
- **Answer:** PROPOSED: A (meets SRS 7.6 without forcing branch sequences on single-branch companies); C fails SRS 7.6.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: A (meets SRS 7.6 without forcing branch sequences on single-branch companies); C fails SRS 7.6.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: activation · Needed at: M-3.16 S2 · Responsible: Lead. Binding conditions: rule change only before first number of a fiscal year; if migration needed it is AUTH Evidence to close: numbering tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later activation gate stays tracked separately.
- **References:** SRS 7.6.
- **Dependencies:** Q-CDF-004, Q-CDF-009.

### Q-CDF-004 Is gap-free continuous numbering a legal requirement in Syria
- **Status:** OPEN · **Class:** LEGAL-REG-RESEARCH · **PO approval:** N · **Blocks:** validation · **Batch:** BATCH-1 [WS-REL]
- **Phase/task:** numbering register and continuity report (LW-M14 M-H); 3.13.
- **Question:** Must invoice and voucher numbers be gap-free (and is a voided number an acceptable gap with an explanation), under Syrian commercial or tax rules?
- **Why:** Numbers are allocated at approval and never reused, so voids leave gaps by design; the continuity report shows them. Whether that satisfies the law is unknown.
- **Decisions:** D-015, D-050.
- **Evidence:** VERIFIED(docs/ACCOUNTING-EXTERNAL-RESEARCH-REQUESTS.md R-04 "required invoice particulars", R-06 electronic books). UNVERIFIED: any Syrian numbering rule (no source read).
- **Options:** none until evidence.
- **Answer:** OPEN: research R-04/R-06; current behaviour (gaps explained by the register) stays.
- **ChatGPT review:** OPEN — Keep legal validation open. Maintain monotonic scoped numbering, immutable issued/voided numbers, explicit gap register and audit. Syrian Legal Encyclopedia discusses Commercial Law 33/2007 arts 16–19 book controls: https://arab-ency.com.sy/law/details/163639 ; this does not establish a gap-free invoice rule. Obtain current tax invoice and e-invoicing instructions before statutory claims.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: validation · Needed at: M-RC · Responsible: Spec. Binding conditions: keep monotonic scoped numbers, immutable voided numbers, gap register and audit; no statutory claim Evidence to close: R-04/R-06 evidence
- **Final resolution (PO 2026-12-14/15, D-637):** Sequential numbering per series; void records immutable; a number is never reused; auditable explanations for voids/gaps; no legal-compliance claim. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- **References:** Commercial Law 33/2007 (L-1, books), R-04, R-06.
- **Dependencies:** Q-PRT-007.

### Q-CDF-005 Direct versus separate stock-effect mode
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.13 G7.
- **Question:** Where is the mode chosen and when is it frozen?
- **Why:** 3.15/3.16 registration.
- **Decisions:** D-052 (per document at draft, frozen at approval); D-314, D-317 (per-company per-flow mode policy).
- **Evidence:** VERIFIED(docs/DECISIONS.md D-052, D-314).
- **Options:** n/a (answered).
- **Answer:** APPROVED.
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: M-3.13 · Responsible: Lead. Binding conditions: n/a Evidence to close: n/a
- **References:** SRS 7.2-7.4.
- **Dependencies:** none.

### Q-CDF-006 Slice 5k guard replacement: exact body authorization
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.13 S4d3-5k (OR-11).
- **Question:** Authorize the exact replacement of guard `f_8b49ace7` for slice 5k when the reviewed bytes are presented.
- **Why:** OQ-A answered A (no advance authorization); the slice cannot merge without the exact authorization.
- **Decisions:** D-471 (OQ-A); D-529 ODP-10 (Q1-Q4 A: built and reviewed but not merged until exact authorization).
- **Evidence:** VERIFIED(docs/DECISIONS.md D-529); VERIFIED(docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md OR-11).
- **Options:** authorize the hash / request changes.
- **Answer:** PROPOSED: authorize after independent review of the generated file and the full PostgreSQL run.
- **ChatGPT review:** CONDITIONAL — Recommend the existing proposed answer: authorize after independent review of the generated file and the full PostgreSQL run.. Preserve all exact-head, independent-review, legal/professional and activation prerequisites; no authorization or evidence is asserted.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: M-3.13 5k · Responsible: PO (AUTH). Binding conditions: AUTH exact bytes after independent review + full PG run Evidence to close: exact-hash authorization
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- **References:** docs/MIGRATION-GUARD.md.
- **Dependencies:** Q-TAX-006 (second replacement for tax).

### Q-CDF-007 Production registration of sales and purchase document types
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.16 Q-S11 (quotation, sales order), 3.15 remaining types, LW-M13 M-D/M-F endpoints (unwired by pin).
- **Question:** Instruct the registration of `quotation` and `sales_order` (role 0, no effect) and, later, of effect-carrying types, each in one reviewed PR that updates the production-gate pins deliberately.
- **Why:** Registration is activation (D-618); the gate is built (Q-S11, Q-S13) but production registers only `purchase_order`.
- **Decisions:** D-049; D-618; D-530 ODP-16 (Q-S1..Q-S10 defaults A).
- **Evidence:** VERIFIED(docs/PHASE-3.16.md Q-S11 "owner-gated with the activation"); VERIFIED(docs/PROGRESS-AUDIT-2026-12-14.md 7.1 "production registers only purchase_order").
- **Options:** A register role-0 sales types now (no stock or ledger effect) and effect types per Q-ACC-001; B register nothing until posting opens.
- **Answer:** PROPOSED: A (role-0 types carry no financial effect, so they can become usable before D-214 opens; needs the presets of Q-ADM-001).
- **ChatGPT review:** CONDITIONAL — Recommend the existing proposed answer: A (role-0 types carry no financial effect, so they can become usable before D-214 opens; needs the presets of Q-ADM-001).. Preserve all exact-head, independent-review, legal/professional and activation prerequisites; no authorization or evidence is asserted.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: M-3.16 · Responsible: PO + Lead. Binding conditions: registration is activation: one reviewed PR, deliberate pin update; effect types follow Q-ACC-001; presets Q-ADM-001 Evidence to close: instruction + exact-head evidence
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- **References:** SRS 7.1.
- **Dependencies:** Q-ACC-001, Q-ADM-001.

### Q-CDF-008 S4d-8 activation criteria R3 to R7
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** activation · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.13 S4d-8; audit CP-2 milestone 3.
- **Question:** Which measurable criteria (recovery path tested, rounding reachability, Pending close-blockers, permission separation) must hold before commercial accounting effects are registered?
- **Why:** Effects stay unregistered until S4d-8; the criteria document is a lead deliverable, then an activation instruction (Q-ACC-001).
- **Decisions:** D-548 (safe Pending recovery, prevent close); D-528 ODP-08 ("activation (S4d-8) only after the recovery gates pass").
- **Evidence:** VERIFIED(docs/PHASE-3.13-S4D-8-RECOVERY-DESIGN.md exists; content not re-read: UNVERIFIED which criteria are final).
- **Options:** lead-defined list.
- **Answer:** PROPOSED: the lead (Opus review) writes the criteria; no owner decision unless a criterion changes accounting policy.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: the lead (Opus review) writes the criteria; no owner decision unless a criterion changes accounting policy.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: activation · Needed at: M-3.13 S4d-8 · Responsible: Lead (Opus). Binding conditions: no policy change without owner Evidence to close: criteria doc
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later activation gate stays tracked separately.
- **References:** docs/PHASE-3.13-S4D8-R1-PLAN.md.
- **Dependencies:** Q-ACC-001, Q-ACC-015, Q-ACC-020.

### Q-CDF-009 Short close of orders (SHORT-CLOSE-READINGS)
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** activation · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.13 short close; 3.15 purchase order, 3.16 sales order.
- **Question:** Which readings of D-201 (tolerance and short close) are applied when a closable product type is registered?
- **Why:** The register row remains flagged; short close of `sales_order` stays inert until applied.
- **Decisions:** D-201; D-267 (implementation readings).
- **Evidence:** VERIFIED(docs/INTEGRATION-STATUS.md row SHORT-CLOSE-READINGS "only the registration of a closable product ... is blocked"); VERIFIED(docs/DECISIONS.md D-267).
- **Options:** apply D-267 readings at registration / revisit.
- **Answer:** PROPOSED: apply D-267 as recorded, pinned by `ShortCloseProductionGateTests`, in the registration PR of Q-CDF-007.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: apply D-267 as recorded, pinned by `ShortCloseProductionGateTests`, in the registration PR of Q-CDF-007.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: activation · Needed at: M-3.16 · Responsible: Lead. Binding conditions: applied in registration PR Evidence to close: tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later activation gate stays tracked separately.
- **References:** SRS 7.2.
- **Dependencies:** Q-CDF-007.

### Q-CDF-010 Recurring documents: may runs auto-approve or auto-post
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-OPS]
- **Phase/task:** 3.21 (N-321-1, AR-34); recurring template migration (DP-17).
- **Question:** SRS 12.2 makes drafts the default and allows conditional automatic approval/posting. Does Release 1 offer the automatic option (with which conditions), or drafts only?
- **Why:** The template migration cannot be drafted until this is answered (DP-02/DP-17); retry answers 501 today.
- **Decisions:** SRS 12.2-12.3, 21.7; D-024; D-212 (automation never bypasses approvals).
- **Evidence:** VERIFIED(docs/owner-requests/LW-M12-OWNER-REQUESTS.md N-321-1/2, AR-34); VERIFIED(docs/api-contracts/recurring-documents.md retry `501 recurring_retry_not_available`).
- **Options:** A drafts only in Release 1; B auto-submit into the normal approval policy (never auto-approve); C auto-approve and post when the policy has no approver requirement and the period is open.
- **Answer:** PROPOSED: B (meets "automatic" without bypassing approvals, satisfies 21.7); C conflicts with D-212 for vouchers.
- **ChatGPT review:** RECOMMEND — Recommend B: drafts default; optional submission to ordinary approval, never automatic bypass of required independent approval or posting gates. Idempotent runs and failure alerts.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: M-3.21 · Responsible: PO (scope note) + Lead. Binding conditions: R-2 recorded by the owner before any 3.21 posting design is frozen; drafts default; optional submission into ordinary approval; never bypass required independent approval or posting gates; automatic approval/posting only per R-2 option (i); idempotent runs; failure alerts (a run failing the approval, separation-of-duties or period rules fails and keeps the reason, SRS 21.7) Evidence to close: tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- **Owner decision (2026-12-14):** D4: Approve option (i) with submit-into-approval as default; automatic posting only for eligible document types where approved policy, permissions, segregation of duties and open-period requirements permit; D-212 and mandatory independent approval rules remain binding. (recorded once in D-634 and `OWNER-DECISIONS-OUTSTANDING.md`; nothing here authorizes exact SQL, activation, spending or sign-off.)
- **References:** SRS 12.2, 21.7.
- **Dependencies:** Q-CDF-011, Q-CDF-012.

### Q-CDF-011 Recurring documents: catch-up window and stale-claim policy
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-OPS]
- **Phase/task:** 3.21 engine (N-321-2, N-321-3).
- **Question:** Default catch-up window (back-fill of missed cycles) and stale-claim expiry and retry bound.
- **Why:** Engine policies chosen by Local without a decision row.
- **Decisions:** SRS 12.3 (idempotent, pause, failure alerts); D-048.
- **Evidence:** VERIFIED(docs/evidence/lw-m3/NEEDS.md N-321-2 default 0 days, N-321-3 claim expiry 30 min).
- **Options:** keep / change values.
- **Answer:** PROPOSED: catch-up 0 days default, company-configurable up to 31 days; stale claim 30 min then `claim_expired` with bounded retry; idempotency key mandatory in the document factory. Record as a D-048 decision.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: catch-up 0 days default, company-configurable up to 31 days; stale claim 30 min then `claim_expired` with bounded retry; idempotency key mandatory in the document factory. Record as a D-048 decision.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: M-3.21 · Responsible: Lead. Binding conditions: idempotency key mandatory; bounded retry Evidence to close: D-048 record
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** SRS 12.3.
- **Dependencies:** Q-CDF-010.

### Q-CDF-012 Recurring documents: where the scheduler runs
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-OPS]
- **Phase/task:** 3.21 scheduler wiring (hosted service).
- **Question:** In-process hosted service of the API, a separate Windows service/systemd unit, or the OS scheduler (as backups use)?
- **Why:** The run engine and ledger exist; nothing triggers them.
- **Decisions:** D-069 (backups scheduled by the operator's OS scheduler).
- **Evidence:** VERIFIED(docs/PROGRESS-AUDIT-2026-12-14.md 5.2 row 3.21 "scheduler wiring (hosted service)").
- **Options:** A in-process hosted service with a database lease (single active instance); B OS scheduler calling an admin command.
- **Answer:** PROPOSED: A (works identically on Windows and Linux; the lease prevents double runs).
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: A (works identically on Windows and Linux; the lease prevents double runs).. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: M-3.21 · Responsible: Lead. Binding conditions: DB lease prevents double runs Evidence to close: tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** SRS 12.3.
- **Dependencies:** Q-LNX-001.

### Q-CDF-013 Recurring document failure and approval alerts
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-OPS]
- **Phase/task:** 3.21 with Notification Center (3.13-NC).
- **Question:** SRS 12.3 requires failure and approval alerts. Are they delivered through the Notification Center inbox as an alert source?
- **Why:** NC is the only approved alert channel; external channels are deferred.
- **Decisions:** D-576; D-616 (in-app, 60-second polling).
- **Evidence:** VERIFIED(docs/DECISIONS.md D-576, D-616).
- **Options:** NC alert source / separate list.
- **Answer:** PROPOSED: a `recurring_run_failed` alert source in the NC inbox, like `cheque_due` (NC S7).
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: a `recurring_run_failed` alert source in the NC inbox, like `cheque_due` (NC S7).. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: M-3.21 · Responsible: Lead. Binding conditions: in-app only Evidence to close: tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** docs/PHASE-NOTIFICATION-CENTER.md.
- **Dependencies:** Q-CDF-010.

### Q-CDF-014 Recurring template persistence migration
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-OPS] · **DP:** DP-17
- **Phase/task:** 3.21 (company migration candidate 0078 in the DP-14 allocation proposal).
- **Question:** Authorize the exact SQL of `recurring_template`, `skipped` status and `paused_at/by` once drafted.
- **Why:** Pause and skip are not persisted today.
- **Decisions:** D-528 ODP-01 (Class B individual authorization).
- **Evidence:** VERIFIED(docs/owner-requests/LW-M12-OWNER-REQUESTS.md section 1).
- **Options:** authorize / change.
- **Answer:** PROPOSED: draft after Q-CDF-010; authorize exact bytes after independent review.
- **ChatGPT review:** CONDITIONAL — Recommend the existing proposed answer: draft after Q-CDF-010; authorize exact bytes after independent review.. Preserve all exact-head, independent-review, legal/professional and activation prerequisites; no authorization or evidence is asserted.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: M-3.21 · Responsible: PO (AUTH). Binding conditions: AUTH exact bytes; draft after Q-CDF-010; number per Q-ADM-010 Evidence to close: exact-hash authorization
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- **References:** docs/MIGRATION-AUTHORIZATION-INDEX-2026-12-11.md.
- **Dependencies:** Q-CDF-010, Q-ADM-010 (migration numbering).

### Q-CDF-015 Notification Center external channels
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-OPS]
- **Phase/task:** 3.13-NC.
- **Question:** Email, SMS, WhatsApp or chat in Release 1?
- **Why:** Scope.
- **Decisions:** SRS 4.6; D-576; D-616.
- **Evidence:** VERIFIED(docs/SRS.md 4.6; docs/DECISIONS.md D-616).
- **Options:** n/a (answered).
- **Answer:** APPROVED: in-app only, 60-second polling, watermark viewed state, no new escalation rules; external channels deferred.
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: M-3.13 NC · Responsible: Lead. Binding conditions: n/a Evidence to close: n/a
- **References:** D-102 (SMTP for security notifications is a separate 4.1 channel).
- **Dependencies:** none.

### Q-CDF-016 Approval policies for single-user and two-user companies
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.2C policy engine; Trial (two users).
- **Question:** May a sole user approve their own documents when SoD policies apply?
- **Why:** Trial allows two users; small companies may have one.
- **Decisions:** P12 of 2026-12-11 (no single-user self-approval bypass); D-553; D-578 (two-person migration profile).
- **Evidence:** VERIFIED(docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md P12).
- **Options:** n/a (answered).
- **Answer:** APPROVED: no bypass; independent attestor and approver.
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: M-3.2C · Responsible: Lead. Binding conditions: no single-user bypass Evidence to close: n/a
- **References:** SRS 4.3.
- **Dependencies:** Q-ADM-003.

### Q-CDF-017 Zero-valued receipt lines and independent gifts
- **Status:** APPROVED · **Class:** ACCT-RESEARCH · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.13 S3e.
- **Question:** May a receipt line carry zero value?
- **Why:** The register still lists S3E-ZERO-AMOUNT-2026-12-04 as open.
- **Decisions:** D-608 (E-8 = A answers the register row S3E-ZERO-AMOUNT-2026-12-04, D-422).
- **Evidence:** VERIFIED(docs/DECISIONS.md D-608 "Answers register row S3E-ZERO-AMOUNT-2026-12-04"); VERIFIED(`hasm-query owner-open` still lists the row as open).
- **Options:** n/a (answered).
- **Answer:** APPROVED: refused in Release 1 pending evidence; same-purchase bonus handling preserved. FINDING: the register row should be closed (tracker housekeeping, no owner question).
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: M-3.13 S3e · Responsible: Lead. Binding conditions: refused pending evidence; register row housekeeping Evidence to close: row closed
- **References:** OR-18, R-08.
- **Dependencies:** Q-PUR-010.

### Q-CDF-018 Document flow view: 404 versus 403 for uncovered branches
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** activation · **Batch:** BATCH-1 [WS-RPT]
- **Phase/task:** LW-M14 M-I document flow (V-84).
- **Question:** Should the document-flow read answer 404 (hide existence) or 403 like `CommercialDocumentManagementService.GetAsync` for a branch the caller does not cover?
- **Why:** Inconsistent existence disclosure between two reads of the same document.
- **Decisions:** SRS 19.4 (no cross-scope visibility).
- **Evidence:** VERIFIED(docs/VERIFICATION-BACKLOG.md V-84).
- **Options:** 404 everywhere / 403 everywhere.
- **Answer:** PROPOSED: 404 for both reads (does not reveal existence); align `GetAsync` when wiring.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: 404 for both reads (does not reveal existence); align `GetAsync` when wiring.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: activation · Needed at: M-LW-M14 · Responsible: Lead. Binding conditions: align GetAsync when wiring Evidence to close: tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later activation gate stays tracked separately.
- **References:** none.
- **Dependencies:** Q-RPT-003.
## SAL: sales

### Q-SAL-001 Phase 3.16 defaults Q-S1 to Q-S10
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** both [WS-POST]
- **Phase/task:** 3.16 S2-B6.
- **Question:** Quotation lifecycle (Q-S1), revenue shapes (Q-S2), cash/mixed (Q-S3), overrides (Q-S4), credit hook (Q-S5), representatives (Q-S6), invoice-level discount (Q-S7), return settlement (Q-S8), tracked items (Q-S9), retrospective discounts (Q-S10).
- **Why:** Defaults of every 3.16 slice.
- **Decisions:** D-530 ODP-16 = A (Q-S2 governed by ODP-02, Q-S3 dependent on D-214).
- **Evidence:** VERIFIED(docs/DECISIONS.md D-530); VERIFIED(docs/PHASE-3.16.md table Q-S1..Q-S10).
- **Options:** n/a (answered).
- **Answer:** APPROVED: the "A" defaults of docs/PHASE-3.16.md section 8 (no quotation expiry or re-pricing, direct invoice and symmetric delivery pair first, cash/mixed refused until D-214 and the linkage exist, overrides refused by default, credit hook inert, representative reference only, invoice-level adjustments refused, returns credit the control account, tracked items refused, no retrospective discounts). Residual items are separate questions below.
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: M-3.16 · Responsible: Lead. Binding conditions: Q-S3 depends on D-214; Q-S9 refusal is re-examined only through Q-SAL-004 Evidence to close: n/a
- **References:** SRS 7, 8.
- **Dependencies:** Q-SAL-002, Q-SAL-003, Q-SAL-004.

### Q-SAL-002 Cash and mixed sales: how the cash part produces a receipt
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.16 B6; 3.14 vouchers; 3.17 allocation.
- **Question:** When a sale is cash or mixed, is a receipt voucher created automatically at sale approval, or does the cashier issue a separate voucher that is then allocated?
- **Why:** Q-S3 default only refuses until "the owner defines the voucher linkage"; SRS 7.1 requires cash/credit/mixed.
- **Decisions:** SRS 7.1; D-211 Q3 (no invented receivable/advance posting); D-212 (independent approval of vouchers, automation never bypasses); D-530 (Q-S3 depends on D-214).
- **Evidence:** VERIFIED(docs/PHASE-3.16.md Q-S3 row and B6 row `payment_mode_not_supported`).
- **Options:** A separate approved receipt voucher (normal 3.14 path) plus an automatic allocation proposal to the invoice; B voucher drafted automatically from the sale and submitted into its own approval; C one combined document posting revenue and cash.
- **Answer:** PROPOSED: B (one cashier action, voucher keeps its independent approval, no double effect); C violates the separation of the voucher approval.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: B (one cashier action, voucher keeps its independent approval, no double effect); C violates the separation of the voucher approval.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: M-3.16 B6, M-PA · Responsible: PO (activation) + Lead. Binding conditions: voucher keeps its own independent approval (no combined document, option C refused); no invented receivable/advance; cash/mixed stay refused until D-214 opens Evidence to close: design + tests incl. no double effect
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** SRS 10.2, 19.2.
- **Dependencies:** Q-ACC-001, Q-AR-002.

### Q-SAL-003 Credit-limit enforcement mode and exposure base for Release 1
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.16 S4 seam, 3.17 R4/B6 (`CreditLimitEvaluator` WarnOnly).
- **Question:** The interim default is record-and-warn (Q-R6 under ODP-17 "interim scope only"). What is the Release 1 behaviour when a sale exceeds the limit, and what is the exposure base (open receivables, approved uninvoiced orders, post-dated cheques in portfolio, unapproved drafts)?
- **Why:** SRS 7.1 and 10.1 list credit limits; OD-14 names "credit limit exceeded" as an approval risk class; warn-only may not meet the requirement.
- **Decisions:** D-530 ODP-17 (interim); OD-14.
- **Evidence:** VERIFIED(docs/PHASE-3.17.md R4 "policy enum WarnOnly default, Refuse named but selected by nothing"; Q-R6 row).
- **Options:** A per-company setting warn / require approval / block, default "require approval" through the policy engine; B warn only; C block only. Base: open receivables plus approved uninvoiced orders plus incoming cheques not yet collected, in base currency.
- **Answer:** PROPOSED: A with default "require approval"; exposure base as listed; mixed-currency exposures converted at the latest rate for the check only (Indeterminate today, see Q-AR-009).
- **ChatGPT review:** RECOMMEND — Recommend configurable warn/approve/block, default require approval. Define exposure without double counting the same receivable, order, invoice or uncollected cheque; normalize at an effective documented rate for control only. Missing rate = indeterminate and no automatic pass. Test partial collections and conversions.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: activation · Needed at: M-3.17 · Responsible: Lead. Binding conditions: exposure base without double counting; control-only conversion at a documented rate; missing rate = indeterminate, never a silent pass; IFRS 9 ECL / IAS 32 gaps stay retained Evidence to close: tests: partial collection, conversions
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later activation gate stays tracked separately.
- **References:** SRS 7.1, 10.1; OD-14.
- **Dependencies:** Q-AR-009, Q-CASH-009.

### Q-SAL-004 Sales of lot-, serial- or expiry-tracked items
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-INV]
- **Phase/task:** 3.16 Q-S9; 3.8C S6 (returns of tracked goods).
- **Question:** Q-S9 default refuses tracked items in sales. SRS 9.1 requires lots, serials and expiry. When do sales (and deliveries) of tracked items become possible in Release 1?
- **Why:** If the refusal stays, a company that turns tracking on cannot sell those items: an SRS gap.
- **Decisions:** D-530 (Q-S9 default refuse); D-219; D-256 (CQ-3 no expired dispatch); OQ-5 (3.8C).
- **Evidence:** VERIFIED(docs/PHASE-3.16.md Q-S9 row; `Costing/InventoryCostingService.cs:168,:180` `tracked_item_not_supported_yet` cited there).
- **Options:** A enable in a dedicated slice after 3.16 B2/B3 and 3.8C S6, with lot/serial naming at delivery (D-490 style explicit naming); B keep refused in Release 1 and document the gap.
- **Answer:** PROPOSED: A (SRS 9.1 is mandatory); the owner is asked because it reverses an accepted default.
- **ChatGPT review:** RECOMMEND — Recommend A and explicitly supersede the interim refusal only after owner approves the scope change: Release 1 must support tracked sales, deliveries and returns with explicit valid lot/serial allocation, expiry checks, quantity and traceability. Keep unavailable until tested. No change to costing policy by implication.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: M-3.16 + 3.8C S2d/S2f · Responsible: PO (scope) + Lead. Binding conditions: explicit owner supersession of the Q-S9 default (not by implication; D-530 explicitly declined option B); explicit valid lot/serial naming (CQ-7, server never picks); expired dispatch refused (CQ-4/5); D-256 CQ-10/11: goods whose required treatment the model cannot represent are identified as unsupported (answers the AR-04 cost-formula-versus-lot-identity concern); D-488 quantity-only acknowledgement stays the activation prerequisite; the reserved-stock part of Q-S9 and the tracked-item refusal in reservations (Q-R3, Q-INV-005) are NOT changed by R-1; no costing-policy change; tracked posting stays behind the per-company gate and unavailable until tested Evidence to close: owner record; new task (Part 5); PG facts
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- **Owner decision (2026-12-14):** D3: Approved: tracked-item sales, deliveries and returns are in Release 1; the previous refusal is an interim restriction not a permanent exclusion; preserve explicit lot/serial allocation, expiry protection, traceability, quantity and costing requirements; activation remains subject to existing gates. (recorded once in D-634 and `OWNER-DECISIONS-OUTSTANDING.md`; nothing here authorizes exact SQL, activation, spending or sign-off.)
- **Owner final (2026-12-15, D-640):** the owner confirms explicitly that D3 SUPERSEDES the previous Q-S9 exclusion of tracked-item sales, deliveries and returns: they ARE part of Release 1; the D-530 refusal is an INTERIM safeguard only until the implementation and validation are complete; lot/serial allocation, expiry protection, quantity integrity, traceability, costing, independent financial approval and all activation gates are preserved; implementation is unlocked when the technical prerequisites (including T-SAL-001) exist; NOT production activation. The R-1 supersession flagged in the Reconciled line (and in the T-SAL-004 / LW-M22 M-G rows) now EXISTS; the remaining Reconciled binding conditions stay.
- **Record (lead's application of the decision; not owner wording):** T-SAL-004 is now owner-approved scope; activation stays gated (the D-530 refusal remains in force until the tracked-sales slice passes its gates and per-company activation).
- **References:** SRS 9.1; D-219.
- **Dependencies:** Q-INV-003, Q-INV-001.

### Q-SAL-005 Service lines: revenue without cost of goods sold
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.16 B2; ODP-13 ("services, non-stocked lines and returns remain not computed until properly designed").
- **Question:** How do non-stocked service lines post: revenue only, no COGS, no stock effect?
- **Why:** ODP-13 leaves the cost snapshot of services undesigned; sales invoices commonly mix goods and services.
- **Decisions:** D-528 ODP-13.
- **Evidence:** VERIFIED(docs/DECISIONS.md D-528 ODP-13).
- **Options:** A revenue only, cost snapshot "not applicable" (not zero), margin check skipped for services; B refuse service lines.
- **Answer:** PROPOSED: A (no inventory exists to measure; matches OD-5 "not applicable, never zero").
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: A (no inventory exists to measure; matches OD-5 "not applicable, never zero").. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: M-3.16 · Responsible: Lead. Binding conditions: cost "not applicable", never zero Evidence to close: tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** IAS 2 scope (services are not inventory unless held for sale; not re-read).
- **Dependencies:** Q-SAL-006.

### Q-SAL-006 Margin monitoring for services and returns
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.13 S5b margin (ODP-12, ODP-13).
- **Question:** Does the below-minimum-margin approval apply to service lines (no cost) and to returns?
- **Why:** ODP-12 requires independent approval below minimum margin; services have no cost snapshot.
- **Decisions:** D-528 ODP-12 = A, ODP-13 = A.
- **Evidence:** VERIFIED(docs/DECISIONS.md D-528).
- **Options:** A margin check only on stocked goods lines; B include services with a configured standard cost.
- **Answer:** PROPOSED: A (no invented cost).
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: A (no invented cost).. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: M-3.16 · Responsible: Lead. Binding conditions: no invented cost Evidence to close: tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** SRS 8.3.
- **Dependencies:** Q-SAL-005.

### Q-SAL-007 Returns without an original document
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.16 B4.
- **Question:** May a sales return be posted without referencing the original invoice/delivery?
- **Why:** Retail practice sometimes returns without a receipt.
- **Decisions:** D-203 (original document required, remaining returnable quantity, original snapshots, refuse when cost not provable).
- **Evidence:** VERIFIED(docs/DECISIONS.md D-203).
- **Options:** n/a (answered).
- **Answer:** APPROVED: no; refuse.
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: M-3.16 B4 · Responsible: Lead. Binding conditions: refuse when cost not provable Evidence to close: n/a
- **References:** AR-24.
- **Dependencies:** Q-ACC-014.

### Q-SAL-008 Return settlement: credit, refund liability or cash refund
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.16 B4, 3.17.
- **Question:** What does a return do to the customer balance?
- **Why:** Q-S8.
- **Decisions:** D-530 (Q-S8 default A).
- **Evidence:** VERIFIED(docs/PHASE-3.16.md Q-S8 row).
- **Options:** n/a (answered).
- **Answer:** APPROVED: credit the customer control account; a refund or cash payout is a separate 3.17 action.
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: M-3.16 · Responsible: Lead. Binding conditions: refund/cash payout separate 3.17 action Evidence to close: n/a
- **References:** AR-24.
- **Dependencies:** Q-ACC-014.

### Q-SAL-009 Payment terms and due dates sealed at approval (P-TERMS)
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.16 Q-S14, P-TERMS slice; 3.17 R1 (0069).
- **Question:** Are payment mode, term days and due date read live from the customer role or sealed into the document?
- **Why:** Ageing needs a stable due date.
- **Decisions:** Q-R11/Q-R1 of 2026-12-11 ("Due-date sealing at approval").
- **Evidence:** VERIFIED(docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md row Q-R11/Q-R1); VERIFIED(docs/PHASE-3.16.md Q-S14 "sealing them into the document (P-TERMS) is a later slice").
- **Options:** n/a (answered).
- **Answer:** APPROVED: sealed at approval. P-TERMS implementation is still open (TECH).
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: implementation · Needed at: M-3.16 · Responsible: Lead. Binding conditions: P-TERMS implementation still open Evidence to close: implementation + tests
- **References:** SRS 10.1.
- **Dependencies:** Q-AR-008.

## PUR: purchasing

### Q-PUR-001 Partial supplier invoice whose net differs from the proportional receipt share (Q-CP4a-1)
- **Status:** OPEN · **Class:** ACCT-RESEARCH · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST] · **DP:** DP-06
- **Phase/task:** 3.15 S6-S8; V-47; audit B-07.
- **Question:** What is posted when a partial supplier invoice differs from its proportional receipt valuation: a variance account, an inventory valuation adjustment, or refusal?
- **Why:** E-7 forbids write-off and wants a policy, but states no posting rule; S6 cannot be completed.
- **Decisions:** D-607 (E-7 partial-invoice policy wanted, no write-off, fail closed until E-6 and E-2 verified); D-313 Q-P3 A (variance and revaluation as future enhancement FE-1).
- **Evidence:** VERIFIED(docs/PHASE-3.15-CP4A-S6-REV6-AND-OWNER-REQUESTS.md on main, section 7 item 1; interim refusal `value_differs_from_receipt_valuation`).
- **Options:** A post the difference to inventory while the goods are on hand and to COGS/price variance for consumed quantity (IAS 2 cost of purchase); B a purchase price variance account always; C keep refusing (users correct the receipt first).
- **Answer:** OPEN (no recommendation in the sources; C is the safe interim and stays). Specialist question for RP-03.
- **ChatGPT review:** OPEN — Recommend C as Release 1 interim, consistent with D-313/D-607: refuse unexplained difference and use approved receipt correction path. Do not silently write off. Option A is a legitimate future design candidate where an actual purchase-cost adjustment is appropriate; IAS 2 cost principle alone does not settle local accounting/tax timing. Source https://www.ifrs.org/issued-standards/list-of-standards/ias-2-inventories/ . Specialist and Opus review required before enabling a variance path; test on-hand/consumed split and GRNI tie-out.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: implementation · Needed at: M-3.15 S7+ · Responsible: Spec + PO. Binding conditions: interim C (refuse; code constant `value_differs_from_receipt_valuation` in `Purchasing/SupplierInvoiceClearing.cs:8`, D-313 names it `invoice_value_differs_from_receipt`) stays; no write-off of unexplained difference; variance path only after Spec + Opus review Evidence to close: specialist ruling RP-03; Opus review; GRNI tie-out tests
- **Final resolution (PO 2026-12-14/15, D-637):** Purchase-price differences accounted by their effect on remaining inventory and on sold quantities under the approved costing rules; compositions not supported by those rules fail closed pending accounting verification. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- **References:** IAS 2.10-11 (EVIDENCE READ); D-258 LQ-12 (late costs).
- **Dependencies:** Q-ACC-017, Q-PUR-008, Q-TAX-004.

### Q-PUR-002 Receipt recognition date fact and link (Q-CP4a-2, E-5)
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST] · **DP:** DP-06
- **Phase/task:** 3.15 S6 clearing date rule.
- **Question:** Which fact gives the receipt recognition journal's effective date and links it to a receipt line: the journal entry date, or a sealed link row?
- **Why:** No sealed receipt-line to recognition link exists; interim refusal `receipt_recognition_unknown`.
- **Decisions:** D-605 (E-5: no clearing journal before the receipt's effective date/period).
- **Evidence:** VERIFIED(docs/PHASE-3.15-CP4A-S6-REV6-AND-OWNER-REQUESTS.md section 7 item 2).
- **Options:** A sealed link row written at receipt posting; B derive from the journal entry date.
- **Answer:** PROPOSED: A (explicit lineage, no inference); UNVERIFIED as owner preference.
- **ChatGPT review:** RECOMMEND — Recommend A, explicit sealed recognition fact/link. Lead may resolve implementation under D-048 if no accounting policy changes; exact migration authorization remains separate.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: M-3.15 S6 · Responsible: Lead. Binding conditions: sealed link row; exact migration AUTH separate Evidence to close: design in S6 rev 6
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** D-605.
- **Dependencies:** Q-PUR-007.

### Q-PUR-003 Who posts the uninvoiced-return journal (Q-CP4a-3, S8-2, V-43)
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST] · **DP:** DP-06
- **Phase/task:** 3.15 S8 returns (kind 2 rows).
- **Question:** Does the purchasing service or the stock engine post the journal of a return of goods not yet invoiced, with which source key, and what evidence proves an ambiguous lineage?
- **Why:** Kind 2 rows are refused until decided.
- **Decisions:** D-601 (E-1: explicit original transaction lineage, ambiguous allocations fail closed).
- **Evidence:** VERIFIED(docs/PHASE-3.15-CP4A-S6-REV6-AND-OWNER-REQUESTS.md section 7 item 3); VERIFIED(docs/VERIFICATION-BACKLOG.md V-43).
- **Options:** A the purchase-return document is the business event (event key = its posting occurrence); the stock engine posts the stock leg and the GRNI reversal in the same transaction, bound like kind 1; B a separate purchasing journal.
- **Answer:** PROPOSED: A (one event, one transaction, SRS 19.2); ambiguous lineage stays refused. Lead may reclassify as TECH (Opus) rather than an owner question.
- **ChatGPT review:** RECOMMEND — Recommend A: one return posting event and atomic stock/GRNI journal, with exact original lineage; refuse ambiguity. Opus review and concurrent/idempotency tests required; not a new owner preference question if within existing policy.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: M-3.15 S8 · Responsible: Lead (Opus). Binding conditions: one event, one transaction (SRS 19.2); explicit original lineage; ambiguity fails closed; Opus review; idempotency/concurrency tests Evidence to close: review record, tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** SRS 19.2.
- **Dependencies:** Q-PUR-007.

### Q-PUR-004 GRNI reconciliation: net debit equality (Q-CP4a-4, R6-2)
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST] · **DP:** DP-06
- **Phase/task:** 3.15 S6 (E-3).
- **Question:** Accept NET debit equality on the declared GRNI account as the E-3 component reconciliation (instead of debit-side equality)?
- **Why:** Design choice of revision 6; review requested.
- **Decisions:** D-603 (E-3 exact reconciliation of GRNI-related components).
- **Evidence:** VERIFIED(docs/PHASE-3.15-CP4A-S6-REV6-AND-OWNER-REQUESTS.md section 7 item 4).
- **Options:** net debit / debit side.
- **Answer:** PROPOSED: accept net debit equality.
- **ChatGPT review:** RECOMMEND — Recommend net debit equality plus verification of declared source components and account identity; netting must not conceal offsetting erroneous entries. Independent accounting review; technical disposition if unchanged policy.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: M-3.15 S6 rev 6 · Responsible: Lead (Opus). Binding conditions: net debit equality is accepted only together with verification of declared source components and account identity; netting must not conceal offsetting errors; independent accounting review Evidence to close: review record, adversarial tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- **References:** D-603.
- **Dependencies:** Q-PUR-007.

### Q-PUR-005 Late landed cost after goods are sold (Q-CP4a-5, V-45)
- **Status:** APPROVED · **Class:** ACCT-RESEARCH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST] · **DP:** DP-06
- **Phase/task:** 3.15 S9/S10 landed cost.
- **Question:** What happens to a freight or duty charge that arrives after part of the goods was sold?
- **Why:** Interim `late_charge_not_supported`.
- **Decisions:** D-218 (OD-2); D-258 LQ-8 (late capitalization needs a separately reviewed amendment of the revaluation mechanism, not enabled early; never silently expensed while claiming complete costs).
- **Evidence:** VERIFIED(docs/ROADMAP.md 3.15 notes quoting D-258); VERIFIED(docs/PHASE-3.15-CP4A-S6-REV6-AND-OWNER-REQUESTS.md item 5).
- **Options:** n/a for Release 1 direction.
- **Answer:** APPROVED: stays refused until the reviewed amendment exists. FINDING: DP-06 item 5 re-asks a question D-258 already answered; only the amendment design (TECH, Opus) is open.
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: implementation · Needed at: M-3.15 · Responsible: Lead (Opus). Binding conditions: refused until reviewed amendment of the revaluation mechanism; never silently expensed Evidence to close: amendment design
- **References:** IAS 2.10-11; docs/PHASE-3.15-LANDED-COST-CONTRACT.md.
- **Dependencies:** Q-INV-008.

### Q-PUR-006 Switch receipt-share arithmetic to the exact derivation (Q-CP4a-7)
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST] · **DP:** DP-06
- **Phase/task:** 3.15 S6.
- **Question:** Use `ExactReceiptValuationDerivation` (equals the SQL on every vector) for share arithmetic?
- **Why:** Parity between C# and SQL.
- **Decisions:** D-048.
- **Evidence:** VERIFIED(docs/PHASE-3.15-CP4A-S6-REV6-AND-OWNER-REQUESTS.md item 7).
- **Options:** yes / no.
- **Answer:** PROPOSED: yes (technical parity, no policy).
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: yes (technical parity, no policy).. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: M-3.15 S6 · Responsible: Lead. Binding conditions: parity test on every vector Evidence to close: parity tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** none.
- **Dependencies:** Q-PUR-007.

### Q-PUR-007 S6 revision 6 design and register SQL authorization
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST] · **DP:** DP-15
- **Phase/task:** 3.15 S6 persistence, S12.
- **Question:** Approve the DESIGN of the revision 6 draft (sha256 `861463f4...abf`, logical names) now, then the exact generated SQL later.
- **Why:** No S6 persistence without it; superseded hashes must never be authorized.
- **Decisions:** D-609 (new revision with its exact hash, no approval of `ca307d18...00fa`); D-528 ODP-01 B.
- **Evidence:** VERIFIED(docs/owner-requests DP-15 text ; docs/PHASE-3.15-CP4A-S6-REV6-AND-OWNER-REQUESTS.md section 2).
- **Options:** design approval now / wait.
- **Answer:** PROPOSED: design approval now with the DP-15 template; exact SQL after generator, delta review and a real cluster run (77 cases, 9 mutants, C31..C40).
- **ChatGPT review:** CONDITIONAL — Recommend the existing proposed answer: design approval now with the DP-15 template; exact SQL after generator, delta review and a real cluster run (77 cases, 9 mutants, C31..C40).. Preserve all exact-head, independent-review, legal/professional and activation prerequisites; no authorization or evidence is asserted.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: M-3.15 S6 · Responsible: PO (AUTH) + Lead. Binding conditions: design approval only; exact SQL needs separate AUTH after generator, delta review and real-cluster run; migration number per Q-ADM-010 Evidence to close: exact-hash authorization
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- **References:** docs/PHASE-3.15-S6-MIGRATION-AUTHORIZATION-PACKAGE.md.
- **Dependencies:** Q-PUR-001..Q-PUR-004, Q-ADM-010.

### Q-PUR-008 Expected tax on supplier invoices and recoverable split (Q-CP4a-6, E-2, V-44)
- **Status:** OPEN · **Class:** LEGAL-REG-RESEARCH · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-POST] · **DP:** DP-06
- **Phase/task:** 3.15 S6-S8, 3.13 S4d-7.
- **Question:** What is the authoritative tax source for a supplier invoice (sealed order tax, receipt tax, or invoice tax), with effective-dated rules, tax point, rounding, and recoverable versus non-recoverable split?
- **Why:** Everything taxed is refused today (D-602); no Syrian indirect-tax text has been read.
- **Decisions:** D-602 (direction approved, no SQL re-derivation until source and rule exist); OR-19; V-18.
- **Evidence:** VERIFIED(docs/DECISIONS.md D-602; docs/VERIFICATION-BACKLOG.md V-44).
- **Options:** none until evidence (R-04, R-05).
- **Answer:** OPEN: stays FAIL-CLOSED; see Q-TAX-001.
- **ChatGPT review:** OPEN — Remain fail-closed for unsupported tax posting. Model effective-dated source, tax point, recoverable/non-recoverable split and sealed evidence. IAS 2.11 principle informs cost only; local tax rule is unresolved. See Q-TAX-001/002 and Ministry announcement https://sana.sy/economy/2515968/ .
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: activation · Needed at: M-3.15, M-3.25 · Responsible: Spec + PO. Binding conditions: fail-closed; no invented rates/rounding; effective-dated source, tax point, recoverable split, sealed evidence Evidence to close: authoritative source, rule design
- **Final resolution (PO 2026-12-14/15, D-637):** Authorized, effective-dated tax rules and invoice evidence; recoverable and non-recoverable amounts separated; no tax treatment is invented; no rule configured means fail closed. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- **References:** IAS 2.11 (non-recoverable taxes in cost; EVIDENCE READ); R-04.
- **Dependencies:** Q-TAX-001, Q-TAX-002.

### Q-PUR-009 Composite supplier invoices with non-receipt lines; corrections of approved invoices
- **Status:** APPROVED · **Class:** ACCT-RESEARCH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.15 (V-45, V-46).
- **Question:** How are expense/landed-cost lines on a goods invoice, and corrections of an approved invoice with clearing rows, handled?
- **Why:** Composite invoices are refused meanwhile.
- **Decisions:** D-603 (E-3 linked documents), D-604 (E-4 append-only linked correction/release rows).
- **Evidence:** VERIFIED(docs/VERIFICATION-BACKLOG.md V-45, V-46).
- **Options:** n/a (direction answered).
- **Answer:** APPROVED (direction): linked documents with source-invoice linkage; append-only correction/release mechanism with its own design, review and migration authorization. Design work remains (TECH, Opus).
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: implementation · Needed at: M-3.15 · Responsible: Lead (Opus). Binding conditions: own design/migration/authorization for append-only correction rows Evidence to close: design
- **References:** D-603, D-604.
- **Dependencies:** Q-PUR-007.

### Q-PUR-010 Free goods, bonuses and gifts on purchases
- **Status:** OPEN · **Class:** PROFESSIONAL-VALIDATION/EXTERNAL-EVIDENCE · **PO approval:** N · **Blocks:** validation · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.13 S3e, 3.15.
- **Question:** How are independent gifts and genuinely zero-value inbound goods measured (nil or another amount) and where is the credit posted?
- **Why:** Same-purchase bonus is approved; gifts stay refused pending evidence (R-08).
- **Decisions:** D-528 ODP-14; D-608.
- **Evidence:** VERIFIED(docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md OR-18; docs/ACCOUNTING-EXTERNAL-RESEARCH-REQUESTS.md R-08).
- **Options:** none until evidence.
- **Answer:** OPEN: refusal stays; specialist pointer requested (RP-05).
- **ChatGPT review:** OPEN — Keep existing refusal for independent gifts and genuinely zero-value receipts pending an authoritative treatment and specialist review. Same-purchase bonus behavior remains unchanged. Do not invent a fair value or income credit; IAS 2 general cost guidance alone does not settle all fact patterns.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: validation · Needed at: M-3.13 S3e, M-RC · Responsible: Spec. Binding conditions: refusal stays; same-purchase bonus unchanged; never nil or invented fair value Evidence to close: RP-05 ruling
- **Final resolution (PO 2026-12-14/15, D-637):** Approved same-purchase identical-bonus cost allocation preserved; independent gifts and unsupported zero-value goods fail closed. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- **References:** IAS 2.10-11; R-08.
- **Dependencies:** Q-ACC-017.

### Q-PUR-011 Foreign-currency landed charges after Phase 3.18
- **Status:** PROPOSED · **Class:** ACCT-RESEARCH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-FX]
- **Phase/task:** 3.15 S9 (D-565), 3.18.
- **Question:** Once 3.18 exists, at which rate is a foreign-currency charge converted before allocation to receipt lines in base currency?
- **Why:** D-258 refuses unsupported foreign-currency charges until 3.18; D-565 refuses foreign-currency receipt valuations.
- **Decisions:** D-258; D-565.
- **Evidence:** VERIFIED(docs/DECISIONS.md D-565 title).
- **Options:** A the charge document's own dated rate (transaction-date rate), allocation in base; B the receipt's rate.
- **Answer:** PROPOSED: A (IAS 21.21 transaction-date rate; EVIDENCE READ per S-2); settlement differences of the charge go through 3.18.
- **ChatGPT review:** CONDITIONAL — Recommend the existing proposed answer: A (IAS 21.21 transaction-date rate; EVIDENCE READ per S-2); settlement differences of the charge go through 3.18.. Preserve all exact-head, independent-review, legal/professional and activation prerequisites; no authorization or evidence is asserted.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: M-3.18 · Responsible: Lead. Binding conditions: base currency only until 3.18 implemented, reviewed, activated; settlement differences via 3.18 Evidence to close: 3.18 design
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- **References:** IAS 21.21-22.
- **Dependencies:** Q-FX-007.

### Q-PUR-012 Purchase-order settled defaults (P1..P13, SC-Q1/2, PW)
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.15.
- **Question:** Purchasing package answers (receipt without PO in separate mode, receipt correction document, all invoices credit, payable account, inventory account).
- **Why:** Reference for implementers.
- **Decisions:** D-313; D-571 (S6 option A payable account, S7-1 option B inventory account).
- **Evidence:** VERIFIED(docs/INTEGRATION-STATUS.md row OWNER-REVIEW-3.15; docs/DECISIONS.md D-571).
- **Options:** n/a (answered).
- **Answer:** APPROVED.
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: M-3.15 · Responsible: Lead. Binding conditions: none new Evidence to close: n/a
- **References:** docs/OWNER-DECISION-PACKAGE-PHASE-3.15.md.
- **Dependencies:** none.

### Q-PUR-013 Purchase price variance and invoice revaluation (FE-1)
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.15.
- **Question:** Is a supplier invoice that differs from the receipt valuation accepted with a variance in Release 1?
- **Why:** Common in practice.
- **Decisions:** D-313 Q-P3 = A (refuse; variance and revaluation recorded as future enhancement FE-1); D-571 (exact match retained, tolerance disabled).
- **Evidence:** VERIFIED(docs/INTEGRATION-STATUS.md row OWNER-REVIEW-3.15).
- **Options:** n/a (answered).
- **Answer:** APPROVED: refused; users correct the receipt (receipt-correction document, P11-2). Interacts with Q-PUR-001 for partial invoices.
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: M-3.15 · Responsible: Lead. Binding conditions: exact match; tolerance disabled; correct via receipt-correction Evidence to close: n/a
- **References:** none.
- **Dependencies:** Q-PUR-001.
## INV: inventory and costing

### Q-INV-001 Shape of the expiry-disposal account mapping (3.8C OQ-1)
- **Status:** PROPOSED · **Class:** ACCT-RESEARCH · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-INV] · **DP:** DP-08
- **Phase/task:** 3.8C S3c expired-stock disposal; audit B-26.
- **Question:** The owner chose a dedicated company-configured expiry-disposal mapping (CQ-16); which shape: (a) optional counter-account per item group in the versioned inventory accounting configuration, (b) one company-wide expiry-loss account, (c) an account chosen per disposal document from a restricted class?
- **Why:** S3c stays BLOCKED until answered.
- **Decisions:** D-256 (CQ-16); D-219.
- **Evidence:** VERIFIED(docs/PHASE-3.8C-IMPLEMENTATION-PLAN.md section 11 OQ-1, recommendation (a)).
- **Options:** (a), (b), (c).
- **Answer:** PROPOSED: (a) as the plan recommends (reuses the versioned configuration and its review path, fails closed per group); accounting reviewer confirms the debit class (expense vs loss).
- **ChatGPT review:** CONDITIONAL — Recommend the existing proposed answer: (a) as the plan recommends (reuses the versioned configuration and its review path, fails closed per group); accounting reviewer confirms the debit class (expense vs loss).. Preserve all exact-head, independent-review, legal/professional and activation prerequisites; no authorization or evidence is asserted.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: M-3.8C S3c · Responsible: Lead + Spec. Binding conditions: accounting reviewer confirms debit class; refuse disposal posting until mapping and accounting tests exist; fail closed per group; no activation Evidence to close: reviewed mapping design, accounting tests, PG facts
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- **References:** IAS 2.34 (write-down/loss recognised as expense; EVIDENCE READ in S-2 for 2.34).
- **Dependencies:** Q-INV-002.

### Q-INV-002 Is Phase 3.8C complete without reservations (OQ-4)
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** none · **Batch:** BATCH-1 [WS-INV]
- **Phase/task:** 3.8C roadmap row; reservations track (D-257).
- **Question:** Keep one phase "not complete until reservations merge" or split the roadmap row into 3.8C (lots/serials/expiry) and a separate reservations entry?
- **Why:** Progress measurement and dependency readiness; changing ROADMAP is an owner/lead act.
- **Decisions:** D-257.
- **Evidence:** VERIFIED(docs/PHASE-3.8C-IMPLEMENTATION-PLAN.md OQ-4, recommendation (b)).
- **Options:** (a) one phase; (b) split.
- **Answer:** PROPOSED: (b); reservations remain Release 1 scope.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: (b); reservations remain Release 1 scope.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: none · Needed at: M-3.8C close · Responsible: Lead. Binding conditions: reservations stay Release 1 scope with own contract Evidence to close: roadmap row split recorded
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later none gate stays tracked separately.
- **References:** docs/PHASE-3.8C-RESERVATIONS-CONTRACT.md.
- **Dependencies:** Q-INV-005.

### Q-INV-003 Which 3.13 return slice carries tracking details of commercial returns (OQ-5)
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-INV]
- **Phase/task:** 3.8C S6.
- **Question:** Sequencing of returns of tracked goods.
- **Why:** S6 starts only after the receiving slice is recorded.
- **Decisions:** none (lead decision per the plan).
- **Evidence:** VERIFIED(docs/PHASE-3.8C-IMPLEMENTATION-PLAN.md OQ-5).
- **Options:** lead records the slice in docs/COORDINATION.md.
- **Answer:** PROPOSED: the 3.16 B4 sales-return slice and the 3.15 S8 purchase-return slice each carry tracking details for their direction; lead records it.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: the 3.16 B4 sales-return slice and the 3.15 S8 purchase-return slice each carry tracking details for their direction; lead records it.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: M-3.16 B4, M-3.15 S8 · Responsible: Lead. Binding conditions: tracking lineage per D-203/CQ-13; expired returns never re-enter saleable stock Evidence to close: D-048 record in DECISIONS.md
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** D-203.
- **Dependencies:** Q-SAL-004.

### Q-INV-004 Third parent for tracking entries of a stock adjustment (OQ-8)
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-INV]
- **Phase/task:** 3.8C S4a part 2 (posting the net of a tracked stocktake).
- **Question:** Authorize the exact protected guard replacement and migration that adds the adjustment-posting-line parent (direction approved in principle).
- **Why:** A non-zero tracked stocktake net is refused today.
- **Decisions:** D-529 ODP-07 (direction A in principle; not the protected change); D-485 shape.
- **Evidence:** VERIFIED(docs/OWNER-PACKAGE-OQ-8.md; docs/DECISIONS.md D-529).
- **Options:** authorize exact diff / request changes.
- **Answer:** PROPOSED: authorize when the exact migration and allowlist diff are presented with the F9-b verification.
- **ChatGPT review:** CONDITIONAL — Recommend the existing proposed answer: authorize when the exact migration and allowlist diff are presented with the F9-b verification.. Preserve all exact-head, independent-review, legal/professional and activation prerequisites; no authorization or evidence is asserted.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: M-3.8C adjustment tracking · Responsible: PO (AUTH) + Lead. Binding conditions: AUTH exact guard/migration bytes with F9-b verification; independent database-safety review; no advance authorization Evidence to close: exact-hash authorization, PG run
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- **References:** docs/MIGRATION-GUARD.md.
- **Dependencies:** Q-ADM-010.

### Q-INV-005 Reservation defaults (Q-R1 to Q-R6)
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-INV]
- **Phase/task:** reservations contract.
- **Question:** Permissions, expiry default and maximum, tracked-item reservations, consumption, cross-warehouse, low-stock alert basis.
- **Why:** Contract inputs.
- **Decisions:** D-530 ODP-18 = A defaults except Q-R7.
- **Evidence:** VERIFIED(docs/PHASE-3.8C-RESERVATIONS-CONTRACT.md table Q-R1..Q-R6; docs/DECISIONS.md D-530).
- **Options:** n/a (answered).
- **Answer:** APPROVED: warehouse-scoped create/release; expiry mandatory, default 24 hours, maximum 30 days; tracked items refused; no automatic consumption; one warehouse per reservation; low-stock alert on physical on-hand with available shown.
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: M-3.8C reservations · Responsible: Lead. Binding conditions: Q-R7 excluded (see Q-INV-006) Evidence to close: n/a
- **References:** D-257.
- **Dependencies:** Q-INV-006.

### Q-INV-006 May a stock-reducing posting override a reservation (Q-R7)
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-INV]
- **Phase/task:** reservations contract section 6.
- **Question:** Can a mandatory posting (for example a reversal the system must complete, or the approved negative-stock exception) override a reservation?
- **Why:** ODP-18 excluded Q-R7 and requires a separate reviewed design.
- **Decisions:** D-530 ODP-18 (Q-R7 separate design).
- **Evidence:** VERIFIED(docs/PHASE-3.8C-RESERVATIONS-CONTRACT.md Q-R7 and item 5 "default refuse `stock_reserved`").
- **Options:** A never override, release first (blocks system reversals); B reversals and corrections bypass reservations with an audited automatic release of the affected reservation; C privileged audited override.
- **Answer:** PROPOSED: B for reversals and corrections of already posted documents only (they restore a prior state and must not be blockable), A for every new issue; C not offered.
- **ChatGPT review:** RECOMMEND — Recommend B only for authorized reversal/correction with atomic audited reservation release, and A for new stock issues. Never override physical/serial/lot availability or permit unauthorized negative stock. If reversal impossible, controlled Pending recovery rather than forced invalid posting.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: M-3.8C reservations · Responsible: Lead (Opus). Binding conditions: override only for authorized reversal/correction of an already posted document, atomic audited release; new issues never override; never override physical/serial/lot availability or create unauthorized negative stock; if reversal impossible then controlled Pending recovery; separately reviewed design before code Evidence to close: reviewed Q-R7 design, concurrency tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- **References:** SRS 9.1; D-019.
- **Dependencies:** Q-INV-005.

### Q-INV-007 Valuation method conversion and its guard modification (3.8D Q4)
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-INV] · **DP:** DP-09 (Q4 part)
- **Phase/task:** 3.8D Q4 conversion (audit B-4 guard diff).
- **Question:** Authorize the exact guard modification needed by the prospective method conversion when presented.
- **Why:** Design approved, guard change not authorized; conversion workflow evidence pending (P1-8).
- **Decisions:** D-045; D-193; D-199 (direction only).
- **Evidence:** VERIFIED(docs/DECISIONS.md D-199; docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md P1-8 "conversion workflow PENDING-EVIDENCE").
- **Options:** authorize exact diff / defer conversion beyond Release 1.
- **Answer:** PROPOSED: build and review first, authorize the exact diff; if not ready by RC, the owner decides an explicit scope deferral (SRS 9.2 requires "controls for changing the method").
- **ChatGPT review:** CONDITIONAL — Recommend the existing proposed answer: build and review first, authorize the exact diff; if not ready by RC, the owner decides an explicit scope deferral (SRS 9.2 requires "controls for changing the method").. Preserve all exact-head, independent-review, legal/professional and activation prerequisites; no authorization or evidence is asserted.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: M-3.8D Q4 · Responsible: PO (AUTH) + Lead. Binding conditions: AUTH exact guard diff when presented; build and review first; if not ready by RC the owner records an explicit scope deferral (SRS requires the controls) Evidence to close: exact-hash authorization or recorded deferral
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- **References:** IAS 8 (change in accounting policy; not re-read).
- **Dependencies:** Q-INV-008.

### Q-INV-008 Inventory revaluation contract RQ-1 to RQ-16
- **Status:** APPROVED · **Class:** ACCT-RESEARCH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-INV] · **DP:** DP-09 (RQ part)
- **Phase/task:** 3.8D Q3 revaluation.
- **Question:** Account mapping, credit side, posting timing, measurement basis, unit of comparison, reversal, evidence, cancellation, lineage approach, approver, period cut-off, Trial counting.
- **Why:** DP-09 and audit OD-10 present RQ-1..16 as OPEN.
- **Decisions:** D-255 (owner decision 2026-11-22: RQ-1..4 defaults, RQ-5 (b) per item/warehouse position, RQ-6 write-down only, RQ-7/8 evidence and narrow cancellation, RQ-9 lineage-preserving approach subject to database-safety review and reader-regression evidence, RQ-10..13 conservative defaults, RQ-14/15 strict cut-off, RQ-16 one Trial transaction).
- **Evidence:** VERIFIED(docs/DECISIONS.md D-255; docs/PHASE-3.8D-REVALUATION-CONTRACT.md lines 7-16 quote the owner text); VERIFIED(docs/OWNER-DECISION-REPORT-2026-12-13.md line 205 lists RQ-1..16 as decided).
- **Options:** n/a (answered).
- **Answer:** APPROVED. FINDING: DP-09 and audit OD-10 are stale on this point; only the RQ-9 pre-implementation evidence (independent database-safety review, reader regression) and the Q4 guard diff (Q-INV-007) remain.
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: implementation · Needed at: M-3.8D · Responsible: Lead. Binding conditions: RQ-9 pre-implementation evidence (independent database-safety review, reader regression) still required Evidence to close: RQ-9 evidence
- **References:** IAS 2.28-33 (write-down); contract section 9.
- **Dependencies:** Q-INV-009, Q-INV-007.

### Q-INV-009 Revaluation write-up (reversal of write-downs) in Release 1
- **Status:** APPROVED · **Class:** PROFESSIONAL-VALIDATION/EXTERNAL-EVIDENCE · **PO approval:** N · **Blocks:** validation · **Batch:** BATCH-1 [WS-INV]
- **Phase/task:** 3.8D revaluation (RQ-6).
- **Question:** May a write-down be reversed when value recovers?
- **Why:** IAS 2 requires reversal of a write-down when circumstances change; Release 1 supports write-down only.
- **Decisions:** D-255 RQ-6 (write-down only; jurisdictions or policies requiring reversals identified as unsupported).
- **Evidence:** VERIFIED(docs/DECISIONS.md D-255).
- **Options:** n/a (answered).
- **Answer:** APPROVED: write-down only; the gap must be in the V-48 professional package and the release notes.
- **ChatGPT review:** PRESERVE — Preserve approved write-down-only implementation direction, but flag IAS 2 para 33 limited reversal of previous write-down when conditions improve as a compliance gap requiring V-48 decision before applicable compliance claims. Do not authorize arbitrary write-ups. IAS 2 source https://www.ifrs.org/issued-standards/list-of-standards/ias-2-inventories/ .
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: validation · Needed at: M-RC · Responsible: Spec. Binding conditions: write-down only stays; gap goes in V-48 package and release notes; no claim of IAS 2 reversal compliance; no arbitrary write-ups Evidence to close: V-48 decision
- **References:** IAS 2.33 (recollection, NOT VERIFIED in S-2 for this paragraph).
- **Dependencies:** Q-ACC-017.

### Q-INV-010 Back-dated compensation journal writer contract (3.8D CI)
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-INV]
- **Phase/task:** 3.8D CI journal writer, P close-probe, E4/E5 endpoint wiring; audit B-27.
- **Question:** The audit lists "owner contract for CI" as a blocker. Is any owner decision missing, or does D-044 plus X1-X8 (D-190, D-191) already define the compensation entries, leaving only an Opus-reviewed engineering contract?
- **Why:** The executor refuses `compensation_not_integrated`.
- **Decisions:** D-044 (restore original accounts and dimensions through separately approved, traceable compensation entries); D-190, D-191; D-214 (activation).
- **Evidence:** VERIFIED(docs/DECISIONS.md D-044, D-190, D-191). UNVERIFIED: which "owner contract" the audit refers to (no register row found by that name).
- **Options:** A engineering contract under D-044 with Opus review, activation under Q-ACC-001; B new owner package.
- **Answer:** PROPOSED: A; escalate only a concrete conflict found while writing it.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: A; escalate only a concrete conflict found while writing it.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: M-3.8D CI · Responsible: Lead (Opus). Binding conditions: escalate only a concrete conflict found while writing; Opus review Evidence to close: engineering contract + review record
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** docs/PHASE-3.8D-PLAN-EXECUTION-DESIGN.md.
- **Dependencies:** Q-ACC-001.

### Q-INV-011 Transfers between branches: one-step or with goods in transit
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-INV]
- **Phase/task:** 3.7 transfers (done), 3.22 inter-branch.
- **Question:** Is a warehouse transfer between branches a single posting (issue and receipt at once) or a two-step dispatch/receipt with an in-transit position?
- **Why:** Physical distance between branches usually needs in-transit; 3.22 clearing depends on it.
- **Decisions:** SRS 3.6, 9.3; D-018 (actual cost moves with the transfer).
- **Evidence:** UNVERIFIED: transfer document implementation detail (not re-read); docs/PHASE-3.7C.md not opened.
- **Options:** A keep one-step in Release 1; B add an in-transit virtual warehouse per branch pair.
- **Answer:** PROPOSED: A unless the owner requires in-transit tracking (B is a new workflow).
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: A unless the owner requires in-transit tracking (B is a new workflow).. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: M-3.22 · Responsible: Lead. Binding conditions: option B (in-transit) is a NEW workflow and would need owner decision; Q-ACC-010 clearing interaction Evidence to close: confirm code does one-step; D-048 record
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** SRS 3.6.
- **Dependencies:** Q-ACC-010.

### Q-INV-012 Consignment stock (goods held for or at third parties)
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** none · **Batch:** BATCH-1 [WS-INV]
- **Phase/task:** none (no roadmap phase).
- **Question:** Is consignment in or out part of Release 1?
- **Why:** SRS 9 does not mention it; customers may ask.
- **Decisions:** none.
- **Evidence:** VERIFIED(docs/SRS.md section 9 lists items, units, lots, serials, expiry, stocktake, transfers, reservations only).
- **Options:** in scope / out of scope.
- **Answer:** PROPOSED: out of Release 1 scope (no SRS source); recorded so it is not invented later.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: out of Release 1 scope (no SRS source); recorded so it is not invented later.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: none · Needed at: M-RC scope · Responsible: Lead. Binding conditions: recorded as out of scope; no invention later Evidence to close: scope list entry
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later none gate stays tracked separately.
- **References:** SRS 1 (scope).
- **Dependencies:** none.

### Q-INV-013 Negative stock exception and provisional cost
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-INV]
- **Phase/task:** 3.7 (done).
- **Question:** Is negative stock allowed?
- **Why:** Reference.
- **Decisions:** D-019; SRS 9.4.
- **Evidence:** VERIFIED(docs/DECISIONS.md D-019).
- **Options:** n/a (answered).
- **Answer:** APPROVED: refused by default; limited authorized exception for eligible moving-average items with provisional cost and later settlement; never FIFO, lot or serial.
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: M-3.8 · Responsible: Lead. Binding conditions: never FIFO, lot or serial Evidence to close: n/a
- **References:** SRS 9.4.
- **Dependencies:** none.

### Q-INV-014 Specific identification costing for serial items
- **Status:** APPROVED · **Class:** ACCT-RESEARCH · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-INV]
- **Phase/task:** 3.8C.
- **Question:** Do serial items carry their own cost?
- **Why:** IAS 2.23 requires specific identification for non-interchangeable items.
- **Decisions:** D-219 (no specific identification; lots/serials are quantity dimensions); OQ-3 option (b) acknowledgement (D-485, D-488).
- **Evidence:** VERIFIED(docs/DECISIONS.md D-219, D-488).
- **Options:** n/a (answered).
- **Answer:** APPROVED: no; companies acknowledge "quantity-only" tracking at activation. Compliance gap goes to V-48.
- **ChatGPT review:** PRESERVE — Preserve quantity-only serial tracking decision. IAS 2 requires specific identification for non-interchangeable inventory and certain specific projects; serial tracking alone does not determine that classification. Limit applicability and obtain V-48 validation; no claim of suitability for such inventory until supported. https://www.ifrs.org/issued-standards/list-of-standards/ias-2-inventories/ .
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: validation · Needed at: M-RC · Responsible: Spec. Binding conditions: quantity-only acknowledgement at activation; no claim of suitability for non-interchangeable or project inventory; V-48 Evidence to close: V-48
- **References:** IAS 2.23 (not recorded as read; PENDING-EVIDENCE).
- **Dependencies:** Q-ACC-017.

### Q-INV-015 Cost-of-sales statement and informational valuation columns
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-RPT]
- **Phase/task:** 3.8E.
- **Question:** Statement availability before posted COGS, and historical selling/last purchase price definitions.
- **Why:** Reference.
- **Decisions:** OD-4, OD-5, T-4; D-528 ODP-21 (B with C fallback).
- **Evidence:** VERIFIED(docs/ROADMAP.md OD-4, OD-5, T-4).
- **Options:** n/a (answered).
- **Answer:** APPROVED: "not applicable" (never zero) until inventory data exists; informational columns labelled with date and basis, never affecting valuation.
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: M-3.8E · Responsible: Lead. Binding conditions: "not applicable", never zero Evidence to close: n/a
- **References:** REPORTING-REQUIREMENTS 5.1-5.2.
- **Dependencies:** none.

### Q-INV-016 Opening tracking data at cutover (lots, serials, expiry)
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-MIG]
- **Phase/task:** 3.27 inventory opening (topic 4) with 3.8C.
- **Question:** How are lot numbers, serials and expiry dates of opening stock imported?
- **Why:** Tracked items cannot be received without tracking details once the gate is on.
- **Decisions:** 3.27 topic 4 (dedicated migration inventory movements and clearing, 2026-12-11).
- **Evidence:** VERIFIED(docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md topic 4).
- **Options:** A tracking columns in the canonical opening-inventory template, posted through the migration movement with tracking entries; B import untracked and require a later reassignment.
- **Answer:** PROPOSED: A.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: A.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: M-3.27 · Responsible: Lead. Binding conditions: existing stocked tracked items need explicit reconciliation before activation; tracking entries in same transaction Evidence to close: template + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** D-219.
- **Dependencies:** Q-MIG-006.
## AR: receivables and payables

### Q-AR-001 Phase 3.17 defaults Q-R1 to Q-R8 and R3 answers
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.17 R1-R5, B1-B7.
- **Question:** Party ledger derivation, allocation approval, notes, FX on settlement, credit limit, ageing, impairment; R3 allocation rules.
- **Why:** Reference for 3.17 slices.
- **Decisions:** D-530 ODP-17 = A (interim; IFRS 9 ECL and IAS 32 gaps retained); Q-R3-1..8 (2026-12-11); Q-R3-9..13 and Q-R11/Q-R1 (2026-12-11 consolidated).
- **Evidence:** VERIFIED(docs/PHASE-3.17.md Q-R table and R3 owner answers; docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md).
- **Options:** n/a (answered).
- **Answer:** APPROVED: ledger derived from documents and allocations reconciled to the control account; independent approver for allocations; notes linked and capped; FX on settlement refused until 3.18; ageing by due date with configurable buckets; impairment out of scope as a recorded gap; only the verified control-account portion of a voucher is allocable; minor-unit precision enforced; set-off refused pending evidence.
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: per entry · Responsible: Cloud (implementation). Binding conditions: Original implementation/authorization conditions in the entry stay binding Evidence to close: n/a for the decision; implementation evidence per entry
- **References:** SRS 10.
- **Dependencies:** Q-AR-005, Q-AR-007.

### Q-AR-002 Allocation permission codes and presets
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-POST] · **DP:** DP-01 (view part)
- **Phase/task:** 3.17 allocation routes; LW-M14 M-F allocation read surface.
- **Question:** Which codes govern allocation (view, allocate, request un-allocation, approve un-allocation) and in which presets?
- **Why:** No `company.allocations.*` code exists; the LW-M14 read uses `company.receivables.view` as a temporary boundary.
- **Decisions:** D-528 ODP-03 = C (dedicated least-privilege presets); D-254; D-096.
- **Evidence:** VERIFIED(docs/VERIFICATION-BACKLOG.md V-86 `company.allocations.view`); VERIFIED(docs/PROGRESS-AUDIT-2026-12-14.md 7.1 "no permission code company.allocations").
- **Options:** dedicated codes in no preset / dedicated preset / existing preset.
- **Answer:** PROPOSED: `company.allocations.view` (ordinary), `.allocate` and `.unallocate.request` (ordinary), `.unallocate.approve` (privileged); placed in the operational presets of Q-ADM-001, none in Company Administrator.
- **ChatGPT review:** CONDITIONAL — Recommend the existing proposed answer: `company.allocations.view` (ordinary), `.allocate` and `.unallocate.request` (ordinary), `.unallocate.approve` (privileged); placed in the operational presets of Q-ADM-001, none in Company Administrator.. Preserve all exact-head, independent-review, legal/professional and activation prerequisites; no authorization or evidence is asserted.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: ACT · Responsible: Cloud (codes), Owner (preset grant). Binding conditions: Codes: lead decision (D-048), catalogue-only, privileged, in no preset; preset placement: D-254 exact-hash authorization (owner); acceptance authorizes no preset grant Evidence to close: Owner exact-hash authorization of the preset migration only
- **Final resolution (PO 2026-12-14/15, D-637):** Final PO classification: view ordinary read-only; allocate ordinary (prepares/requests an allocation; never bypasses the existing independent financial approval); unallocate.request ordinary; unallocate.approve PRIVILEGED. Company/branch scope, segregation of duties, independent approval, audit and Q-AR-001 controls kept; no self-approval; Company Administrator NOT widened; placement only in the dedicated operational presets of Q-ADM-001/D-254/D-528. Contradiction resolved: the original Answer (view ordinary, allocate/request ordinary, approve privileged) is ADOPTED; the 2026-12-14 Reconciled line ('privileged, in no preset' for all codes) is superseded for the CLASSIFICATION only (its 'no preset grant without exact-hash authorization' limit stays); the ChatGPT line merely repeated the Answer. A permission-classification decision, not a preset/migration authorization and not financial activation. Outstanding: Exact-hash preset/migration authorization for the preset grants (D-254, Sitting-A-equivalent).
- **References:** SRS 10.4.
- **Dependencies:** Q-ADM-001.

### Q-AR-003 Customer advances and supplier prepayments
- **Status:** PROPOSED · **Class:** ACCT-RESEARCH · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.17 (advances), 3.14 vouchers.
- **Question:** SRS 10.3 requires advances (دفعات مقدمة). How is an advance received before any invoice recorded and later applied?
- **Why:** Q-R3-13 refuses unsupported advances; D-156 forbids automatic advance posting; no advance model exists.
- **Decisions:** SRS 10.3; D-156; Q-R3-13 (2026-12-11).
- **Evidence:** VERIFIED(docs/PHASE-3.17.md "no advance model"); VERIFIED(docs/DECISIONS.md D-156).
- **Options:** A an advance receipt voucher credits a company-mapped customer-advance liability (contract liability) account with the party reference; applying it to an invoice is an approved allocation that reclassifies advance to receivable; B treat advances as unallocated credits on the receivable control account.
- **Answer:** PROPOSED: A (separates contract liabilities from receivables, IFRS 15.105-106 presentation); B is simpler but nets liabilities into receivables.
- **ChatGPT review:** CONDITIONAL — Recommend separate customer advances/contract liabilities and supplier prepayments, with explicit mapped accounts and settlement linkage. Preserve gross receivable/payable presentation where required; reconcile open items to GL. IFRS 15.105–106 as cited; tax and local applicability pending.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: IMPL · Responsible: Cloud, Specialist. Binding conditions: Mapped accounts, settlement linkage, open-item/GL reconciliation; tax/local applicability pending Evidence to close: Reconciliation tests + review
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- **References:** IFRS 15.105-107 (EVIDENCE READ per P6 record); Syrian set-off/advance law PENDING-EVIDENCE.
- **Dependencies:** Q-AR-001, Q-SAL-002.

### Q-AR-004 Unallocated receipts and overpayments
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.17 R3/B1.
- **Question:** When a receipt exceeds the open invoices, does the excess stay as an unallocated credit on the party (allocable later) and appear on the statement?
- **Why:** SRS 10.3 names over/unallocated amounts.
- **Decisions:** Q-R3-9 (only the verified control-account portion is allocable); Q-R3-4.
- **Evidence:** VERIFIED(docs/PHASE-3.17.md Q-R3-9 text).
- **Options:** A remains an open credit item of the party, shown on the statement, allocable later; B refuse receipts above open items.
- **Answer:** PROPOSED: A.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: A.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: IMPL · Responsible: Cloud (lead, D-048). Binding conditions: Lead confirms compatibility with current code before implementation Evidence to close: Tests and review record at implementation
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** SRS 10.3.
- **Dependencies:** Q-AR-003.

### Q-AR-005 Ageing bucket storage and the "invoice date" of purchase due dates
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.17 R2 (Q-PT-1, Q-PT-5).
- **Question:** (1) Are ageing bounds a company setting or a report parameter? (2) For purchase invoices, is the due date counted from the document date (implemented) or the supplier's invoice date?
- **Why:** Open items in docs/PHASE-3.17.md.
- **Decisions:** Q-R7 default (configurable 0/30/60/90 display setting); Q-R11 (due date sealed at approval).
- **Evidence:** VERIFIED(docs/PHASE-3.17.md Q-PT-1, Q-PT-5).
- **Options:** (1) setting / parameter; (2) document date / supplier date.
- **Answer:** PROPOSED: (1) report parameter with a company default; (2) supplier invoice date when present, document date otherwise, sealed at approval (terms usually run from the supplier's invoice).
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: (1) report parameter with a company default; (2) supplier invoice date when present, document date otherwise, sealed at approval (terms usually run from the supplier's invoice).. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: IMPL · Responsible: Cloud (lead, D-048). Binding conditions: Lead confirms compatibility with current code before implementation Evidence to close: Tests and review record at implementation
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** AR-26.
- **Dependencies:** Q-SAL-009.

### Q-AR-006 Statement sign convention and base-currency totals (Q-PT-4)
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** activation · **Batch:** BATCH-1 [WS-RPT]
- **Phase/task:** 3.17 statements; receivables statement route (wired, returns nothing: no entry source registered).
- **Question:** Where are the sign and classification per document type defined, and when do statements show base-currency totals?
- **Why:** The production composition registers no statement entry source.
- **Decisions:** Q-R11/Q-R1 (statements derived from authorized documents and allocations with exact GL reconciliation).
- **Evidence:** VERIFIED(docs/PHASE-3.17.md Q-PT-4; docs/PROGRESS-AUDIT-2026-12-14.md 20.2 row 4).
- **Options:** sign per type registration / per statement.
- **Answer:** PROPOSED: sign and side declared by each type registration (3.15/3.16), base totals at the sealed document rate; register the sources in the type activation PRs.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: sign and side declared by each type registration (3.15/3.16), base totals at the sealed document rate; register the sources in the type activation PRs.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: activation · Needed at: IMPL · Responsible: Cloud (lead, D-048). Binding conditions: Lead confirms compatibility with current code before implementation Evidence to close: Tests and review record at implementation
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later activation gate stays tracked separately.
- **References:** none.
- **Dependencies:** Q-CDF-007.

### Q-AR-007 Set-off between receivable and payable of the same party
- **Status:** OPEN · **Class:** LEGAL-REG-RESEARCH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.17 (Q-R3-13).
- **Question:** May a customer's receivable be offset against the same party's payable (a party that is both customer and supplier)?
- **Why:** Refused today pending Syrian set-off evidence.
- **Decisions:** Q-R3-13 (2026-12-11).
- **Evidence:** VERIFIED(docs/PHASE-3.17.md Q-R3-13).
- **Options:** none until evidence.
- **Answer:** OPEN: research Syrian Civil Code set-off (المقاصة) articles; refusal stays.
- **ChatGPT review:** OPEN — Recommend eventual explicitly authorized set-off workflow, not automatic netting. Civil Code reproduction art 360 indicates mutual due, undisputed, judicially enforceable same-kind debts: https://www.bunud.ai/sy/laws/civil-code (secondary reproduction, current official text not verified). IAS 32 requires enforceable set-off right and net/simultaneous settlement intent for presentation: https://www.ifrs.org/issued-standards/list-of-standards/ias-32-financial-instruments-presentation/ . Keep existing refusal until Syrian specialist validates applicable conditions/exceptions and separate reviewed posting design.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: implementation · Needed at: IMPL (only if R1 includes set-off) · Responsible: Owner (obtain texts), Specialist. Binding conditions: Refusal stays; no automatic netting; set-off only via specialist-validated, separately reviewed, explicitly authorized workflow Evidence to close: Official Civil Code text + specialist view
- **Final resolution (PO 2026-12-14/15, D-637):** No automatic receivable/payable set-off without a documented legal and accounting basis; any set-off stays an explicit, approved, audited allocation. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- **Owner decision (2026-12-14):** D9: Prepare the consolidated professional accounting and legal research package; actual specialist engagement, legal applicability confirmation and professional sign-off remain outstanding and must not be marked complete; unaffected implementation continues. (recorded once in D-634 and `OWNER-DECISIONS-OUTSTANDING.md`; nothing here authorizes exact SQL, activation, spending or sign-off.)
- **References:** R-01 (Civil Code).
- **Dependencies:** Q-ACC-016.

### Q-AR-008 Bad debts and write-offs in Release 1
- **Status:** PROPOSED · **Class:** ACCT-RESEARCH · **PO approval:** Y · **Blocks:** validation · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.17 Q-R8.
- **Question:** With ECL out of scope (gap), may a user write off an uncollectible invoice, and through which document?
- **Why:** Without any path the receivable stays open forever.
- **Decisions:** D-530 ODP-17 (Q-R8 out of scope, gap retained).
- **Evidence:** VERIFIED(docs/PHASE-3.17.md Q-R8).
- **Options:** A a credit-note-like write-off document allocated to the invoice, posting to a mapped bad-debt expense account, independently approved; B manual journal only (does not close the open item); C nothing.
- **Answer:** PROPOSED: A (closes the open item and keeps GL and subledger reconciled); ECL stays a disclosed gap.
- **ChatGPT review:** CONDITIONAL — Recommend approved write-off document where recovery is no longer reasonably expected, preserving audit and GL/subledger reconciliation; write-off is not a substitute for expected credit loss measurement when IFRS 9 applies. Disclose gap and obtain specialist review before compliance claim. IFRS Foundation staff analysis (not a standard): https://www.ifrs.org/projects/work-plan/amortised-cost-measurement/ .
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: validation · Needed at: REL · Responsible: Specialist, Cloud. Binding conditions: Disclosed ECL gap; specialist review before any compliance claim Evidence to close: Specialist view; documented gap in release notes
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the validation gate (table E) is outstanding.
- **References:** IFRS 9 5.4.4 write-off (recollection, NOT VERIFIED).
- **Dependencies:** Q-ACC-017.

### Q-AR-009 Credit-limit exposure in mixed currencies
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** activation · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.17 R4 (`CreditLimitEvaluator`: mixed currency is Indeterminate).
- **Question:** How are exposures in several currencies compared with a limit?
- **Why:** Mixed currency yields Indeterminate (fail closed) today.
- **Decisions:** none.
- **Evidence:** VERIFIED(docs/PHASE-3.17.md R4 text).
- **Options:** A limit in base currency, exposures converted at the latest effective rate for the check only (no posting); B per-currency limits.
- **Answer:** PROPOSED: A.
- **ChatGPT review:** RECOMMEND — Recommend base-currency exposure using a dated approved rate only for the credit check; missing or ambiguous rate = indeterminate. No journal entry, no alteration of carrying values.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: activation · Needed at: IMPL · Responsible: Cloud. Binding conditions: Base-currency exposure at dated approved rate for the credit check only; missing/ambiguous rate = indeterminate; no journal Evidence to close: Tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later activation gate stays tracked separately.
- **References:** none.
- **Dependencies:** Q-SAL-003.

## CASH: cash, banking, cheques

### Q-CASH-001 Pre-activation owner items PA-1 to PA-8
- **Status:** APPROVED · **Class:** OWNER-AUTHORIZATION · **PO approval:** N · **Blocks:** activation · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.14 posting activation.
- **Question:** Soft-closed rule, overdraft rule, reversal-line guard, rejection to draft, policy engine, recovery of stuck reversals, presets, review recording.
- **Why:** Prerequisites of D-214 for cash.
- **Decisions:** D-545 (PA-1 yes; PA-2 conditional; PA-3 proceed reconciling 0066/D-540; PA-4 drafting only; PA-5 yes; PA-6 not now; PA-7 least privilege and SoD tests; PA-8 approve concept, design revocation before activation); PA-3 of 2026-12-11.
- **Evidence:** VERIFIED(docs/DECISIONS.md D-545; docs/PHASE-3.14-PRE-ACTIVATION-GAP-AUDIT.md PA table).
- **Options:** n/a (answered).
- **Answer:** APPROVED as directions; remaining owner acts are the exact SQL of the PA-3 guard and PA-4 replacement when presented, and the D-214 activation (Q-ACC-001).
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: activation · Needed at: M-PA · Responsible: Lead. Binding conditions: exact SQL AUTH of PA-3/PA-4 remains Evidence to close: n/a
- **References:** docs/PHASE-3.14-PA7-MIGRATION-AUTHORIZATION-PACKAGE.md.
- **Dependencies:** Q-CASH-002, Q-ACC-019.

### Q-CASH-002 Exact SQL of the PA-3 reversal-dimension guard and the PA-4 rejection replacement
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.14 PA-3 (company 0066 reconciliation with D-540), PA-4.
- **Question:** Authorize the exact bytes when presented.
- **Why:** Both precede cash posting activation.
- **Decisions:** D-545; PA-3 of 2026-12-11 (prepare reviewed guard; document privileged-DBA residual risk; no SQL authorized).
- **Evidence:** VERIFIED(docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md row PA-3).
- **Options:** authorize / request changes.
- **Answer:** PROPOSED: authorize after independent database-safety review.
- **ChatGPT review:** CONDITIONAL — Recommend the existing proposed answer: authorize after independent database-safety review.. Preserve all exact-head, independent-review, legal/professional and activation prerequisites; no authorization or evidence is asserted.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: M-PA · Responsible: PO (AUTH). Binding conditions: AUTH after independent database-safety review; privileged-DBA residual risk documented Evidence to close: exact-hash authorization
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- **References:** docs/PHASE-3.14-PA3-REVERSAL-DIMENSION-GUARD.md.
- **Dependencies:** Q-ADM-010.

### Q-CASH-003 Negative cashbox and bank overdraft
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.14.
- **Question:** May a cashbox or bank account go negative?
- **Why:** Reference.
- **Decisions:** D-213; P13 of 2026-12-11.
- **Evidence:** VERIFIED(docs/DECISIONS.md D-213).
- **Options:** n/a (answered).
- **Answer:** APPROVED: physical cashbox never; bank only within an authorized, configured overdraft facility and limit.
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: M-3.14 · Responsible: Lead. Binding conditions: n/a Evidence to close: n/a
- **References:** SRS 10.1.
- **Dependencies:** Q-ACC-019.

### Q-CASH-004 Cheque identity (Q-CHQ-1)
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.19 register (company 0071).
- **Question:** Is (direction, bank name, cheque number) a sufficient identity, given that banks reuse numbers across accounts?
- **Why:** Duplicate detection and uniqueness.
- **Decisions:** none.
- **Evidence:** VERIFIED(docs/PHASE-3.19.md Q-CHQ-1).
- **Options:** A add the drawer account number (incoming) or own bank account (outgoing) to the identity; B keep, warn on suspected duplicates.
- **Answer:** PROPOSED: A for new rows if 0071 allows without schema change; otherwise B with a uniqueness check in the service (UNVERIFIED which columns 0071 has).
- **ChatGPT review:** RECOMMEND — Recommend stable instrument identity and database-enforced uniqueness scoped to the validated business key; verify 0071 schema before selecting exact design. Service-only checks are insufficient for concurrent duplicate prevention.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: M-3.19 · Responsible: Lead + PO (AUTH). Binding conditions: a different identity (drawer/own account, a bank master or a normalized bank key) needs a forward-fix migration with AUTH; until then the current UNIQUE key stays and spelling variants evade it; no silent duplicates Evidence to close: design + exact-hash authorization
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- **References:** none.
- **Dependencies:** none.

### Q-CASH-005 Re-presentation of a returned incoming cheque (Q-CHQ-2)
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.19 state machine.
- **Question:** After a return, may the same cheque be deposited again, or must a new cheque be received?
- **Why:** Returned is terminal today; re-presentation is common practice.
- **Decisions:** SRS 11.1; OD-13; Cheques row of 2026-12-11 (explicit authorized transitions, no invented statutory rules).
- **Evidence:** VERIFIED(src/backend/Hasm.Infrastructure/Ledger/ChequeStateMachine.cs line 11 "Re-presentation after return is NOT modelled").
- **Options:** A explicit transition Returned to Portfolio with reason and audit, reversing the return entries per policy; B new cheque only.
- **Answer:** PROPOSED: A, configurable per company (default off) until the specialist confirms practice (RP-04).
- **ChatGPT review:** RECOMMEND — Recommend configurable re-presentation default disabled until legal/practice validation; preserve full state history and original identity. No duplicate recognition on re-presentation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: M-3.19 · Responsible: PO + Lead. Binding conditions: configurable, default OFF until legal/practice validation (RP-04, PO approval); no duplicate recognition; forward-fix migration with exact-hash AUTH (Part 2 C4: the log CHECK allows no transition into Portfolio and the log is UNIQUE per (cheque, from state)) Evidence to close: design, AUTH
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- **References:** Syrian Commercial Law cheque provisions (not read: PENDING-EVIDENCE).
- **Dependencies:** Q-CASH-008.

### Q-CASH-006 Outgoing cheques: returned and stop-payment states (Q-CHQ-3)
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.19.
- **Question:** Should issued cheques support "returned by bank" and "stopped/cancelled after issue" with reversing entries?
- **Why:** Outgoing Portfolio goes only to Collected or Cancelled today.
- **Decisions:** SRS 11.1.
- **Evidence:** VERIFIED(docs/PHASE-3.19.md Q-CHQ-3).
- **Options:** add both states / keep.
- **Answer:** PROPOSED: add Returned (bank refused, liability restored) and Stopped (reversal before presentation), each audited with reason.
- **ChatGPT review:** RECOMMEND — Recommend explicit returned/stopped states and reason, with accounting effect derived from prior recognized state. Stop-payment legality and liability treatment require local validation; no automatic extinguishment of debt.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: M-3.19 · Responsible: PO + Spec. Binding conditions: outgoing Returned, a distinct Stopped state and re-presentation (Returned to Portfolio) each need a forward-fix migration changing the rule function, the transition-log CHECK and the forward-only consistency trigger (AUTH); a stop before presentation could map onto the existing outgoing 0 to 5 (Cancelled) without a migration, if the owner and the specialist accept those semantics; accounting effect derived from prior recognized state; no automatic extinguishment of debt; stop-payment legality PROF Evidence to close: design, AUTH
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- **References:** SRS 11.1.
- **Dependencies:** Q-CASH-008.

### Q-CASH-007 Cheque permission codes and policy maker-checker (Q-CHQ-4, Q-CHQ-5)
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.19 management wrapper, policy service.
- **Question:** Which codes (view, register, transition, configure policy) and does a policy version need maker-checker approval?
- **Why:** The services carry no authorization by design; codes are undefined.
- **Decisions:** D-528 ODP-03 C; D-206 (maker-checker for mappings).
- **Evidence:** VERIFIED(docs/PHASE-3.19.md Q-CHQ-4, Q-CHQ-5).
- **Options:** codes per action, branch scope; maker-checker yes/no.
- **Answer:** PROPOSED: `company.cheques.view|register|transition` (branch scope) and `company.chequepolicy.configure|approve` (privileged); policy versions maker-checker like the other mappings.
- **ChatGPT review:** CONDITIONAL — Recommend the existing proposed answer: `company.cheques.view|register|transition` (branch scope) and `company.chequepolicy.configure|approve` (privileged); policy versions maker-checker like the other mappings.. Preserve all exact-head, independent-review, legal/professional and activation prerequisites; no authorization or evidence is asserted.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: M-3.19 · Responsible: PO + Lead. Binding conditions: permission codes = AUTH/catalog change (protected); policy maker-checker; presets Q-ADM-001 Evidence to close: catalog PR, authorization
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- **References:** OD-13.
- **Dependencies:** Q-ADM-001.

### Q-CASH-008 Cheque endorsement (مظهّر)
- **Status:** OPEN · **Class:** LEGAL-REG-RESEARCH · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.19 (state `Endorsed` exists and is refused).
- **Question:** SRS 11.1 lists endorsement "where the system and local rules allow". Is endorsing a received cheque to a supplier allowed, and what entries does it create?
- **Why:** The transition is refused pending R-01.
- **Decisions:** SRS 11.1; D-022.
- **Evidence:** VERIFIED(src/backend/Hasm.Infrastructure/Ledger/ChequeStateMachine.cs lines 6, 10, 27: `Endorsed` refused).
- **Options:** none until evidence.
- **Answer:** OPEN: research Syrian Commercial Law cheque endorsement articles (RP-04); refusal stays.
- **ChatGPT review:** OPEN — Syrian Commercial Law 33/2007 arts 362–366 text reproduced in WIPO Lex and other sources supports endorsement of eligible cheques and restrictions on not-to-order/partial endorsements. Source https://www.bunud.ai/sy/laws/commercial-law ; WIPO Lex law text previously recorded as L-1. Recommend controlled supplier endorsement workflow only after specialist verifies current law, recourse and contingent liability treatment. Keep refused until reviewed state machine, journal examples and tests; never assume endorsement extinguishes liability.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: implementation · Needed at: M-3.19 · Responsible: Spec + PO. Binding conditions: refusal stays; never assume endorsement extinguishes liability; Spec verification of current law, recourse, contingent liability Evidence to close: specialist ruling
- **Final resolution (PO 2026-12-14/15, D-637):** Cheque endorsement retained in the approved functional scope; only supported safe foundations (data, state, audit) are implemented; no unsupported posting and no activation. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- **References:** R-01; Commercial Law 33/2007 (L-1 read for books only).
- **Dependencies:** Q-ACC-016.

### Q-CASH-009 Cheque intermediate accounts and entries per state
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.19 entries.
- **Question:** Which accounts receive entries at receipt, deposit, collection and return?
- **Why:** Entries slice.
- **Decisions:** OD-13 (per-company configurable policy, default account set; no legislation hard-coded); Cheques row of 2026-12-11.
- **Evidence:** VERIFIED(docs/ROADMAP.md OD-13).
- **Options:** n/a (answered).
- **Answer:** APPROVED: per-company policy validated against the chart; the default set reuses the chart-template cheque accounts.
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: M-3.19 · Responsible: Lead. Binding conditions: n/a Evidence to close: n/a
- **References:** SRS 11.2.
- **Dependencies:** Q-CASH-007.

### Q-CASH-010 Bank reconciliation closing rule (N-320-3)
- **Status:** PROPOSED · **Class:** ACCT-RESEARCH · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-2 [WS-OPS]
- **Phase/task:** 3.20 close/decide (no close route today); V-37.
- **Question:** May a reconciliation session close while book items are outstanding (uncleared cheques, deposits in transit) as long as statement balance equals book balance adjusted by the listed outstanding items exactly? Must a non-zero unexplained difference block?
- **Why:** The manager does not require a zero difference; tolerance is zero by D-572, but outstanding items are normal.
- **Decisions:** D-572 (zero tolerance, no write-off, closer differs from reviewer); B-Q1/B-Q2 of 2026-12-11.
- **Evidence:** VERIFIED(docs/evidence/lw-m3/NEEDS.md N-320-3); VERIFIED(docs/DECISIONS.md D-572).
- **Options:** A close allowed when the adjusted difference is exactly zero; outstanding items carried to the next session; B require every line matched; C allow an acknowledged difference.
- **Answer:** PROPOSED: A (standard reconciliation; C contradicts zero tolerance).
- **ChatGPT review:** CONDITIONAL — Recommend zero unexplained reconciliation difference, documented outstanding items may remain if independently reviewed; no automatic posting/write-off. Specialist confirms treatment.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: M-3.20 · Responsible: Lead + Spec. Binding conditions: zero unexplained difference; outstanding items independently reviewed; no auto posting/write-off; Spec confirms Evidence to close: design, tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- **References:** SRS 11.3-11.4.
- **Dependencies:** Q-CASH-012.

### Q-CASH-011 Statement source store for imported bank files (N-320-4) and MT940/CAMT raw records (N-320-2)
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-OPS]
- **Phase/task:** 3.20 import (answers 501 today).
- **Question:** Where are original statement bytes retained (V-36 condition 2), and how is a per-line raw record kept for MT940/CAMT.053?
- **Why:** Import is disabled until a durable store exists.
- **Decisions:** D-587 (B.8 conditions: hash and retain original bytes); 0074/3.20(c) of 2026-12-11 (CSV/XLSX first).
- **Evidence:** VERIFIED(docs/evidence/lw-m3/NEEDS.md N-320-2, N-320-4); VERIFIED(docs/VERIFICATION-BACKLOG.md V-36).
- **Options:** A store as an encrypted company file under the attachment storage (same key management, retention per D-221), hash in the session row; B database blob.
- **Answer:** PROPOSED: A; MT940/CAMT parsers keep the raw record text (no fabricated evidence) when those adapters are built later.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: A; MT940/CAMT parsers keep the raw record text (no fabricated evidence) when those adapters are built later.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: M-3.20 · Responsible: Lead. Binding conditions: retain hash + original bytes; encrypted storage per D-221 Evidence to close: tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** D-221.
- **Dependencies:** Q-SEC-007.

### Q-CASH-012 Correction of a reviewed reconciliation (V-37)
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-OPS]
- **Phase/task:** 3.20; 0074 activation.
- **Question:** How is a reviewed session with a found problem corrected without forced closure?
- **Why:** The owner withdrew the "close and correct next session" fallback.
- **Decisions:** D-587; V-36 condition 4.
- **Evidence:** VERIFIED(docs/VERIFICATION-BACKLOG.md V-37).
- **Options:** A reject-to-matching state with reason, independent re-review, append-only history; B reopen of closed sessions (forbidden: closed reconciliations immutable).
- **Answer:** PROPOSED: A, separately designed and reviewed, plus any migration authorization; scenario disabled until then.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: A, separately designed and reviewed, plus any migration authorization; scenario disabled until then.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: activation · Needed at: M-3.20 · Responsible: Lead (Opus). Binding conditions: own design + migration AUTH; scenario disabled until then Evidence to close: design
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later activation gate stays tracked separately.
- **References:** D-572 (closed immutable).
- **Dependencies:** Q-ADM-010.

### Q-CASH-013 Bank charges and new FX differences found during reconciliation
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-OPS]
- **Phase/task:** 3.20 adjustments.
- **Question:** SRS 11.4 requires a separate adjustment document under approvals. Which document: a payment voucher drafted from the statement line, or a journal?
- **Why:** No adjustment document exists; no automatic write-off allowed.
- **Decisions:** SRS 11.4; D-572.
- **Evidence:** VERIFIED(docs/SRS.md 11.4).
- **Options:** A draft cash payment/receipt voucher linked to the statement line, normal approval; B draft manual journal.
- **Answer:** PROPOSED: A (voucher approval path and cash rules apply; the match then links the approved voucher).
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: A (voucher approval path and cash rules apply; the match then links the approved voucher).. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: M-3.20 · Responsible: Lead. Binding conditions: SPLIT: (a) bank charges: ACCEPTED-RECOMMENDED, voucher approval path; (b) FX differences: OPEN, pending 3.18 (Q-FX); the FX-difference half of SRS 11 bullet 4 (`SRS.md:102`) is unresolved Evidence to close: design
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- **References:** SRS 11.4.
- **Dependencies:** Q-ACC-001.

### Q-CASH-014 Reconciliation activation (0074) and LW-M12 reconciliation permissions
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-OPS] · **DP:** DP-02
- **Phase/task:** 3.20 (API without close wired by #802).
- **Question:** Presets for `company.reconciliation.{import,match,review,acknowledge}` and the activation instruction of 0074 once V-36 conditions 1-3 are enforced in code (V-57).
- **Why:** Nobody holds the codes; conditions 1-3 are caller-supplied today.
- **Decisions:** D-587 (0074 authorized at rev5, inert); D-572; D-630.
- **Evidence:** VERIFIED(docs/VERIFICATION-BACKLOG.md V-36, V-57).
- **Options:** presets per DP-02 A/B/C.
- **Answer:** PROPOSED: dedicated presets (DP-02 A), review/acknowledge privileged; activation only after V-57 is fixed.
- **ChatGPT review:** CONDITIONAL — Recommend the existing proposed answer: dedicated presets (DP-02 A), review/acknowledge privileged; activation only after V-57 is fixed.. Preserve all exact-head, independent-review, legal/professional and activation prerequisites; no authorization or evidence is asserted.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: M-3.20 · Responsible: PO + Lead. Binding conditions: dedicated presets, review/acknowledge privileged; activation only after V-57 fixed; 0074 activation by owner instruction Evidence to close: V-57 fix, activation instruction
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- **References:** docs/owner-requests/LW-M12-OWNER-REQUESTS.md.
- **Dependencies:** Q-ADM-001.
## FX: foreign currency

### Q-FX-001 Clearing of FX rounding residuals (Q-FX-1)
- **Status:** APPROVED · **Class:** ACCT-RESEARCH · **PO approval:** N · **Blocks:** activation · **Batch:** BATCH-1 [WS-FX]
- **Phase/task:** 3.18 (e)/(f); OR-20.
- **Question:** How is a base remainder at zero foreign balance (or at an unchanged rate) cleared?
- **Why:** D-459 blocks year end meanwhile.
- **Decisions:** Q-FX-1 of 2026-12-11 (design a dedicated mapped rounding-residual correction, maker-checker, reason, audit, never FX gain/loss; activation and guard replacement pending evidence and exact authorization).
- **Evidence:** VERIFIED(docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md row Q-FX-1). FINDING: docs/PHASE-3.18.md still says "owner-reserved (Q-FX-1)"; the progress audit 9.3 already noted Q-FX was decided.
- **Options:** n/a (direction answered).
- **Answer:** APPROVED (direction). Open owner acts: exact authorization of the year-end guard replacement (Q-FX-011); tax effect PENDING-EVIDENCE.
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: activation · Needed at: ACT · Responsible: Cloud (implementation). Binding conditions: Original implementation/authorization conditions in the entry stay binding Evidence to close: n/a for the decision; implementation evidence per entry
- **References:** IAS 21.28 (EVIDENCE READ); OR-20.
- **Dependencies:** Q-FX-011, Q-ACC-015.

### Q-FX-002 Exchange-rate sources and rate types (Q-FX-2)
- **Status:** APPROVED · **Class:** LEGAL-REG-RESEARCH · **PO approval:** N · **Blocks:** validation · **Batch:** BATCH-1 [WS-FX]
- **Phase/task:** 3.18 (c) rate source and closing confirmation (exact SQL needed).
- **Question:** One rate per currency and date, or several rate types; which source is legally required?
- **Why:** Remeasurement needs the closing-rate rule.
- **Decisions:** Q-FX-2 of 2026-12-11 (configurable auditable rate sources/types; record the applicable rate; never invent the Syrian legal source or auto-pick a rate).
- **Evidence:** VERIFIED(docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md row Q-FX-2). FINDING: docs/PHASE-3.18.md F10 still describes "R1 holds ONE rate" as the default and Q-FX-2 as open; the 3.18 (c) design must follow the decided configurable rate types.
- **Options:** n/a (direction answered).
- **Answer:** APPROVED (configurable rate types); the legally required source for Syrian entities remains PENDING-EVIDENCE (RP-06).
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: validation · Needed at: REL (rate source evidence) · Responsible: Cloud (implementation). Binding conditions: Original implementation/authorization conditions in the entry stay binding Evidence to close: n/a for the decision; implementation evidence per entry
- **Owner decision (2026-12-14):** D9: Prepare the consolidated professional accounting and legal research package; actual specialist engagement, legal applicability confirmation and professional sign-off remain outstanding and must not be marked complete; unaffected implementation continues. (recorded once in D-634 and `OWNER-DECISIONS-OUTSTANDING.md`; nothing here authorizes exact SQL, activation, spending or sign-off.)
- **References:** IAS 21.8, 21.26.
- **Dependencies:** Q-FX-003, Q-FX-006.

### Q-FX-003 Hyperinflation (IAS 29) and the Syrian pound
- **Status:** OPEN · **Class:** PROFESSIONAL-VALIDATION/EXTERNAL-EVIDENCE · **PO approval:** Y · **Blocks:** release · **Batch:** BATCH-1 [WS-FX]
- **Phase/task:** 3.18 docs; Q-FX-3.
- **Question:** Is the Syrian pound a hyperinflationary currency under IAS 29 indicators for entities that apply IFRS, and if so, what does Release 1 do (refuse, disclose a gap, or support restatement)?
- **Why:** Q-FX-3 says IAS 29 must not be permanently excluded without an applicability evaluation; the target market's functional currency makes this material.
- **Decisions:** Q-FX-3 of 2026-12-11 (classified supported/unsupported with documented gaps, fail closed; IAS 29 not excluded without evaluation); AR-42.
- **Evidence:** VERIFIED(docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md row Q-FX-3). UNVERIFIED: any inflation data or professional view (none in the repository).
- **Options:** A evaluate now with the specialist; until then unsupported and disclosed; B support IAS 29 restatement in Release 1 (large scope).
- **Answer:** OPEN: research and specialist view (RP-07); interim: unsupported, fail closed, disclosed.
- **ChatGPT review:** OPEN — Do not treat as optional risk: Deloitte IAS Plus October 2026-based assessment lists Syria as widely considered hyperinflationary for periods ending on/after 31 Dec 2026; https://www.iasplus.com/en-gb/resources/topics/hyperinflationary-economies . IAS 29 applies when functional currency is hyperinflationary, with quantitative and qualitative indicators: https://www.ifrs.org/issued-standards/list-of-standards/ias-29-financial-reporting-in-hyperinflationary-economies/ . Recommend explicit Release 1 applicability assessment, documented unsupported status where restatement unavailable, and no IFRS-compliant statement claims for affected entities. Specialist determines effective applicability and index source; owner decides whether to add full restatement or restrict market scope.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: release · Needed at: REL · Responsible: Specialist (RP-07), Owner (scope), Cloud (assessment note). Binding conditions: Release-1 applicability assessment mandatory; unsupported status disclosed and fail closed; NO IFRS-compliant-statement claim for affected entities; specialist decides applicability and index source; owner decides full restatement scope vs market restriction Evidence to close: Specialist applicability determination + owner scope decision
- **Final resolution (PO 2026-12-14/15, D-637):** Approved D2 policy preserved (Release 1 continues with the documented IAS 29 limitations); no hyperinflation restatement is implemented or claimed. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- **Owner decision (2026-12-14):** D2: Continue Release 1 with documented IAS 29 limitations; obtain specialist confirmation of applicability and authoritative index sources; no unsupported IFRS compliance claims; unrelated development continues. (recorded once in D-634 and `OWNER-DECISIONS-OUTSTANDING.md`; nothing here authorizes exact SQL, activation, spending or sign-off.)
- **References:** IAS 29 paras 3-4 indicators (not read); IAS 21.42-43.
- **Dependencies:** Q-ACC-016, Q-ACC-017.

### Q-FX-004 Remeasurement basis: reversal on the next day versus cumulative delta
- **Status:** PROPOSED · **Class:** ACCT-RESEARCH · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-FX]
- **Phase/task:** 3.18 (e) period-end remeasurement.
- **Question:** Is the period-end remeasurement of monetary items posted and automatically reversed on the first day of the next period, or posted as the delta between the new closing value and the previous carrying value?
- **Why:** The arithmetic library chooses no basis (open question 1 of docs/PHASE-3.18-OPEN-QUESTIONS.md).
- **Decisions:** D-527 ODP-20 (IAS 21 monetary retranslation in 3.18).
- **Evidence:** VERIFIED(docs/PHASE-3.18-OPEN-QUESTIONS.md item 1).
- **Options:** A delta to a tracked carrying value per account and currency (no reversal entries); B post and auto-reverse.
- **Answer:** PROPOSED: A (realized differences at settlement use the tracked carrying value, matching the F4 worked example of docs/PHASE-3.18.md); B doubles entries and complicates settlement.
- **ChatGPT review:** CONDITIONAL — Recommend the existing proposed answer: A (realized differences at settlement use the tracked carrying value, matching the F4 worked example of docs/PHASE-3.18.md); B doubles entries and complicates settlement.. Preserve all exact-head, independent-review, legal/professional and activation prerequisites; no authorization or evidence is asserted.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: ACT · Responsible: Cloud, Owner (if SQL). Binding conditions: Exact authorization of any migration; independent accounting review Evidence to close: Review record
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- **References:** IAS 21.23, 21.28 (EVIDENCE READ).
- **Dependencies:** Q-FX-005.

### Q-FX-005 Monetary versus non-monetary classification source
- **Status:** PROPOSED · **Class:** ACCT-RESEARCH · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-FX]
- **Phase/task:** 3.18 (e).
- **Question:** Where does the system learn that an account holds monetary items (retranslated) or non-monetary ones (historical rate)?
- **Why:** Open question 2 of the 3.18 open-questions file; no classification exists.
- **Decisions:** none.
- **Evidence:** VERIFIED(docs/PHASE-3.18-OPEN-QUESTIONS.md item 2).
- **Options:** A an explicit account attribute set in the chart, defaulted by account type (cash, bank, receivables, payables monetary; inventory, prepayments for goods, advances received for goods non-monetary), change audited and blocked after foreign postings; B inferred at run time.
- **Answer:** PROPOSED: A.
- **ChatGPT review:** CONDITIONAL — Recommend the existing proposed answer: A.. Preserve all exact-head, independent-review, legal/professional and activation prerequisites; no authorization or evidence is asserted.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: IMPL · Responsible: Cloud. Binding conditions: Classification source reviewed independently before activation Evidence to close: Review record
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- **References:** IAS 21.16 (definition, not recorded as read).
- **Dependencies:** Q-FX-004, Q-AR-003.

### Q-FX-006 Lack of exchangeability and multiple official rates
- **Status:** OPEN · **Class:** ACCT-RESEARCH · **PO approval:** Y · **Blocks:** validation · **Batch:** BATCH-1 [WS-FX]
- **Phase/task:** 3.18 (c).
- **Question:** If the market has several rates or a currency is not exchangeable (IAS 21 amendment on lack of exchangeability), which rate does a company use and how is it evidenced?
- **Why:** Open question 3 of the 3.18 file; Q-FX-2 forbids auto-picking a rate.
- **Decisions:** Q-FX-2 of 2026-12-11.
- **Evidence:** VERIFIED(docs/PHASE-3.18-OPEN-QUESTIONS.md item 3).
- **Options:** none until the specialist view.
- **Answer:** OPEN: the configurable rate type and evidence fields of Q-FX-002 hold the user's choice; the estimation rule is a specialist question (RP-06).
- **ChatGPT review:** OPEN — Recommend configurable documented rate types, exchangeability assessment and approved estimated spot rate where IAS 21 requires it; no invented rate or automatic selection among official/parallel rates. IASB amendment effective annual periods beginning 1 Jan 2025: https://www.ifrs.org/news-and-events/news/2023/08/iasb-sets-out-accounting-requirements-for-when-currency-not-exchangeable/ . Local legally acceptable sources and estimation method still pending specialist; fail closed if evidence insufficient.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: validation · Needed at: REL · Responsible: Specialist (RP-06), Owner. Binding conditions: Configurable documented rate type + exchangeability assessment; estimated spot rate only where IAS 21 requires and approved; no invented/automatic rate; fail closed on insufficient evidence Evidence to close: Specialist estimation rule + legal rate-source evidence
- **Final resolution (PO 2026-12-14/15, D-637):** Documented, effective-dated, approved exchange-rate sources; where exchangeability is lacking the operation fails closed until a methodology is verified. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- **Owner decision (2026-12-14):** D9: Prepare the consolidated professional accounting and legal research package; actual specialist engagement, legal applicability confirmation and professional sign-off remain outstanding and must not be marked complete; unaffected implementation continues. (recorded once in D-634 and `OWNER-DECISIONS-OUTSTANDING.md`; nothing here authorizes exact SQL, activation, spending or sign-off.)
- **References:** IAS 21.19A-19F (2023 amendment; not read).
- **Dependencies:** Q-FX-002.

### Q-FX-007 Realized differences on partial settlements
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-FX]
- **Phase/task:** 3.18 (d); 3.17 settlement (Q-R5 refuses until 3.18).
- **Question:** Release proportionally on intermediate settlements and the exact remainder on the final one?
- **Why:** Needed for 3.17 B-slices in foreign currency.
- **Decisions:** P10 of 2026-12-11 (no equal-rate requirement; never hide differences by tolerance).
- **Evidence:** VERIFIED(docs/PHASE-3.18.md F4 worked example; `FxDifferenceArithmetic` exists, unwired).
- **Options:** as the plan / other.
- **Answer:** PROPOSED: as the plan (proportional release half away from zero, exact final residual, residual at an unchanged rate is a rounding residual per Q-FX-001).
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: as the plan (proportional release half away from zero, exact final residual, residual at an unchanged rate is a rounding residual per Q-FX-001).. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: IMPL · Responsible: Cloud (lead, D-048). Binding conditions: Lead confirms compatibility with current code before implementation Evidence to close: Tests and review record at implementation
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** IAS 21.28.
- **Dependencies:** Q-FX-001.

### Q-FX-008 Mixed-currency aggregation and presentation currency (3.24)
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** both [WS-FX]
- **Phase/task:** 3.24 mixed currency (refused today); 3.18 F13.
- **Question:** Which rates convert another company's figures into the presentation currency of an aggregation report?
- **Why:** Mixed currency is refused fail closed.
- **Decisions:** D-217 (aggregation, never consolidation); Q-FX-3.
- **Evidence:** VERIFIED(docs/PHASE-3.18.md F13).
- **Options:** A closing rate for balances, period average or transaction rate for income/expense, difference shown separately, labelled aggregation; B closing rate for everything.
- **Answer:** PROPOSED: A as F13 states.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: A as F13 states.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: IMPL · Responsible: Cloud (lead, D-048). Binding conditions: Lead confirms compatibility with current code before implementation Evidence to close: Tests and review record at implementation
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** IAS 21.39-40 (EVIDENCE READ).
- **Dependencies:** Q-FX-002.

### Q-FX-009 Manual rate override and rate validation
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-FX]
- **Phase/task:** 3.1x currencies (live); D-556.
- **Question:** May a user override the dated rate?
- **Why:** Reference.
- **Decisions:** SRS 5.7; D-011; D-556.
- **Evidence:** VERIFIED(docs/SRS.md 5.7; docs/DECISIONS.md D-556 title).
- **Options:** n/a (answered).
- **Answer:** APPROVED: with permission, reason and audit; central validator live.
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: per entry · Responsible: Cloud (implementation). Binding conditions: Original implementation/authorization conditions in the entry stay binding Evidence to close: n/a for the decision; implementation evidence per entry
- **References:** docs/FX-RATE-VALIDATION-AUDIT.md.
- **Dependencies:** none.

### Q-FX-010 Base currency change after data exists
- **Status:** APPROVED · **Class:** TECH · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-FX]
- **Phase/task:** company configuration.
- **Question:** May the base currency change once postings exist?
- **Why:** Reference.
- **Decisions:** D-456.
- **Evidence:** VERIFIED(docs/DECISIONS.md D-456 title "refused while ...").
- **Options:** n/a (answered).
- **Answer:** APPROVED: refused.
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: per entry · Responsible: Cloud (implementation). Binding conditions: Original implementation/authorization conditions in the entry stay binding Evidence to close: n/a for the decision; implementation evidence per entry
- **References:** none.
- **Dependencies:** none.

### Q-FX-011 Replacement of the year-end foreign-balance guard (3.18 f)
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-FX]
- **Phase/task:** 3.18 (f) year end and carry-forward.
- **Question:** Authorize the exact guard diff (and any Class B migration) that replaces the D-459 check once remeasurement and residual clearing exist.
- **Why:** Marked AUTH in the 3.18 plan.
- **Decisions:** D-459; Q-FX-1 of 2026-12-11.
- **Evidence:** VERIFIED(docs/PHASE-3.18.md row (f) "AUTH for the guard diff").
- **Options:** authorize / keep D-459.
- **Answer:** PROPOSED: authorize after Opus review and database-safety review of the exact diff.
- **ChatGPT review:** CONDITIONAL — Recommend the existing proposed answer: authorize after Opus review and database-safety review of the exact diff.. Preserve all exact-head, independent-review, legal/professional and activation prerequisites; no authorization or evidence is asserted.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: ACT · Responsible: Owner, Cloud. Binding conditions: Exact-diff authorization after Opus accounting and database-safety review; none granted Evidence to close: Owner exact-hash instruction
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- **References:** IAS 21.23.
- **Dependencies:** Q-FX-001, Q-FX-004.

## TAX: taxes and rounding

### Q-TAX-001 Syrian indirect-tax regime applicable to sales and purchases (R-04)
- **Status:** OPEN · **Class:** LEGAL-REG-RESEARCH · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.13 S4d-7 tax wiring; 3.15 E-2; 3.16 taxed sales; 3.23 tax report.
- **Question:** Which indirect taxes or fees apply (for example the consumption spending fee), with which taxable event, base (net of discounts or not), inclusive pricing, rates by category and effective dates?
- **Why:** Taxed commercial documents stay Pending/refused until evidence exists (OR-10, OR-19, D-602); SRS 6.4 defers national e-invoicing but the engine still needs the rules a company must configure.
- **Decisions:** SRS 6; D-012; D-602; D-529 ODP-09, ODP-11; OR-10, OR-19.
- **Evidence:** VERIFIED(docs/ACCOUNTING-EXTERNAL-RESEARCH-REQUESTS.md R-04, hosts refused).
- **Options:** none until evidence.
- **Answer:** OPEN: research R-04 (RP-02). Note: the engine is rule-configurable (SRS 6.1); HASM must not ship invented rates (V-44).
- **ChatGPT review:** OPEN — Source lead: Ministry of Finance updated implementing instructions for consumption expenditure Decree 11/2015 as amended by Law 15/2024, announced 1 July 2026: https://sana.sy/economy/2515968/ . This announcement is not the complete operative text/rate schedule. Obtain current instruments, category rates, tax point, base, exemptions, e-invoicing applicability and effective dates; keep configurable engine and no invented default. Tax activation remains blocked until verified.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: activation · Needed at: ACT · Responsible: Owner (obtain texts), Specialist. Binding conditions: Tax activation blocked until operative instruments verified; no default rates; no invented citation Evidence to close: Operative instruments (rates, tax point, base, exemptions, e-invoicing applicability, effective dates) + specialist view
- **Final resolution (PO 2026-12-14/15, D-637):** Configurable, effective-dated tax rules; no statutory rate or legal claim is invented or shipped as fact. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- **Owner decision (2026-12-14):** D9: Prepare the consolidated professional accounting and legal research package; actual specialist engagement, legal applicability confirmation and professional sign-off remain outstanding and must not be marked complete; unaffected implementation continues. (recorded once in D-634 and `OWNER-DECISIONS-OUTSTANDING.md`; nothing here authorizes exact SQL, activation, spending or sign-off.)
- **References:** R-04, R-05.
- **Dependencies:** Q-TAX-002, Q-PUR-008.

### Q-TAX-002 Tax rounding rule (per line or per document, increment)
- **Status:** OPEN · **Class:** LEGAL-REG-RESEARCH · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.10 tax engine (live), 3.13 partial invoicing (D-204 "configured tax rounding method").
- **Question:** Does Syrian practice or law prescribe line-level or document-level rounding of tax, and an increment?
- **Why:** P1-10 tax rounding PENDING-EVIDENCE; D-457 refuses early on pricing/tax net mismatch.
- **Decisions:** P1-10 (OWNER-DIRECTION, tax rounding per verified rules); D-204; D-457.
- **Evidence:** VERIFIED(docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md P1-10, OR-19).
- **Options:** configurable per company (line / document, increment) once the legal default is known.
- **Answer:** OPEN: keep configurable modes with no claimed legal default; research R-04.
- **ChatGPT review:** OPEN — Recommend configurable line/document rounding and currency increment, effective-dated and sealed in each transaction; no Syrian default until operative instructions verified. Test inclusive/exclusive discounts, partial invoices, credit notes and exact cumulative residuals. Same source lead as Q-TAX-001, not proof of rounding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: activation · Needed at: ACT · Responsible: Owner, Specialist. Binding conditions: Configurable, effective-dated, sealed per transaction; no claimed legal default Evidence to close: Operative rule + exact tests
- **Final resolution (PO 2026-12-14/15, D-637):** Deterministic configurable rounding under the approved tax policy (per line or per document, configurable increment); statutory confirmation where required. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- **Owner decision (2026-12-14):** D9: Prepare the consolidated professional accounting and legal research package; actual specialist engagement, legal applicability confirmation and professional sign-off remain outstanding and must not be marked complete; unaffected implementation continues. (recorded once in D-634 and `OWNER-DECISIONS-OUTSTANDING.md`; nothing here authorizes exact SQL, activation, spending or sign-off.)
- **References:** R-04.
- **Dependencies:** Q-TAX-001, Q-ACC-015.

### Q-TAX-003 Tax-inclusive prices: back-calculation and discount interaction
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.10/3.11 (live), 3.16 B2.
- **Question:** For inclusive prices, is the net derived per line before discounts or after, and how is the residual of back-calculation handled so that pricing, tax and posting agree (no silent disagreement, P1-10)?
- **Why:** D-457 refuses mismatches; inclusive sales are common.
- **Decisions:** P1-10; D-457; OD-8 (net sales from the snapshot).
- **Evidence:** VERIFIED(docs/DECISIONS.md D-457 example qty 3 x 0.835).
- **Options:** A discount first, then extract tax from the discounted inclusive amount, gross fixed and tax = gross - round(net); B extract tax first.
- **Answer:** PROPOSED: A (the customer-facing gross never changes); keep the early refusal for unrepresentable cases.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: A (the customer-facing gross never changes); keep the early refusal for unrepresentable cases.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: IMPL · Responsible: Cloud (lead, D-048). Binding conditions: Lead confirms compatibility with current code before implementation Evidence to close: Tests and review record at implementation
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** OR-19.
- **Dependencies:** Q-TAX-002.

### Q-TAX-004 Withholding tax on payments
- **Status:** PROPOSED · **Class:** LEGAL-REG-RESEARCH · **PO approval:** Y · **Blocks:** none · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** none (3.16 lists withholding as "no approved source").
- **Question:** Is income-tax withholding on supplier payments part of Release 1?
- **Why:** Not in the SRS; Syrian income tax law may require it for some payees.
- **Decisions:** SRS 6.4 (national compliance as future localization modules).
- **Evidence:** VERIFIED(docs/PHASE-3.16.md out-of-scope list "withholding tax and customs (no approved source)").
- **Options:** in scope / out of scope with extension point.
- **Answer:** PROPOSED: out of Release 1 (localization module later); research R-05 to know what is excluded.
- **ChatGPT review:** CONDITIONAL — Recommend no automatic withholding module in Release 1 only as an explicit scope limitation. Confirm applicable obligations by entity and transaction before market release; do not imply absence of withholding or enable incorrect postings.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: none · Needed at: REL · Responsible: Owner (scope statement), Specialist. Binding conditions: Explicit scope limitation only; do not imply absence of withholding; no incorrect postings; confirm obligations before market release Evidence to close: Research R-05 result or documented exclusion in release notes
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the none gate (table E) is outstanding.
- **Owner decision (2026-12-14):** D9: Prepare the consolidated professional accounting and legal research package; actual specialist engagement, legal applicability confirmation and professional sign-off remain outstanding and must not be marked complete; unaffected implementation continues. (recorded once in D-634 and `OWNER-DECISIONS-OUTSTANDING.md`; nothing here authorizes exact SQL, activation, spending or sign-off.)
- **References:** Income Tax Law 24/2003 (L-2 read for accounting rules only).
- **Dependencies:** Q-TAX-001.

### Q-TAX-005 Explicit tax categories and the CHECK replacement of company 0022
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** A-2b (D-520); ODP-11.
- **Question:** Authorize the exact protected CHECK replacement when presented.
- **Why:** Direction approved without Syrian definitions.
- **Decisions:** D-529 ODP-11 (B as direction); D-520.
- **Evidence:** VERIFIED(docs/DECISIONS.md D-529, D-520 title).
- **Options:** authorize / change.
- **Answer:** PROPOSED: authorize after review.
- **ChatGPT review:** CONDITIONAL — Recommend the existing proposed answer: authorize after review.. Preserve all exact-head, independent-review, legal/professional and activation prerequisites; no authorization or evidence is asserted.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: IMPL · Responsible: Owner, Cloud. Binding conditions: Exact-hash authorization after review; none given Evidence to close: Owner exact-hash instruction
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- **References:** none.
- **Dependencies:** Q-TAX-006, Q-ADM-010.

### Q-TAX-006 Separate tax migration and second guard replacement for S4d-7
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.13 S4d-7 (OR-10).
- **Question:** Authorize the tax migration and the second replacement of `f_8b49ace7` when presented.
- **Why:** Taxed documents stay Pending until then.
- **Decisions:** D-529 ODP-09 (A/A; no advance authorization).
- **Evidence:** VERIFIED(docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md OR-10).
- **Options:** authorize / change.
- **Answer:** PROPOSED: authorize after 5k (Q-CDF-006) and after the tax evidence of Q-TAX-001.
- **ChatGPT review:** CONDITIONAL — Recommend the existing proposed answer: authorize after 5k (Q-CDF-006) and after the tax evidence of Q-TAX-001.. Preserve all exact-head, independent-review, legal/professional and activation prerequisites; no authorization or evidence is asserted.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: ACT · Responsible: Owner, Cloud. Binding conditions: Authorize only after 5k (Q-CDF-006) and Q-TAX-001 evidence Evidence to close: Owner exact-hash instruction
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- **References:** OR-10.
- **Dependencies:** Q-CDF-006, Q-TAX-001.

### Q-TAX-007 Tax report: statutory or analytical
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-RPT]
- **Phase/task:** 3.23 tax report.
- **Question:** Are returns netted against invoices and is the report statutory?
- **Why:** Reference.
- **Decisions:** P7 of 2026-12-11 (invoices and returns separately, labelled non-statutory until jurisdiction evidence).
- **Evidence:** VERIFIED(docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md P7).
- **Options:** n/a (answered).
- **Answer:** APPROVED.
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: per entry · Responsible: Cloud (implementation). Binding conditions: Original implementation/authorization conditions in the entry stay binding Evidence to close: n/a for the decision; implementation evidence per entry
- **References:** IFRS 15 B20-B27 for financial statements.
- **Dependencies:** none.

### Q-TAX-008 Missing tax rule, snapshot immutability and e-invoicing
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.10 (live).
- **Question:** What happens when no tax rule applies; may old invoices be recomputed; is e-invoicing in scope?
- **Why:** Reference.
- **Decisions:** P1-9, D-520 (missing or expired rule refused); SRS 6.3; SRS 1 and 6.4 (e-invoicing out of scope).
- **Evidence:** VERIFIED(docs/SRS.md 6.3-6.4; docs/DECISIONS.md D-520 title).
- **Options:** n/a (answered).
- **Answer:** APPROVED: refuse; immutable snapshot; e-invoicing excluded.
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: per entry · Responsible: Cloud (implementation). Binding conditions: Original implementation/authorization conditions in the entry stay binding Evidence to close: n/a for the decision; implementation evidence per entry
- **References:** SRS 6.
- **Dependencies:** none.
## RPT: reporting and exports

### Q-RPT-001 Mandatory Release 1 report list
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** both [WS-RPT]
- **Phase/task:** 3.3, 3.8E, 3.14 S5, 3.17, 3.23, LW-M6, LW-M14.
- **Question:** Which reports are mandatory?
- **Why:** Acceptance A/J and traceability.
- **Decisions:** SRS 13.1; REPORTING-REQUIREMENTS sections 1 and 3A (reports 1-12, owner checklist binding); OD-5..OD-9.
- **Evidence:** VERIFIED(docs/REPORTING-REQUIREMENTS.md sections 1, 3A).
- **Options:** n/a (answered).
- **Answer:** APPROVED: the twelve requirement groups of REPORTING-REQUIREMENTS plus the SRS 13.1 families (tax, banks, cheques, branches, cost centres). Traceability refresh (audit B-43) is TECH.
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: per entry · Responsible: Cloud (implementation). Binding conditions: Original implementation/authorization conditions in the entry stay binding Evidence to close: n/a for the decision; implementation evidence per entry
- **References:** SRS 13.1-13.2.
- **Dependencies:** Q-RPT-002.

### Q-RPT-002 Net-profit report with expense allocation
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** none · **Batch:** BATCH-1 [WS-RPT]
- **Phase/task:** 3.23 (REPORTING-REQUIREMENTS section 5 item 7).
- **Question:** Is a net-profit report (beyond gross profitability report 7) wanted, which requires an owner-approved expense-allocation method?
- **Why:** Unresolved detail recorded for implementation time.
- **Decisions:** none.
- **Evidence:** VERIFIED(docs/REPORTING-REQUIREMENTS.md section 5 item 7).
- **Options:** not in Release 1 / in Release 1 with an approved allocation method.
- **Answer:** PROPOSED: not in Release 1; report 7 shows gross profitability only; the P&L by cost centre covers net results where costs are posted to cost centres.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: not in Release 1; report 7 shows gross profitability only; the P&L by cost centre covers net results where costs are posted to cost centres.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: none · Needed at: IMPL · Responsible: Owner (confirmation) + Cloud. Binding conditions: Lead confirms compatibility with current code before implementation Evidence to close: Tests and review record at implementation
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later none gate stays tracked separately.
- **References:** none.
- **Dependencies:** none.

### Q-RPT-003 LW-M14 export and view permission codes
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-RPT] · **DP:** DP-01
- **Phase/task:** LW-M14 wiring (V-85, V-86).
- **Question:** Per code (`company.documentreports.export`, `company.reconciliation.export`, `company.stocktracking.export`, `company.numbering.export`, `company.allocations.view`, optional `company.commercialdocs.flow`, optional per-family print codes): new, keep the temporary existing rule, or drop; privileged or not.
- **Why:** Eight route groups stay unmapped.
- **Decisions:** D-254; D-528 ODP-03 C; D-096.
- **Evidence:** VERIFIED(docs/VERIFICATION-BACKLOG.md V-85, V-86).
- **Options:** per DP-01.
- **Answer:** PROPOSED: dedicated codes in no existing preset, `stocktracking.export` privileged, per-family print codes not created now; placed in the operational presets of Q-ADM-001.
- **ChatGPT review:** CONDITIONAL — Recommend the existing proposed answer: dedicated codes in no existing preset, `stocktracking.export` privileged, per-family print codes not created now; placed in the operational presets of Q-ADM-001.. Preserve all exact-head, independent-review, legal/professional and activation prerequisites; no authorization or evidence is asserted.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: ACT · Responsible: Cloud (codes), Owner (preset grant). Binding conditions: Codes: lead (D-048), catalogue-only, privileged (stocktracking.export), in no existing preset; preset placement: D-254 exact-hash authorization (owner) Evidence to close: Owner exact-hash authorization of the preset placement only
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- **References:** D-339, D-355 (export permission precedent).
- **Dependencies:** Q-ADM-001.

### Q-RPT-004 LW-M12 presets (print templates, reconciliation, recurring)
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-RPT] · **DP:** DP-02
- **Phase/task:** 3.20, 3.21, 3.26 wired APIs.
- **Question:** Preset choice for the eight codes in no preset (dedicated presets, existing roles, or unassigned).
- **Why:** Wired routes answer 403 to everyone.
- **Decisions:** D-254; ODP-03 C.
- **Evidence:** VERIFIED(docs/owner-requests/LW-M12-OWNER-REQUESTS.md section 3).
- **Options:** A dedicated presets; B existing roles; C unassigned.
- **Answer:** PROPOSED: A; recurring, publish/retire and reconciliation review privileged; the preset migration is its own exact-hash request.
- **ChatGPT review:** CONDITIONAL — Recommend the existing proposed answer: A; recurring, publish/retire and reconciliation review privileged; the preset migration is its own exact-hash request.. Preserve all exact-head, independent-review, legal/professional and activation prerequisites; no authorization or evidence is asserted.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: ACT · Responsible: Cloud, Owner. Binding conditions: Preset migration is its own exact-hash request Evidence to close: Owner exact-hash instruction
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- **References:** D-096.
- **Dependencies:** Q-ADM-001, Q-CASH-014.

### Q-RPT-005 Report designer permission codes
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-RPT] · **DP:** DP-03
- **Phase/task:** 3.25 designer backend (fail-closed).
- **Question:** Confirm `company.reportdesigner.{design,run,share}` (company scope) in no preset.
- **Why:** Designer routes answer 403 before 501.
- **Decisions:** D-254.
- **Evidence:** VERIFIED(docs/owner-requests/LW-M6-CATALOG-REQUEST.md).
- **Options:** as requested / fold into a preset.
- **Answer:** PROPOSED: as requested; running also requires the base report's own permission (enforced by producers).
- **ChatGPT review:** CONDITIONAL — Recommend the existing proposed answer: as requested; running also requires the base report's own permission (enforced by producers).. Preserve all exact-head, independent-review, legal/professional and activation prerequisites; no authorization or evidence is asserted.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: ACT · Responsible: Cloud (codes), Owner (preset grant). Binding conditions: Codes: lead (D-048), catalogue-only, privileged, in no preset; preset placement: D-254 exact-hash authorization (owner); running a designed report also needs the base report permission Evidence to close: Owner exact-hash authorization of the preset placement only
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- **References:** SRS 13.3.
- **Dependencies:** Q-RPT-006.

### Q-RPT-006 Report designer persistence migration
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-RPT] · **DP:** DP-17
- **Phase/task:** 3.25 (`ReportDesign`, `ReportDesignVersion`; audit ids 1114-1119).
- **Question:** Authorize the exact company migration when drafted (Class A candidate: new tables only).
- **Why:** Designer answers 501 without persistence.
- **Decisions:** D-528 ODP-01 (Class A with independent review).
- **Evidence:** VERIFIED(docs/owner-requests/LW-M6-MIGRATION-REQUEST-1.md).
- **Options:** authorize / change.
- **Answer:** PROPOSED: if classified Class A, it proceeds with independent review under ODP-01 without an individual hash; if any permission or audit function is touched it is Class B and needs the hash. Lead classifies.
- **ChatGPT review:** CONDITIONAL — Recommend the existing proposed answer: if classified Class A, it proceeds with independent review under ODP-01 without an individual hash; if any permission or audit function is touched it is Class B and needs the hash. Lead classifies.. Preserve all exact-head, independent-review, legal/professional and activation prerequisites; no authorization or evidence is asserted.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: IMPL · Responsible: Cloud (lead). Binding conditions: Lead classifies A/B; any permission/audit function touched = Class B needs the hash Evidence to close: Classification record
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- **References:** docs/MIGRATION-AUTHORIZATION-INDEX-2026-12-11.md.
- **Dependencies:** Q-ADM-010.

### Q-RPT-007 Minimum scope of the "advanced visual report designer"
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** both [WS-UI]
- **Phase/task:** 3.25 UI (UP-3), backend formula grammar exists.
- **Question:** SRS 13.3 requires fields, filters, grouping, formulas, charts and PDF/XLSX export. What is the acceptance minimum: a structured (form-based) designer over registered report definitions, or a free-form canvas? Which chart types?
- **Why:** The UI is not started; without a minimum the UI and acceptance cannot be planned.
- **Decisions:** SRS 13.3; D-025.
- **Evidence:** VERIFIED(src/backend/Hasm.Infrastructure/Reporting/Designer/Formula.cs closed grammar; ReportDesign.cs mentions chart). UNVERIFIED: supported chart kinds.
- **Options:** A structured designer (choose source definition, fields, filters, grouping, closed-grammar formulas, bar/line/pie charts, export PDF/XLSX); B free-form canvas.
- **Answer:** PROPOSED: A for Release 1.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: A for Release 1.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: IMPL · Responsible: Owner (confirmation) + Cloud. Binding conditions: Lead confirms compatibility with current code before implementation Evidence to close: Tests and review record at implementation
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** SRS 13.3.
- **Dependencies:** Q-RPT-005.

### Q-RPT-008 Large report reads and export admission
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** activation · **Batch:** BATCH-1 [WS-RPT]
- **Phase/task:** LW-M14 (V-81), OD-7 limits.
- **Question:** Rebuild-and-verify of up to 50,000 documents on every page: cache, SQL paging, or admission gate?
- **Why:** Resource risk before wiring.
- **Decisions:** OD-7 (synchronous exports, limits; revisit after 5.1).
- **Evidence:** VERIFIED(docs/VERIFICATION-BACKLOG.md V-81).
- **Options:** cache / page / gate.
- **Answer:** PROPOSED: SQL paging of the verified result with the export admission gate for exports.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: SQL paging of the verified result with the export admission gate for exports.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: activation · Needed at: IMPL · Responsible: Cloud (lead, D-048). Binding conditions: Lead confirms compatibility with current code before implementation Evidence to close: Tests and review record at implementation
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later activation gate stays tracked separately.
- **References:** OD-7.
- **Dependencies:** Q-QA-003.

### Q-RPT-009 Aggregation cap and unavailable company databases
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-FX]
- **Phase/task:** 3.24 (V-26 L2/L5).
- **Question:** Count the 50-company cap after the permission filter; answer 503 with a translated code when one company database is unavailable?
- **Why:** Review follow-ups.
- **Decisions:** none.
- **Evidence:** VERIFIED(docs/VERIFICATION-BACKLOG.md V-26).
- **Options:** fix / keep.
- **Answer:** PROPOSED: cap after filter; partial results never silently, explicit per-company "unavailable" marker or 503.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: cap after filter; partial results never silently, explicit per-company "unavailable" marker or 503.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: none · Needed at: IMPL · Responsible: Cloud (lead, D-048). Binding conditions: Lead confirms compatibility with current code before implementation Evidence to close: Tests and review record at implementation
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later none gate stays tracked separately.
- **References:** SRS 3.7.
- **Dependencies:** none.

### Q-RPT-010 Numerals and language of exported files
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-UI]
- **Phase/task:** exports and print (N-326-3).
- **Question:** Arabic-Indic or Western digits in PDF/XLSX/print?
- **Why:** Print engine formats with invariant digits.
- **Decisions:** D-340, D-358 (number-formatting policy, owner approved).
- **Evidence:** VERIFIED(docs/DECISIONS.md D-358 title; docs/evidence/lw-m12/M-A/NEEDS.md N-326-3).
- **Options:** n/a (answered).
- **Answer:** APPROVED per docs/NUMBER-FORMATTING-POLICY.md; print engine to be checked against it (TECH).
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: per entry · Responsible: Cloud (implementation). Binding conditions: Original implementation/authorization conditions in the entry stay binding Evidence to close: n/a for the decision; implementation evidence per entry
- **References:** docs/NUMBER-FORMATTING-POLICY.md.
- **Dependencies:** none.

## PRT: printing and templates

### Q-PRT-001 Which document types ship standard print templates in Release 1
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-RPT]
- **Phase/task:** 3.26 data dictionaries (N-326-2), LW-M14 print sources I/II.
- **Question:** Which documents need a registered data dictionary and a standard A4 template (and which A5/thermal)?
- **Why:** Only journal entries and cash vouchers are registered; commercial and stock sources exist unwired.
- **Decisions:** SRS 13.4; D-026.
- **Evidence:** VERIFIED(docs/api-contracts/print-templates.md "Document types registered: journal_entry, cash_voucher").
- **Options:** list.
- **Answer:** PROPOSED: A4 for quotation, sales order, sales invoice, delivery note, sales return, purchase order, goods receipt, supplier invoice, purchase return, receipt/payment voucher, cash transfer, stock documents, stocktake sheet, cheque, customer/supplier statement, journal entry; thermal 80 mm for sales invoice and receipt voucher; A5 for vouchers.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: A4 for quotation, sales order, sales invoice, delivery note, sales return, purchase order, goods receipt, supplier invoice, purchase return, receipt/payment voucher, cash transfer, stock documents, stocktake sheet, cheque, customer/supplier statement, journal entry; thermal 80 mm for sales invoice and receipt voucher; A5 for vouchers.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: IMPL · Responsible: Owner (confirmation) + Cloud. Binding conditions: Lead confirms compatibility with current code before implementation Evidence to close: Tests and review record at implementation
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** SRS 13.4.
- **Dependencies:** Q-PRT-002, Q-PRT-006.

### Q-PRT-002 Printing of drafts and pro-forma documents
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-RPT]
- **Phase/task:** 3.26 (N-326-9 "only FINAL documents print").
- **Question:** Quotations and orders are usually printed for the customer before or after approval; may a non-final document print with a "DRAFT/PRO-FORMA" watermark?
- **Why:** Final-only is an assumption, not a decision.
- **Decisions:** none.
- **Evidence:** VERIFIED(docs/api-contracts/print-sources-operations.md "Only FINAL documents print (assumption N-326-9)").
- **Options:** A final-only; B watermarked non-final print without sealing a template version, final print after approval.
- **Answer:** PROPOSED: B for quotations and orders, A for invoices, vouchers and stock documents.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: B for quotations and orders, A for invoices, vouchers and stock documents.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: IMPL · Responsible: Owner (confirmation) + Cloud. Binding conditions: Lead confirms compatibility with current code before implementation Evidence to close: Tests and review record at implementation
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** none.
- **Dependencies:** Q-PRT-003.

### Q-PRT-003 Reprints: copy marking and audit
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-RPT]
- **Phase/task:** 3.26 reprint (sealed template version, hash re-check).
- **Question:** Are reprints marked "COPY" with a counter and audited?
- **Why:** Prevents duplicate original invoices; legal particulars may require it (Q-PRT-007).
- **Decisions:** SRS 13.4 (historical template versions).
- **Evidence:** VERIFIED(docs/evidence/lw-m3/NEEDS.md N-326-5 "reprint re-checks the hash").
- **Options:** mark / no mark.
- **Answer:** PROPOSED: first print "ORIGINAL", later prints "COPY n", each audited.
- **ChatGPT review:** RECOMMEND — Recommend audited copy marking, but distinguish generated, delivered and physically printed events; failed print attempt must not falsely consume an original. Reprints use sealed data/template. Legal marking requirements pending Q-PRT-007.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: IMPL · Responsible: Cloud. Binding conditions: Failed print must not consume an original; reprints from sealed data/template; audit each Evidence to close: Tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** none.
- **Dependencies:** Q-PRT-007.

### Q-PRT-004 Barcode symbologies and QR codes
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-RPT]
- **Phase/task:** 3.26 (N-326-8; QR not built).
- **Question:** Code 128 and EAN-13 only, or also QR, and a first-class barcode node?
- **Why:** SRS 13.4 names barcodes, not types.
- **Decisions:** none.
- **Evidence:** VERIFIED(docs/evidence/lw-m12/M-A/NEEDS.md N-326-8; P2 PLAN "QR not built").
- **Options:** keep two / add QR.
- **Answer:** PROPOSED: Code 128 and EAN-13 in Release 1 (item labels and documents); QR only if a localization module requires it later.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: Code 128 and EAN-13 in Release 1 (item labels and documents); QR only if a localization module requires it later.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: none · Needed at: IMPL · Responsible: Cloud (lead, D-048). Binding conditions: Lead confirms compatibility with current code before implementation Evidence to close: Tests and review record at implementation
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later none gate stays tracked separately.
- **References:** SRS 9.1 (barcodes on items).
- **Dependencies:** none.

### Q-PRT-005 Account labels on printed lines (N-326-10)
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** activation · **Batch:** BATCH-1 [WS-RPT]
- **Phase/task:** 3.26, LW-M14 M-D permission-aware label resolver.
- **Question:** Confirm the permission-aware label default (names shown only to holders of the master-data view permission) after security review.
- **Why:** Flagged for Cloud security review.
- **Decisions:** none.
- **Evidence:** VERIFIED(docs/api-contracts/print-sources-commercial.md "Label rules (answers N-326-10; decided default, flagged for Cloud security review)").
- **Options:** confirm / always print names on an official document.
- **Answer:** PROPOSED: official documents print account and party names regardless of the printer's master-data permission when the printer may print the document (the document itself is authorized); internal reports keep the permission-aware rule. Security review decides.
- **ChatGPT review:** RECOMMEND — Recommend document-scoped authorized snapshot labels where legally/business necessary, not unrestricted lookup. Keep cost, confidential fields and cross-branch/company data protected on print/export. Security review must verify no inference/leak through templates.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: ACT · Responsible: Cloud security review (Opus). Binding conditions: Security review decides; no leak of cost/confidential fields or cross-branch/company data through templates; ACCEPTED only as direction pending that review Evidence to close: Security review record on exact head
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- **Owner decision (2026-12-14):** D7: Keep the existing permission-aware print-label default unless an independent security review identifies a genuine need for change. (recorded once in D-634 and `OWNER-DECISIONS-OUTSTANDING.md`; nothing here authorizes exact SQL, activation, spending or sign-off.)
- **References:** SRS 19.4.
- **Dependencies:** Q-PRT-001.

### Q-PRT-006 Thermal paper widths and Arabic rendering in PDF
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-RPT]
- **Phase/task:** 3.26 renderer (V-80 missing glyph in RTL runs).
- **Question:** Which thermal widths (58/80 mm) and which fonts guarantee Arabic shaping and neutral punctuation in PDF output?
- **Why:** V-80 shows missing glyphs with merged font fallback.
- **Decisions:** SRS 13.4.
- **Evidence:** VERIFIED(docs/VERIFICATION-BACKLOG.md V-80).
- **Options:** widths and bundled fonts.
- **Answer:** PROPOSED: 80 mm and 58 mm; bundle one Arabic/Latin font family with complete punctuation; visual check in both locales.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: 80 mm and 58 mm; bundle one Arabic/Latin font family with complete punctuation; visual check in both locales.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: IMPL · Responsible: Cloud (lead, D-048). Binding conditions: Lead confirms compatibility with current code before implementation Evidence to close: Tests and review record at implementation
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** docs/VISUAL-LOCALIZATION-QA.md.
- **Dependencies:** none.

### Q-PRT-007 Legally required invoice particulars
- **Status:** OPEN · **Class:** LEGAL-REG-RESEARCH · **PO approval:** N · **Blocks:** validation · **Batch:** BATCH-1 [WS-RPT]
- **Phase/task:** 3.26 standard templates.
- **Question:** Which particulars must a Syrian sales invoice carry (tax number, address, sequential number, tax breakdown, wording)?
- **Why:** Standard templates must not omit mandatory fields.
- **Decisions:** none.
- **Evidence:** VERIFIED(docs/ACCOUNTING-EXTERNAL-RESEARCH-REQUESTS.md R-04 "required invoice particulars").
- **Options:** none until evidence.
- **Answer:** OPEN: research R-04; templates editable by the company meanwhile.
- **ChatGPT review:** OPEN — Recommend configurable templates with identity, document number/date, parties, line quantities/prices, totals and applicable tax fields as baseline, not a statutory certification. Current Syrian mandatory particulars/e-invoicing rules remain pending full instructions under Q-TAX-001; announcement https://sana.sy/economy/2515968/ .
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: validation · Needed at: REL · Responsible: Owner (texts), Specialist. Binding conditions: Templates editable by company; baseline field set is not statutory certification Evidence to close: Operative particulars list + specialist view
- **Final resolution (PO 2026-12-14/15, D-637):** Configurable invoice templates that support legal particulars; mandatory Syrian particulars validated before any commercial release. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- **Owner decision (2026-12-14):** D9: Prepare the consolidated professional accounting and legal research package; actual specialist engagement, legal applicability confirmation and professional sign-off remain outstanding and must not be marked complete; unaffected implementation continues. (recorded once in D-634 and `OWNER-DECISIONS-OUTSTANDING.md`; nothing here authorizes exact SQL, activation, spending or sign-off.)
- **References:** R-04.
- **Dependencies:** Q-TAX-001, Q-CDF-004.

### Q-PRT-008 Company logo and HASM logo on printouts
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-RPT]
- **Phase/task:** 3.26 templates.
- **Question:** May a company upload its own logo for documents; does the HASM logo appear on customer documents?
- **Why:** SRS 13.7 protects the official HASM logo; documents usually carry the customer company's logo.
- **Decisions:** SRS 13.7; D-028.
- **Evidence:** VERIFIED(docs/SRS.md 13.7).
- **Options:** company logo allowed / not.
- **Answer:** PROPOSED: company logo as a company image asset (validated, size-limited); the HASM logo never altered and not printed on customer documents by default.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: company logo as a company image asset (validated, size-limited); the HASM logo never altered and not printed on customer documents by default.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: none · Needed at: IMPL · Responsible: Cloud (lead, D-048). Binding conditions: Lead confirms compatibility with current code before implementation Evidence to close: Tests and review record at implementation
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later none gate stays tracked separately.
- **References:** D-028.
- **Dependencies:** none.
## MIG: data migration and opening balances

### Q-MIG-001 Control account named by an opening receivable line (M2b OQ-1)
- **Status:** PROPOSED · **Class:** ACCT-RESEARCH · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-MIG] · **DP:** DP-04 (audit OD-3)
- **Phase/task:** 3.27 M2b (code on main via #817, unwired), M4b.
- **Question:** Customer role control account (A), commercial-mapping receivable account (B), or both required equal for every receivable-creating type (C)?
- **Why:** Invoices debit only the mapping account; the role account guards cash vouchers only.
- **Decisions:** 3.27 topic 4 (one authoritative GL control balance); D-571 (payable account per supplier role).
- **Evidence:** VERIFIED(docs/PHASE-3.27-M2B-DESIGN.md section 10 decision 1).
- **Options:** A, B, C.
- **Answer:** PROPOSED: C (strictest, fails closed; companies align the two settings before importing receivable opening lines).
- **ChatGPT review:** CONDITIONAL — Recommend the existing proposed answer: C (strictest, fails closed; companies align the two settings before importing receivable opening lines).. Preserve all exact-head, independent-review, legal/professional and activation prerequisites; no authorization or evidence is asserted.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: ACT · Responsible: Cloud. Binding conditions: Fail closed on mismatch; companies align settings before import Evidence to close: Tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- **References:** docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md section 6 (tier 3 proposals).
- **Dependencies:** Q-MIG-002.

### Q-MIG-002 Preset of `company.migration.analyze` (M2b OQ-2)
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-MIG] · **DP:** DP-05
- **Phase/task:** 3.27 M2b.
- **Question:** (a) dedicated privileged preset `migration-analyst`, (a2) same not privileged, (b) Company Administrator.
- **Why:** The permission SQL depends on it.
- **Decisions:** D-254; D-096; D-578.
- **Evidence:** VERIFIED(docs/PHASE-3.27-M2B-DESIGN.md section 10 decision 2).
- **Options:** (a), (a2), (b).
- **Answer:** PROPOSED: (a).
- **ChatGPT review:** CONDITIONAL — Recommend the existing proposed answer: (a).. Preserve all exact-head, independent-review, legal/professional and activation prerequisites; no authorization or evidence is asserted.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: ACT · Responsible: Owner, Cloud. Binding conditions: Preset change via exact-hash route Evidence to close: Owner authorization
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- **Owner final (2026-12-15, D-640):** option (a) confirmed: a dedicated PRIVILEGED `migration-analyst` preset with narrowly scoped `company.migration.analyze`; Company Administrator NOT widened; NOT auto-granted to existing users; generator and `--check` validation to be prepared, NO generator waiver requested; the exact migration and trigger-switch authorization package follows after independent review (exact hash still NOT authorized).
- **References:** docs/owner-requests/3.27-M2B-PERMISSION-SQL-REQUEST.md.
- **Dependencies:** Q-MIG-003.

### Q-MIG-003 System migration 0049 (M2b permission seed) exact hash
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-MIG] · **DP:** DP-14
- **Phase/task:** 3.27 M2b.
- **Question:** Authorize the re-issued hash after OQ-2 = (a), number allocation and the generator (draft `80c90237...2dee36` is not presentable).
- **Why:** No analysis permission can exist without it.
- **Decisions:** D-528 ODP-01 (Class B).
- **Evidence:** VERIFIED(docs/PHASE-3.27-M2B-DESIGN.md section 10 decision 3).
- **Options:** authorize / waive generator and authorize hand-written text.
- **Answer:** PROPOSED: generator first, then authorize the re-issued hash.
- **ChatGPT review:** CONDITIONAL — Recommend the existing proposed answer: generator first, then authorize the re-issued hash.. Preserve all exact-head, independent-review, legal/professional and activation prerequisites; no authorization or evidence is asserted.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: ACT · Responsible: Owner, Cloud. Binding conditions: Generator first, then exact re-issued hash; none authorized Evidence to close: Owner exact-hash instruction
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- **References:** docs/MIGRATION-GUARD.md.
- **Dependencies:** Q-MIG-002, Q-ADM-010.

### Q-MIG-004 The twelve data-migration topics (ODP-22, P1-15)
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-MIG]
- **Phase/task:** 3.27 M1-M11.
- **Question:** Formats, cutover, scope, AR/AP/inventory method, FX, tax, references, Trial counting, duties, evidence retention, backup before apply, corrections.
- **Why:** D-529 kept ODP-22 pending; later decisions answered it.
- **Decisions:** 2026-12-11 consolidated topics 1-12; D-578 (duty profiles).
- **Evidence:** VERIFIED(docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md topics 1-12); VERIFIED(docs/OWNER-DECISION-REPORT-2026-12-13.md line 205 "3.27 topics 1-12 ... decided").
- **Options:** n/a (answered).
- **Answer:** APPROVED: canonical XLSX/CSV first; one cutover at the first day of an open period; opening-only first; one GL control balance with traceable opening open items and migration inventory movements; preserve FC amounts and base carrying values; informational historical tax; preserve source references; opening imports do not consume Trial; separate duties (two- or four-person profile); retain encrypted originals; verified backup before applying; post-cutover corrections only through accounting documents. Professional validation still required (P1-15, V-13).
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: per entry · Responsible: Cloud (implementation). Binding conditions: Original implementation/authorization conditions in the entry stay binding Evidence to close: n/a for the decision; implementation evidence per entry
- **References:** docs/PHASE-3.27-DATA-MIGRATION-DESIGN.md.
- **Dependencies:** Q-MIG-005.

### Q-MIG-005 Which legacy products need export profiles in Release 1
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** none · **Batch:** BATCH-1 [WS-MIG]
- **Phase/task:** 3.27 topic 1 (versioned reviewed export profiles later).
- **Question:** Are profiles for specific legacy accounting products required for Release 1 customers, or are canonical templates enough?
- **Why:** Topic 1 defers profiles; the target customers' current software is not recorded.
- **Decisions:** topic 1 of 2026-12-11.
- **Evidence:** VERIFIED(docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md topic 1). UNVERIFIED: which products customers use.
- **Options:** canonical only / named profiles.
- **Answer:** PROPOSED: canonical templates only in Release 1; the owner names any product for a later versioned profile.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: canonical templates only in Release 1; the owner names any product for a later versioned profile.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: none · Needed at: IMPL · Responsible: Owner (confirmation) + Cloud. Binding conditions: Lead confirms compatibility with current code before implementation Evidence to close: Tests and review record at implementation
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later none gate stays tracked separately.
- **References:** none.
- **Dependencies:** none.

### Q-MIG-006 Opening inventory layers: one layer or dated legacy layers
- **Status:** PROPOSED · **Class:** ACCT-RESEARCH · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-MIG]
- **Phase/task:** 3.27 inventory opening (topic 4), M6 costing review.
- **Question:** For FIFO items, may the import create several dated cost layers per item and warehouse from legacy data, or one opening layer at the opening cost?
- **Why:** FIFO results after cutover depend on it; topic 4 says "correct quantities/cost layers".
- **Decisions:** topic 4 of 2026-12-11; D-017, D-018.
- **Evidence:** VERIFIED(docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md topic 4; docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md section 6.4 "Cost evidence, FIFO/MovingAverage layers ... belong to the M6 costing review").
- **Options:** A one layer per item x warehouse at opening cost (moving-average items always one); B optional dated layers when the source supplies them, totals reconciled to the GL inventory balance.
- **Answer:** PROPOSED: B with A as default; M6 costing review confirms.
- **ChatGPT review:** CONDITIONAL — Recommend B for FIFO only with trustworthy dated source layers; A only if an approved opening valuation policy explicitly accepts loss of historical layer granularity. Moving average uses reconciled opening cost. Reject unsupported/negative/ambiguous tracking and reconcile quantity and value exactly.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: IMPL · Responsible: Cloud, Specialist (costing review). Binding conditions: B only with trustworthy dated layers, A only under an approved opening valuation policy; reject unsupported/negative/ambiguous tracking; exact quantity+value reconciliation; M6 costing review confirms Evidence to close: M6 costing review record
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- **References:** IAS 2.25-27 (cost formulas; not re-read).
- **Dependencies:** Q-INV-016.

### Q-MIG-007 Post-dated cheques at cutover
- **Status:** PROPOSED · **Class:** ACCT-RESEARCH · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-MIG]
- **Phase/task:** 3.27 with 3.19.
- **Question:** How are cheques in portfolio or under collection at cutover imported: as register rows linked to opening items without a journal (GL balance via the opening entry), or not at all?
- **Why:** Not among the twelve topics; cheques are central in the target market (SRS 11).
- **Decisions:** OD-13; topic 4, 12.
- **Evidence:** VERIFIED(docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md topics; no cheque topic).
- **Options:** A opening cheque rows in their current state with the cheque accounts' opening balance in the opening entry; B re-enter manually after cutover.
- **Answer:** PROPOSED: A.
- **ChatGPT review:** CONDITIONAL — Recommend the existing proposed answer: A.. Preserve all exact-head, independent-review, legal/professional and activation prerequisites; no authorization or evidence is asserted.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: IMPL · Responsible: Cloud. Binding conditions: Preserve exact cheque state at cutover; professional validation P1-15/V-13 Evidence to close: Review
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- **References:** SRS 11.1, 14.1.
- **Dependencies:** Q-CASH-009.

### Q-MIG-008 Open orders and other open documents at cutover
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** none · **Batch:** BATCH-1 [WS-MIG]
- **Phase/task:** 3.27.
- **Question:** Are open sales/purchase orders and quotations migrated?
- **Why:** Not among the twelve topics.
- **Decisions:** topic 3 (opening-only first).
- **Evidence:** VERIFIED(topic 3 of 2026-12-11).
- **Options:** migrate / re-enter.
- **Answer:** PROPOSED: re-entered by users in Release 1 (no financial effect; avoids a new import adapter).
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: re-entered by users in Release 1 (no financial effect; avoids a new import adapter).. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: none · Needed at: IMPL · Responsible: Owner (confirmation) + Cloud. Binding conditions: Lead confirms compatibility with current code before implementation Evidence to close: Tests and review record at implementation
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later none gate stays tracked separately.
- **References:** none.
- **Dependencies:** none.

### Q-MIG-009 Exact SQL for financial-writing migration slices M4b to M11
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-MIG]
- **Phase/task:** 3.27 M4b-M11; audit B-30.
- **Question:** Authorize each slice's exact SQL when presented (duty-profile setting store in M4).
- **Why:** Class B per slice.
- **Decisions:** D-528 ODP-01; D-578.
- **Evidence:** VERIFIED(docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md topic 9 "setting store = slice M4 (separate SQL authorization)").
- **Options:** authorize per slice.
- **Answer:** PROPOSED: present per slice after independent accounting review.
- **ChatGPT review:** CONDITIONAL — Recommend the existing proposed answer: present per slice after independent accounting review.. Preserve all exact-head, independent-review, legal/professional and activation prerequisites; no authorization or evidence is asserted.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: IMPL · Responsible: Owner, Cloud. Binding conditions: Present exact SQL per slice after independent accounting review; none authorized Evidence to close: Owner exact-hash per slice
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- **References:** none.
- **Dependencies:** Q-ADM-010.

### Q-MIG-010 Permission for the migration-template download
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-MIG]
- **Phase/task:** LW-M13 M-B (V-68).
- **Question:** Keep `company.imports.upload` as the gate of the static template download, or move to `company.migration.*` when M4 lands?
- **Why:** D-048 default pending confirmation.
- **Decisions:** D-048.
- **Evidence:** VERIFIED(docs/VERIFICATION-BACKLOG.md V-68).
- **Options:** keep / replace.
- **Answer:** PROPOSED: keep until M4, then replace with the migration view code.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: keep until M4, then replace with the migration view code.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: none · Needed at: IMPL · Responsible: Cloud (lead, D-048). Binding conditions: Lead confirms compatibility with current code before implementation Evidence to close: Tests and review record at implementation
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later none gate stays tracked separately.
- **References:** none.
- **Dependencies:** Q-MIG-002.

## ADM: administration, permissions, presets, approval flows

### Q-ADM-001 Operational preset roles shipped with Release 1
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** cross-cutting; PA-7 preset slice; every wired-but-unassigned API.
- **Question:** Which business presets ship (for example Accountant, Cashier, Sales clerk, Purchasing clerk, Storekeeper, Read-only auditor, Report designer), and which codes each holds?
- **Why:** Presets today are administrative/approver roles only (Company Administrator, Access Manager, Access Auditor, Fiscal/Journal/Import/Commercial/Retention/Cash approvers, Cash account manager, sensitive viewer, document closer); D-254 forbids widening Company Administrator; new codes sit in no preset, so wired features are unusable without hand-built roles.
- **Decisions:** D-254; D-528 ODP-03 = C (dedicated least-privilege presets); D-096; PA-7.
- **Evidence:** VERIFIED(src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs lines 443-458 preset ids).
- **Options:** A a published preset matrix (one migration per batch, Class B) reviewed with the owner; B ship none, administrators build roles.
- **Answer:** PROPOSED: A; Cloud drafts the matrix (code by preset) as one owner sitting, then one preset migration per release batch.
- **ChatGPT review:** RECOMMEND — Recommend role templates: accountant, chief accountant, cashier, sales clerk/manager, purchasing clerk/manager, storekeeper/warehouse manager, read-only auditor, report designer, migration analyst; retain existing Company Administrator role without implicit widening. Custom roles and existing assignment model; Cloud drafts least-privilege matrix and checks separation of duties before any grants.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: Sitting A (first) · Responsible: Owner (matrix approval); Cloud (draft, SQL). Binding conditions: Least-privilege matrix drafted by Cloud, SoD check before grants, no auto-grant to existing users, preset does not activate a feature (D-254); one preset migration needs exact-hash authorization Evidence to close: Owner-approved matrix + exact-hash migration authorization + SoD tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- **References:** SRS 4.2.
- **Dependencies:** Q-RPT-003, Q-RPT-004, Q-AR-002, Q-CASH-007.

### Q-ADM-002 Cost and price visibility permissions
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** sales, inventory reports, margin.
- **Question:** SRS 4.2 requires permissions over price and cost. Must users without a "view cost" permission be prevented from seeing unit cost, COGS and margin in documents and reports?
- **Why:** No cost-visibility code exists in the catalogue (only price override is planned per Q-S4).
- **Decisions:** SRS 4.2; Q-S4 default.
- **Evidence:** VERIFIED(src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs: no cost-view code found by search).
- **Options:** A a company-scope `company.cost.view` that masks cost fields server-side; B rely on report permissions only.
- **Answer:** PROPOSED: A (server-side masking, never client-only).
- **ChatGPT review:** RECOMMEND — Recommend server-side separate cost, purchase price, margin visibility and selling-price/discount edit permissions as applicable; reuse existing authorization model. Enforce across reads, searches, exports, print, reports and derived values; prevent inference by restricted users. Cloud designs exact code matrix.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: Sitting A · Responsible: Cloud (code matrix, lead D-048). Binding conditions: Server-side only; covers reads, search, export, print, reports, derived values; inference tests; codes are catalogue-only lead decisions (D-048, D-554/D-630/D-631 precedent), privileged, in no preset; preset grants go through Q-ADM-001 (D-254 exact-hash) Evidence to close: Approved code matrix; negative tests for leakage
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** SRS 4.2.
- **Dependencies:** Q-ADM-001.

### Q-ADM-003 Default approval policies for new companies
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.2C policy engine; 3.13 S5a (no matching policy = empty plan, D-141).
- **Question:** Which policies does a new company get by default (independent approval for vouchers is mandatory per D-212; what about journals, invoices, returns, stock documents)?
- **Why:** D-141 means unmatched documents need no approval; a new company would approve its own invoices unless a policy is seeded.
- **Decisions:** D-141; D-212; SRS 4.3.
- **Evidence:** VERIFIED(docs/DECISIONS.md D-141 "a submitted commercial document that no policy matches has an EMPTY plan").
- **Options:** A seed a conservative default policy set (independent approval for every posting document type), editable by administrators; B no defaults.
- **Answer:** PROPOSED: A.
- **ChatGPT review:** RECOMMEND — Recommend balanced configurable defaults: mandatory independent approval for vouchers per D-212 and other existing mandatory gates; manual journals, reversals, adjustments/disposals and valuation changes conservative approval; ordinary sales/purchase and returns according to explicit company policy. Never bypass existing mandatory controls, including small companies. Cloud must validate exact seeded matrix before activation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: Sitting A/B · Responsible: Owner; Cloud. Binding conditions: Mandatory D-212 voucher approval never bypassed incl. small companies; seeded matrix validated before activation; D-141 digit-in-document-type limit still owner-open; the seeded matrix is data delivered by a migration: exact-hash authorization before activation Evidence to close: Approved seed matrix; tests per document type
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- **Owner decision (2026-12-14):** D8: Defer commercial pricing, procurement, certificate purchases, hosting expenditure and customer Beta commitments to their milestones; continue independent implementation; Codex availability is not a blocker; keep existing Local tooling branches unmerged unless a genuine product dependency requires them. (recorded once in D-634 and `OWNER-DECISIONS-OUTSTANDING.md`; nothing here authorizes exact SQL, activation, spending or sign-off.)
- **References:** SRS 4.3.
- **Dependencies:** Q-CDF-016.

### Q-ADM-004 Chart-of-accounts templates
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-POST]
- **Phase/task:** 3.2A-2 (done).
- **Question:** Which templates ship?
- **Why:** Reference.
- **Decisions:** owner approval 2026-11-14 (templates `service`, `retail`, `wholesale`).
- **Evidence:** VERIFIED(docs/PROPOSAL-COA-TEMPLATES.md header "APPROVED and IMPLEMENTED").
- **Options:** n/a (answered).
- **Answer:** APPROVED. Later modules must check that the templates contain the accounts they need (advances, cheques, rounding, bad debt) (TECH).
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: none · Responsible: Lead (D-048). Binding conditions: Original implementation/authorization conditions stay Evidence to close: none (approved)
- **References:** SRS 5.1.
- **Dependencies:** Q-AR-003, Q-AR-008.

### Q-ADM-005 Audit event code ranges and migration number allocation
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-2 [WS-GOV]
- **Phase/task:** 3.16 Q-S12 (2500-2599), backup cutover block 2020-2029, designer 1114-1119.
- **Question:** Who records audit-code ranges and is there one register?
- **Why:** Collisions inside batches (D-631 to D-632, V-ids) already happened.
- **Decisions:** D-048.
- **Evidence:** VERIFIED(docs/PHASE-3.16.md Q-S12); VERIFIED(docs/PROGRESS-AUDIT-2026-12-14.md 20.9 item 3).
- **Options:** one register in docs/INTEGRATION-STATUS.md / per phase.
- **Answer:** PROPOSED: one range table in docs/INTEGRATION-STATUS.md maintained by the lead.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: one range table in docs/INTEGRATION-STATUS.md maintained by the lead.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: before first new audit code · Responsible: Lead. Binding conditions: Lead-maintained table Evidence to close: Range table in INTEGRATION-STATUS.md
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** none.
- **Dependencies:** Q-ADM-010.

### Q-ADM-006 Support access and support-bundle recipient
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-PLAT]
- **Phase/task:** 4.6 (4.6-Q2).
- **Question:** Who receives support bundles and audit copies?
- **Why:** Reference.
- **Decisions:** 4.6 row of 2026-12-11 (destinations configured by installation admins, recipient-controlled encryption, no automatic transmission).
- **Evidence:** VERIFIED(docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md row 4.6).
- **Options:** n/a (answered).
- **Answer:** APPROVED.
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: none · Responsible: Lead (D-048). Binding conditions: Original implementation/authorization conditions stay Evidence to close: none (approved)
- **References:** SRS 17.6.
- **Dependencies:** none.

### Q-ADM-007 Support bundle reading the system database (TR-4.6-BUNDLE-AUDIT-APPROVAL)
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-PLAT] · **DP:** DP-02
- **Phase/task:** 4.6 support bundle (Admin wiring patch not applied).
- **Question:** May the support-bundle command read schema levels from the system database?
- **Why:** Recorded as an owner item in the LW-M12 requests.
- **Decisions:** 4.6 row of 2026-12-11.
- **Evidence:** VERIFIED(docs/owner-requests/LW-M12-OWNER-REQUESTS.md row TR-4.6-BUNDLE-AUDIT-APPROVAL).
- **Options:** yes (read-only, redacted) / no.
- **Answer:** PROPOSED: yes, read-only schema-level metadata only, redacted, audited.
- **ChatGPT review:** RECOMMEND — Recommend read-only schema versions and safe diagnostic metadata only, redacted and audited; no credentials, customer financial rows, keys or connection strings.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: activation · Needed at: before activation · Responsible: Lead (D-048). Binding conditions: Lead confirms against code before implementation Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later activation gate stays tracked separately.
- **References:** D-568.
- **Dependencies:** none.

### Q-ADM-008 Named security operator per customer installation
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** release · **Batch:** BATCH-2 [WS-PLAT]
- **Phase/task:** identity integrity rollout (D-240..D-247); installer E6.
- **Question:** Production rollout of the identity-integrity fix is blocked per installation until its owner designates a named, authenticated operator. Is that designation a mandatory installer/first-run step?
- **Why:** Otherwise every customer installation stays blocked.
- **Decisions:** D-240..D-247 (SEC-RT-SESSION OD-1..8).
- **Evidence:** VERIFIED(`hasm-query owner-open` needs_review excerpt SEC-RT-SESSION-OD "production rollout ... stays blocked for each real installation until its installation owner designates the named...").
- **Options:** installer step / post-install admin command.
- **Answer:** PROPOSED: a mandatory step of the E6 wizard (and a CLI equivalent for Linux).
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: a mandatory step of the E6 wizard (and a CLI equivalent for Linux).. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: release · Needed at: RC · Responsible: Lead (D-048). Binding conditions: Lead confirms against code before implementation Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later release gate stays tracked separately.
- **References:** docs/IDENTITY-INTEGRITY-PLAN.md.
- **Dependencies:** Q-WIN-003, Q-LNX-003.

### Q-ADM-009 Trial and module restrictions for "basic modules only"
- **Status:** PROPOSED · **Class:** COMMERCIAL · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-2 [WS-LIC]
- **Phase/task:** 4.2 Trial enforcement.
- **Question:** SRS 15.6 lists exclusions (designers, multi-currency, cheques, company aggregation). Are bank reconciliation, recurring documents, lots/serials/expiry, landed costs, approvals inbox and data migration available in Trial?
- **Why:** "Basic modules only" is not enumerated; the gate needs a closed list.
- **Decisions:** SRS 15.6; D-036; D-566.
- **Evidence:** VERIFIED(docs/SRS.md 15.6).
- **Options:** closed allow-list per module.
- **Answer:** PROPOSED: Trial includes everything except the four listed exclusions plus bank reconciliation imports (bank-file feature) and recurring auto-submission; lots/serials, approvals and migration (opening-only) allowed.
- **ChatGPT review:** RECOMMEND — Recommend proposed allow-list and preserve previously approved Trial limits. Opening-only import, approvals and core tracking allowed; exclusions remain explicit; test count/feature gates without blocking read/export of customer data.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: Sitting B/licence · Responsible: Lead (D-048). Binding conditions: Accepted register allow-list recorded (SRS 15 interpretation of "basic" noted); the four SRS exclusions stay (designers, multi-currency, cheques, aggregation); read/export never blocked after limit Evidence to close: Recorded decision + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** SRS 15.6.
- **Dependencies:** Q-LIC-007.

### Q-ADM-010 Allocation of system and company migration numbers for pending SQL
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-2 [WS-GOV]
- **Phase/task:** system 0049 conflict (M2b vs licensing L4a), 4.1 S5, backup R1, company 0076-0079.
- **Question:** Record the allocation once in docs/INTEGRATION-STATUS.md before any hash is presented.
- **Why:** Renumbering voids hashes; system 0049 is contested.
- **Decisions:** CLAUDE.md integration rule (allocated in docs/INTEGRATION-STATUS.md by the lead).
- **Evidence:** VERIFIED(docs/owner-requests DP package section 5 proposal).
- **Options:** the DP section 5 table / another order.
- **Answer:** PROPOSED: the DP section 5 order (0049 M2b, 0050 L4a, 0051 4.1 S5, 0052 backup R1; company 0076 Trial counter, 0077 S6, 0078 recurring, 0079 designer), recorded by the lead.
- **ChatGPT review:** RECOMMEND — Recommend lead allocate from latest actual main/integration registry, not hard-code stale proposed numbers. No migration numbering reuse; verify exact generated bytes and current authorization class.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: before any hash is presented · Responsible: Lead (allocation), Owner (per-hash authorization). Binding conditions: Allocate from actual main at time of request; numbers never reused; renumbering voids a hash; exact bytes and authorization class per migration Evidence to close: Final allocation row in INTEGRATION-STATUS.md
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** docs/MIGRATION-AUTHORIZATION-INDEX-2026-12-11.md.
- **Dependencies:** Q-MIG-003, Q-LIC-003, Q-IDN-001, Q-BKP-001.
### Q-ADM-011 Owner Windows/WSL validation run of the Local-environment tooling branches
- **Status:** OPEN · **Class:** PROFESSIONAL-VALIDATION/EXTERNAL-EVIDENCE · **PO approval:** Y · **Blocks:** validation · **Batch:** BATCH-1 [WS-GOV]
- **Phase/task:** Local-environment tooling: PR #806 `claude/console-interactive-launch` (4a51c1c2) and `claude/local-direct-push` (5cbec2a0); PR #797 `claude/batch-f` stays frozen. Added by the 2026-12-14 reconciliation for task T-ADM-008 (no earlier register entry matched).
- **Question:** Will the owner run the two tooling branches on the exact heads on a real Windows/WSL machine so they can be merged, or are they explicitly dropped?
- **Why:** `docs/PRE-MERGE-TARGET-VALIDATION.md` requires validation on the target platform before merge; the agents have no Windows/WSL machine, so the evidence is NOT VERIFIED until the owner runs it. The branches are not product scope; they support the Local environment.
- **Decisions:** pre-merge target-platform validation (owner directive 2026-12-14); D-617.
- **Evidence:** VERIFIED(git rev-list origin/main..origin/claude/console-interactive-launch and origin/claude/local-direct-push, as read in docs/strategy/REMAINING-WORK-INVENTORY.md section 6).
- **Options:** A the owner runs the pinned commands on the exact heads (then merge); B drop the branches; C leave them unmerged (status quo).
- **Answer:** OPEN: owner act; nothing proposed beyond A or B. Until answered the branches stay unmerged and no product task depends on them.
- **ChatGPT review:** OPEN — Recommend C: leave non-product tooling branches unmerged unless owner explicitly requests validation; existing functioning environments remain unchanged. Do not make tooling a product-release blocker without a demonstrated dependency. No Windows/WSL run claimed.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: validation · Needed at: none · Responsible: Owner. Binding conditions: No Windows/WSL run claimed; not a release blocker without demonstrated dependency Evidence to close: Owner choice A/B/C recorded
- **Final resolution (PO 2026-12-14/15, D-637):** Validate only tooling genuinely required by the current approved process; abandoned tooling is not a product dependency and is not validated. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- **Owner decision (2026-12-14):** D8: Defer commercial pricing, procurement, certificate purchases, hosting expenditure and customer Beta commitments to their milestones; continue independent implementation; Codex availability is not a blocker; keep existing Local tooling branches unmerged unless a genuine product dependency requires them. (recorded once in D-634 and `OWNER-DECISIONS-OUTSTANDING.md`; nothing here authorizes exact SQL, activation, spending or sign-off.)
- **References:** docs/PRE-MERGE-TARGET-VALIDATION.md; docs/strategy/REMAINING-WORK-INVENTORY.md section 6.
- **Dependencies:** none.

## IDN: identity and authentication

### Q-IDN-001 Session-revoke reason for MFA recovery (4.1 S5)
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-2 [WS-SEC] · **DP:** DP-12 (audit OD-16)
- **Phase/task:** 4.1 S5 lost-authenticator recovery (P-IDENT), S8, NC S4.
- **Question:** A widen CHECK `k_47a2a2e9` to 0..3 (system migration plus a protected MigrationGuard change allowing one named DROP CONSTRAINT); B reuse reason 1 with a recorded spec deviation; C hard delete; D nothing.
- **Why:** The spec requires a new reason `MfaRecovery`; no code was written.
- **Decisions:** D-080 (3); D-485 (shape of a narrow guard exception).
- **Evidence:** VERIFIED(docs/owner-requests/4.1-S5-MFA-RECOVERY-REQUEST.md; `SystemDatabase/MigrationGuard.cs` has no DROP CONSTRAINT path per that request).
- **Options:** A, B, C, D.
- **Answer:** PROPOSED: A, after independent review of the real generated draft; guard change with V-14 L-1/L-2 hardening (C-5) in the same protected diff.
- **ChatGPT review:** CONDITIONAL — Recommend the existing proposed answer: A, after independent review of the real generated draft; guard change with V-14 L-1/L-2 hardening (C-5) in the same protected diff.. Preserve all exact-head, independent-review, legal/professional and activation prerequisites; no authorization or evidence is asserted.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: before slice starts · Responsible: Owner. Binding conditions: Answer A, after independent review of the real generated draft; guard change with V-14 L-1/L-2 hardening (C-5) in the same protected diff; exact-hash owner authorization; no authorization asserted Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- **References:** docs/PHASE-4.1.md section 6.
- **Dependencies:** Q-ADM-010, Q-SEC-002.

### Q-IDN-002 Least-privilege mechanism for security-notice mark-read (D-597)
- **Status:** OPEN · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-2 [WS-SEC]
- **Phase/task:** 4.1 S5a notice reads (wired, D-575 gate closed); V-40.
- **Question:** Which exact GRANT or protected change lets the runtime insert read receipts bound to the user and a permitted notice?
- **Why:** Approved in principle; no mechanism or evidence exists yet.
- **Decisions:** D-597; D-575.
- **Evidence:** VERIFIED(docs/VERIFICATION-BACKLOG.md V-40 "Determine the privilege mechanism").
- **Options:** not yet drafted.
- **Answer:** OPEN: Cloud drafts the mechanism; then exact authorization.
- **ChatGPT review:** OPEN — Recommend Cloud draft narrowly scoped operation to record a receipt only for authenticated caller and authorized notice, without broad table write grant. Test forged identity, cross-company/branch and concurrent idempotency; exact protected diff/SQL authorization remains open.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: activation · Needed at: before activation · Responsible: Owner. Binding conditions: Remains open; acceptance closes nothing Evidence to close: Recorded decision/answer + tests
- **Final resolution (PO 2026-12-14/15, D-637):** Narrowest authorized mechanism for user-bound read receipts; no broader table write is granted; exact protected/SQL artifacts are prepared if the mechanism needs them. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- **References:** D-597.
- **Dependencies:** Q-ADM-010.

### Q-IDN-003 Active Directory / Kerberos sign-in
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-2 [WS-SEC]
- **Phase/task:** 4.1.
- **Question:** Is AD/Kerberos integration in Release 1?
- **Why:** SRS 4.1 names it as an option; the progress audit (B-13, CP-7 item 9) lists "AD sign-in" as remaining work.
- **Decisions:** D-080 (7): optional AD/Kerberos deferred beyond Release 1, never blocks native authentication.
- **Evidence:** VERIFIED(docs/DECISIONS.md D-080; docs/PHASE-4.1.md lines 22, 130 "no slice").
- **Options:** n/a (answered).
- **Answer:** APPROVED: deferred beyond Release 1. FINDING: the audit backlog items that include AD sign-in contradict D-080 (7) and should be corrected.
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: none · Responsible: Lead. Binding conditions: Audit backlog entries listing AD sign-in to be corrected Evidence to close: Backlog correction
- **References:** SRS 4.1.
- **Dependencies:** none.

### Q-IDN-004 Password policy
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-2 [WS-SEC]
- **Phase/task:** 4.1 (PasswordPolicy exists).
- **Question:** Is the minimum-length policy final (configurable complexity, expiry, history, breached-password list)?
- **Why:** Commercial customers may ask for configurable rules.
- **Decisions:** SRS 17.2 (secure hash); D-048.
- **Evidence:** VERIFIED(src/backend/Hasm.Infrastructure/Identity/PasswordPolicy.cs; AuthService.cs lines 408, 494).
- **Options:** fixed / configurable.
- **Answer:** PROPOSED: keep length-based policy without forced periodic expiry (current guidance), add an optional company/installation minimum above the default; record as D-048.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: keep length-based policy without forced periodic expiry (current guidance), add an optional company/installation minimum above the default; record as D-048.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: none · Needed at: none · Responsible: Lead (D-048). Binding conditions: Lead confirms against code before implementation Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later none gate stays tracked separately.
- **References:** NIST SP 800-63B (not read here).
- **Dependencies:** none.

### Q-IDN-005 Emergency account, DR custodians and second-administrator bootstrap
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-2 [WS-SEC]
- **Phase/task:** 4.1 emergency account, mfa-dr-reset, S7b (B-13).
- **Question:** Rules of the emergency account, DR custodians and the offline second-administrator bootstrap.
- **Why:** Implementation remains.
- **Decisions:** D-080 (4)(5); D-100; D-101 (3 custodians, 2 of 3); D-103; D-542 (offline-only bootstrap; final Class B SQL of PR 704 separately authorized); D-557 (ECDSA P-256 DR token).
- **Evidence:** VERIFIED(docs/DECISIONS.md D-100, D-101, D-542, D-557). UNVERIFIED: whether the PR 704 Class B SQL was later authorized.
- **Options:** n/a (answered).
- **Answer:** APPROVED; only exact SQL authorizations remain where a slice needs one.
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: implementation · Needed at: before slice starts · Responsible: Lead (D-048). Binding conditions: Original implementation/authorization conditions stay Evidence to close: none (approved)
- **References:** docs/RUNBOOK-IDENTITY-APPROVALS.md.
- **Dependencies:** Q-IDN-001.

### Q-IDN-006 Session idle/absolute timeouts and concurrent-seat lease
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-2 [WS-LIC]
- **Phase/task:** 4.1 sessions; 4.2 concurrent seats (heartbeat, lease).
- **Question:** Default idle and absolute session timeouts, seat heartbeat interval and lease timeout.
- **Why:** SRS 15.2 and 20 make heartbeat and lease configurable technical values.
- **Decisions:** SRS 20; D-236 (unsaved input on expiry).
- **Evidence:** VERIFIED(docs/SRS.md 15.2, 20).
- **Options:** values.
- **Answer:** PROPOSED: heartbeat 60 s, lease 5 min, idle 30 min, absolute 12 h; all configurable, recorded as D-048 defaults and measured in 5.1.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: heartbeat 60 s, lease 5 min, idle 30 min, absolute 12 h; all configurable, recorded as D-048 defaults and measured in 5.1.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: before slice starts · Responsible: Lead (D-048). Binding conditions: Lead confirms against code before implementation Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** SRS 15.2.
- **Dependencies:** none.

## SEC: security, encryption, audit

### Q-SEC-001 Independent approver identity and workflow-file protection (V-10, V-11)
- **Status:** OPEN · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** release · **Batch:** BATCH-2 [WS-GOV] · **DP:** DP-25
- **Phase/task:** release governance (V-50 proposal).
- **Question:** Which mechanism provides an approver identity independent of the development identity and protects workflow and verify files, given that a second account and an organization were rejected on 2026-12-04?
- **Why:** Release-blocking (D-599, ODP-23).
- **Decisions:** D-599; D-528 ODP-23; ODP-23 of 2026-12-11.
- **Evidence:** VERIFIED(docs/VERIFICATION-BACKLOG.md V-10, V-11, V-50).
- **Options:** to be proposed in V-50.
- **Answer:** OPEN: Cloud prepares the V-50 proposal; owner decides once before RC.
- **ChatGPT review:** OPEN — Keep V-50 open: existing governance and protected gates remain unchanged, no new orchestration or protection layer. Cloud documents minimum viable independent approver mechanism within existing policy, with verified identity separation; do not assert independence or approve an unknown mechanism.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: release · Needed at: before RC · Responsible: Owner; Cloud prepares V-50. Binding conditions: No independence asserted until mechanism verified; protected-file rules unchanged Evidence to close: Owner decision + verified identity separation
- **Final resolution (PO 2026-12-14/15, D-637):** Independent approval and workflow-file protection are kept; a concrete compliant identity mechanism is prepared before release; gates are never bypassed. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- **Owner decision (2026-12-14):** D8: Defer commercial pricing, procurement, certificate purchases, hosting expenditure and customer Beta commitments to their milestones; continue independent implementation; Codex availability is not a blocker; keep existing Local tooling branches unmerged unless a genuine product dependency requires them. (recorded once in D-634 and `OWNER-DECISIONS-OUTSTANDING.md`; nothing here authorizes exact SQL, activation, spending or sign-off.)
- **References:** docs/CI-GATE-HARDENING.md.
- **Dependencies:** none.

### Q-SEC-002 Consolidated protected diffs (C-1, C-3 SA-04/SA-05, C-5, C-6, stage-3 tests)
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-2 [WS-GOV] · **DP:** DP-20 (audit OD-11)
- **Phase/task:** 5.2, CI gates, MigrationGuard.
- **Question:** Authorize each exact diff (sha256 presented by the lead) and apply the `ci-change-approved` label.
- **Why:** Approved in principle; bytes not authorized.
- **Decisions:** D-588, D-590, D-592, D-593 (in principle; V-38). The DF-03 pin was authorized by the owner and merged in #808; it is no longer asked here.
- **Evidence:** VERIFIED(docs/VERIFICATION-BACKLOG.md V-38).
- **Options:** per diff.
- **Answer:** PROPOSED: one sitting with every exact diff and hash.
- **ChatGPT review:** CONDITIONAL — Recommend the existing proposed answer: one sitting with every exact diff and hash.. Preserve all exact-head, independent-review, legal/professional and activation prerequisites; no authorization or evidence is asserted.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: before activation · Responsible: Owner. Binding conditions: One sitting with every exact diff and hash (D-588, D-590, D-592, D-593 in principle; V-38); the DF-03 pin was already authorized and merged in #808 and is not asked again; exact-hash authorization per artifact; no authorization asserted Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- **References:** docs/CLAUDE-OPERATIONS-REFERENCE.md.
- **Dependencies:** Q-IDN-001.

### Q-SEC-003 Legal retention basis for records, attachments and audit (D-600)
- **Status:** OPEN · **Class:** LEGAL-REG-RESEARCH · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-SEC]
- **Phase/task:** 3.12 purge, 4.3 month/year-end backups, 4.6 audit retention, licensing records.
- **Question:** Which Syrian retention periods apply to books, invoices, attachments and audit data?
- **Why:** Everything is preserved indefinitely until evidence exists; purge features stay disabled.
- **Decisions:** D-221; D-225; D-530 ODP-19; D-600; licensing Q-6.
- **Evidence:** VERIFIED(docs/DECISIONS.md D-600).
- **Options:** none until evidence.
- **Answer:** OPEN: research R-06 and Commercial Law book-retention articles (RP-08); indefinite preservation is safe meanwhile.
- **ChatGPT review:** OPEN — Commercial Law 33/2007 art 19 is corroborated by Syrian Legal Encyclopedia as ten years after closing commercial books: https://arab-ency.com.sy/law/details/163639 . Do not extrapolate to all attachments, tax, audit or licensing records. Recommend no automatic purge under existing no-deletion policy until current legal categories and retention instructions verified, with legal review of privacy and retention obligations.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: none · Needed at: before any retention/purge feature · Responsible: Owner/legal adviser (RP-08). Binding conditions: No automatic purge; no legal citation used as a requirement until verified; legal review Evidence to close: Verified legal text + legal review
- **Final resolution (PO 2026-12-14/15, D-637):** Configurable retention and legal hold; no destructive expiry without an approved legal basis. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- **References:** L-1 (Commercial Law 33/2007 books).
- **Dependencies:** Q-BKP-004.

### Q-SEC-004 Audit retention and deletion
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-2 [WS-SEC]
- **Phase/task:** 4.6 S4 (4.6-Q1).
- **Question:** May audit rows be purged?
- **Why:** Reference.
- **Decisions:** 4.6 row of 2026-12-11 (deletion and auto purge disabled pending retention policy and legal evidence).
- **Evidence:** VERIFIED(docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md row 4.6).
- **Options:** n/a (answered).
- **Answer:** APPROVED: no deletion.
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: none · Responsible: Lead (D-048). Binding conditions: Original implementation/authorization conditions stay Evidence to close: none (approved)
- **References:** SRS 17.3.
- **Dependencies:** Q-SEC-003.

### Q-SEC-005 Server TLS certificate for LAN installations
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-2 [WS-PLAT]
- **Phase/task:** 4.5 E6 wizard ("إعداد الشهادات"), desktop trust (D-279).
- **Question:** Who issues the API server certificate on a customer LAN: an installation-local CA created by the installer, or a customer-provided certificate, and how do desktop clients and browsers trust it?
- **Why:** SRS 2.6 and 17.1 require TLS; browsers warn on unknown CAs.
- **Decisions:** D-279 (certificate lifecycle for desktop).
- **Evidence:** VERIFIED(docs/DECISIONS.md D-279 title).
- **Options:** A installer-generated local CA plus server certificate, CA exported for client installation, customer certificate import supported; B customer certificate mandatory.
- **Answer:** PROPOSED: A (works offline), with renewal reminders through the operations alerts.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: A (works offline), with renewal reminders through the operations alerts.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: before slice starts · Responsible: Lead (D-048); owner (D-279 (4) confirmation, R3-7). Binding conditions: Option A supersedes the D-279 (4) proposal only once recorded in docs/DECISIONS.md with the CRL/revocation handling; lead confirms against code before implementation Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **Owner decision (2026-12-14):** D6: Support trusted certificates and enterprise CA certificates; for standalone customer deployments support a securely managed local CA approach where appropriate with documented trust installation, renewal, revocation and key protection; reconcile explicitly with D-279; never disable TLS certificate validation. (recorded once in D-634 and `OWNER-DECISIONS-OUTSTANDING.md`; nothing here authorizes exact SQL, activation, spending or sign-off.)
- **References:** SRS 17.1.
- **Dependencies:** Q-WIN-003.

### Q-SEC-006 TLS between backend and PostgreSQL on a single machine
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-2 [WS-PLAT]
- **Phase/task:** 4.5 E3/E7.
- **Question:** SRS 17.1 requires TLS to the database. Is TLS mandatory on loopback in the all-in-one model?
- **Why:** Simplifies setup if not; SRS wording is general.
- **Decisions:** SRS 17.1.
- **Evidence:** VERIFIED(docs/SRS.md 17.1).
- **Options:** always / split-server only.
- **Answer:** PROPOSED: always (one rule, no exception path to review).
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: always (one rule, no exception path to review).. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: before slice starts · Responsible: Lead (D-048). Binding conditions: Lead confirms against code before implementation Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** SRS 17.1.
- **Dependencies:** Q-WIN-004.

### Q-SEC-007 Installation key custody (E5): attachment KEK, audit keys, TOTP ring, licence installation key
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-2 [WS-PLAT]
- **Phase/task:** 4.5 E5 (design only now), 4.1 D-240..D-247, 4.2 installation key pair.
- **Question:** Where are installation secrets generated and protected on Windows (DPAPI machine scope, TPM) and Linux (file permissions, optional passphrase), and how are they backed up (D-087 backup-keys)?
- **Why:** E5 is design-only; installer and licensing need it.
- **Decisions:** D-240 (key custody), D-087, D-093, D-566.
- **Evidence:** VERIFIED(docs/PHASE-4.5-EARLY-PREVIEW-PLAN.md row E5).
- **Options:** design.
- **Answer:** PROPOSED: Windows DPAPI-machine wrapped key files under the protected secrets directory (TPM-backed where available), Linux root-owned 0600 files, both exported only encrypted to the offline recovery key; Opus security review.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: Windows DPAPI-machine wrapped key files under the protected secrets directory (TPM-backed where available), Linux root-owned 0600 files, both exported only encrypted to the offline recovery key; Opus security review.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: before slice starts · Responsible: Lead (D-048). Binding conditions: Lead confirms against code before implementation Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** SRS 17.1.
- **Dependencies:** Q-LNX-004.

### Q-SEC-008 Malware scanner integration
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** activation · **Batch:** BATCH-2 [WS-SEC]
- **Phase/task:** 3.12 scanning (0072 on main, inactive).
- **Question:** Which locally deployable scanner is supported (Windows Defender/AMSI command line, ClamAV on Linux)?
- **Why:** D-223 requires a local integration without SaaS.
- **Decisions:** D-223; D-627; Q-6 and 0072 Q1-Q8 of 2026-12-11.
- **Evidence:** VERIFIED(docs/DECISIONS.md D-223, D-627 title).
- **Options:** per platform.
- **Answer:** PROPOSED: Defender command-line scan on Windows, ClamAV daemon on Linux, both behind the existing scanner port; unavailable scanner keeps the approved policy.
- **ChatGPT review:** RECOMMEND — Recommend customer-operated external scanner via existing scanner port, not mandatory HASM-bundled antivirus. Defender/ClamAV can be supported integrations where customer provides/configures them. Maintain existing approved fail-closed/unavailable policy and audit; any relaxation is an explicit owner scope change, not implicitly approved. Review D-223/D-627 and customer model before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: before 0072 activation · Responsible: Owner (scope), Cloud. Binding conditions: Accepted part: customer-operated scanner behind the existing scanner port, D-627 behaviour unchanged (scan off = served as not scanned, never labelled clean; scan on + scanner failure never clean; infected stays blocked). The Defender adapter part of the accepted line is NOT accepted: D-627 ("develops no other AV provider") governs; it is reported to the owner once, only if the owner wants a scope change (R3-2) Evidence to close: Owner decision on Defender adapter; V-54/V-55/V-58 closed
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- **Owner decision (2026-12-14):** D5: Retain D-627: customer-managed external scanning; no mandatory Windows Defender adapter, no bundled antivirus; existing scanner policy and activation requirements preserved. (recorded once in D-634 and `OWNER-DECISIONS-OUTSTANDING.md`; nothing here authorizes exact SQL, activation, spending or sign-off.)
- **References:** docs/ATTACHMENT-SCANNING-CUSTOMER-MODEL.md.
- **Dependencies:** Q-SEC-009.

### Q-SEC-009 Activation of attachment quotas and scanning (0072)
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-SEC]
- **Phase/task:** 3.12 (0072 rev8 authorized, D-586; activation not authorized).
- **Question:** Instruct activation after V-35, V-54, V-55 items are closed.
- **Why:** Migration exists; activation is an owner instruction.
- **Decisions:** D-586; D-618.
- **Evidence:** VERIFIED(docs/VERIFICATION-BACKLOG.md V-35, V-54, V-55).
- **Options:** activate / defer.
- **Answer:** PROPOSED: activate once the open Lows are fixed and evidenced.
- **ChatGPT review:** CONDITIONAL — Recommend conditional activation only after V-35/V-54/V-55 closed, verified scanner policy and exact-head authorization. No activation by this review.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: before attachment activation · Responsible: Owner (activation), Cloud. Binding conditions: V-35/V-54/V-55 closed, scanner policy verified, exact-head authorization; no activation by acceptance Evidence to close: Closed V-items + exact-head review + authorization
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- **References:** D-223.
- **Dependencies:** Q-SEC-008.

## LIC: licensing and editions

### Q-LIC-001 D-569 activation blocker: remediation and independent exact-head re-review
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** activation · **Batch:** BATCH-2 [WS-LIC]
- **Phase/task:** 4.2 (B1, B2, B7); CLAUDE.md licensing blocker (compromised signing-key allow-list).
- **Question:** Schedule of the remaining remediation and the independent exact-head security re-review of the integrated licensing code (L1, L2, L3a, HSTS2, L4a, L4b/L4c).
- **Why:** Licensing activation is blocked until every High/Medium is resolved and re-reviewed.
- **Decisions:** D-569; licensing blockers row of 2026-12-11.
- **Evidence:** VERIFIED(docs/PHASE-4.2-D569-BLOCKER-AUDIT.md rows B1, B2, B7).
- **Options:** n/a (gate).
- **Answer:** PROPOSED: Opus re-review after B3 SQL drafts exist, with review records folded onto main (B2).
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: Opus re-review after B3 SQL drafts exist, with review records folded onto main (B2).. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: activation · Needed at: before any licence activation · Responsible: Cloud (remediation), independent reviewer. Binding conditions: STAYS A BLOCKER: all High and Medium fixed, independent exact-head re-review of integrated licensing code, Opus; acceptance does not lift it Evidence to close: Re-review record bound to exact head
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later activation gate stays tracked separately.
- **References:** docs/PHASE-4.2-LICENSING-ARCHITECTURE.md.
- **Dependencies:** Q-LIC-003, Q-LIC-004.

### Q-LIC-002 Hosting of the central licensing service and key custody
- **Status:** PROPOSED · **Class:** COMMERCIAL · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-2 [WS-LIC] · **DP:** DP-21 (audit OD-7)
- **Phase/task:** 4.2 L5 onward; B5.
- **Question:** Adopt the Azure proposal (one Linux App Service plan, PostgreSQL, Key Vault managed signing, Entra for the portal) or another host; who holds production signing keys and issues customer licences?
- **Why:** Nothing is deployed; production deployment needs the owner.
- **Decisions:** D-566; D-035.
- **Evidence:** VERIFIED(docs/LICENSING-AZURE-OPTIONS.md section 8 recommendation, status PROPOSAL).
- **Options:** adopt / modify / other host.
- **Answer:** PROPOSED: adopt the section 8 recommendation; key generation in Key Vault (non-exportable), issuance by HASM support only.
- **ChatGPT review:** RECOMMEND — Recommend Azure architecture in existing proposal as design direction, not actual provisioning or expenditure. Verify hosting cost, region, licensing and non-exportable production signing key configuration; owner remains custodian/authorizes spend.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: before hosting · Responsible: Owner. Binding conditions: Design direction only (accepted review line): no provisioning, spend or key generation (D-569); owner custodian; owner authorizes any spend, hosting provider, cost and region before provisioning Evidence to close: Owner provider/cost/region decision
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- **Owner decision (2026-12-14):** D8: Defer commercial pricing, procurement, certificate purchases, hosting expenditure and customer Beta commitments to their milestones; continue independent implementation; Codex availability is not a blocker; keep existing Local tooling branches unmerged unless a genuine product dependency requires them. (recorded once in D-634 and `OWNER-DECISIONS-OUTSTANDING.md`; nothing here authorizes exact SQL, activation, spending or sign-off.)
- **References:** docs/LICENSING-AZURE-OPTIONS.md.
- **Dependencies:** Q-UPD-002.

### Q-LIC-003 Licensing migrations (L4a status token, Trial counter, L4b selection tables, service schema)
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-2 [WS-LIC] · **DP:** DP-13 (audit OD-17)
- **Phase/task:** 4.2 B3, B6 (int32 serial).
- **Question:** Agree the sequence (generators, opaque names and grants, re-review), then authorize each exact hash; decide the 64-bit serial change with B3.
- **Why:** Design-stage hashes are not requests.
- **Decisions:** D-528 ODP-01; D-569.
- **Evidence:** VERIFIED(docs/PHASE-4.2-D569-BLOCKER-AUDIT.md B3, B6).
- **Options:** agree sequence / other.
- **Answer:** PROPOSED: agree the sequence now; widen the serial to 64-bit in the same request.
- **ChatGPT review:** CONDITIONAL — Recommend the existing proposed answer: agree the sequence now; widen the serial to 64-bit in the same request.. Preserve all exact-head, independent-review, legal/professional and activation prerequisites; no authorization or evidence is asserted.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: before activation · Responsible: Owner. Binding conditions: Agree the sequence now; widen the serial to 64-bit in the SAME request (D-569 (3)); exact-hash authorization; D-569 activation blocker unchanged; no authorization asserted Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- **References:** docs/MIGRATION-AUTHORIZATION-INDEX-2026-12-11.md.
- **Dependencies:** Q-ADM-010.

### Q-LIC-004 Licensing service tests in hosted CI
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-2 [WS-GOV] · **DP:** DP-19
- **Phase/task:** 4.2 B4.
- **Question:** Authorize patch 1 (new workflow) now and patch 2 (required check) after the first green main run.
- **Why:** The licensing service suite runs in no hosted check.
- **Decisions:** D-591 (C-4 approved in principle).
- **Evidence:** VERIFIED(docs/PROTECTED-CHANGE-REQUEST-LICENSING-CI.md on main).
- **Options:** authorize / defer.
- **Answer:** PROPOSED: authorize in sequence; hashes computed by the lead on the exact head.
- **ChatGPT review:** CONDITIONAL — Recommend the existing proposed answer: authorize in sequence; hashes computed by the lead on the exact head.. Preserve all exact-head, independent-review, legal/professional and activation prerequisites; no authorization or evidence is asserted.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: before activation · Responsible: Owner. Binding conditions: Authorize in sequence; hashes computed by the lead on the exact head (D-591 C-4 approved in principle); exact-hash authorization; no authorization asserted Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- **References:** none.
- **Dependencies:** none.

### Q-LIC-005 Over-limit selection before any company is chosen; scope of writes (B8, W-2 to W-4)
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-2 [WS-LIC] · **DP:** DP-10
- **Phase/task:** 4.2 L4b wiring (V-41).
- **Question:** Behaviour of D-595 option A before any selection exists; free re-selection or cooldown; branch/warehouse creation company-scoped; user creation scope; restore of a non-selected company's own backup.
- **Why:** Wiring questions recorded once.
- **Decisions:** D-595; D-577.
- **Evidence:** VERIFIED(docs/PHASE-4.2-D569-BLOCKER-AUDIT.md B8 and D5 W-2..W-4).
- **Options:** per item.
- **Answer:** PROPOSED: fail closed until a selection exists, with a guided selection screen; re-selection allowed once per 30 days with audit (prevents rotating writable companies); W-2 company-scoped; W-3 system-level users counted against seats, company memberships against selection; W-4 restore of own backup allowed (D-595 "backupable", no hostage data).
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: fail closed until a selection exists, with a guided selection screen; re-selection allowed once per 30 days with audit (prevents rotating writable companies); W-2 company-scoped; W-3 system-level users counted against seats, company memberships against selection; W-4 restore of own backup allowed (D-595 "backupable", no hostage data).. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: before L4a wiring · Responsible: Lead (D-048). Binding conditions: No deletion/hostage data; read/report/export/backup kept Evidence to close: Recorded rule + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** docs/PHASE-4.2-LICENSING-ARCHITECTURE.md 3.3.
- **Dependencies:** Q-LIC-001.

### Q-LIC-006 Price values and upgrade pricing
- **Status:** OPEN · **Class:** COMMERCIAL · **PO approval:** Y · **Blocks:** release · **Batch:** BATCH-2 [WS-LIC]
- **Phase/task:** 4.2 catalogue (Q-1: prices configurable, no values in code).
- **Question:** Actual prices, currencies and upgrade pricing for Named, Concurrent, Perpetual and Subscription.
- **Why:** Needed for the admin portal catalogue and commercial release, not for code.
- **Decisions:** Q-1 of 2026-12-11 (configurable).
- **Evidence:** VERIFIED(docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md licensing Q-1..Q-7).
- **Options:** owner's commercial decision.
- **Answer:** OPEN.
- **ChatGPT review:** OPEN — Recommend configurable catalog with no invented final prices or hard-coded currency/rates. Use clearly marked non-production test fixtures; actual selling prices, upgrade terms and tax treatment require owner commercial decision before sales. No implementation blocker for configurable catalog.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: release · Needed at: before sales · Responsible: Owner. Binding conditions: No invented prices/currency; test fixtures marked Evidence to close: Owner price/upgrade decision
- **Final resolution (PO 2026-12-14/15, D-637):** Commercial prices are configurable and outside hard-coded logic; actual pricing is a release/business decision, not an implementation blocker. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- **Owner decision (2026-12-14):** D8: Defer commercial pricing, procurement, certificate purchases, hosting expenditure and customer Beta commitments to their milestones; continue independent implementation; Codex availability is not a blocker; keep existing Local tooling branches unmerged unless a genuine product dependency requires them. (recorded once in D-634 and `OWNER-DECISIONS-OUTSTANDING.md`; nothing here authorizes exact SQL, activation, spending or sign-off.)
- **References:** SRS 15.1.
- **Dependencies:** Q-LIC-002.

### Q-LIC-007 Trial counting along a commercial chain and opening-data criteria
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-LIC]
- **Phase/task:** 4.2 counter wiring (architecture section 13 Q-7 remainder, "O-4 readings").
- **Question:** Does an order, its delivery and its invoice count as one Trial transaction (one chain) or one per posted document; which imports count as "genuine opening data"?
- **Why:** Implemented meanwhile as one count per document posting; D-215 forbids double counting one transaction through stock, invoice and ledger effects.
- **Decisions:** D-215; D-577; topic 8 and Q-7 of 2026-12-11.
- **Evidence:** VERIFIED(docs/PHASE-4.2-LICENSING-ARCHITECTURE.md section 13 Q-7 "Still open: the opening-data criteria and one count per commercial chain").
- **Options:** A one count per user-originated posted document (delivery and invoice of the same sale count separately); B one count per chain.
- **Answer:** PROPOSED: A for documents with their own financial or stock effect, but the reconciliation of an invoice against an already-counted delivery (no new revenue, separate mode) does not count again; opening data = imports through the 3.27 opening workflow with the opening flag before the first ordinary posting.
- **ChatGPT review:** RECOMMEND — Recommend count each distinct posted commercial effect according to approved Trial contract, avoid counting technical reconciliation twice and exclude eligible opening imports. Test retries, reversal, partial shipment and chains; document exact rule before activation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: Sitting B · Responsible: Lead (D-048); Cloud. Binding conditions: Exact rule documented before activation; retry/reversal/partial tests Evidence to close: Documented rule + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** SRS 15.6.
- **Dependencies:** Q-ADM-009.

### Q-LIC-008 Licence plan defaults, grace periods, transfers and record retention
- **Status:** APPROVED · **Class:** COMMERCIAL · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-2 [WS-LIC]
- **Phase/task:** 4.2 L5-L10.
- **Question:** Q-2, Q-3, Q-5, Q-6 of the licensing architecture.
- **Why:** Reference.
- **Decisions:** Q-2, Q-3, Q-5, Q-6 of 2026-12-11; D-595.
- **Evidence:** VERIFIED(docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md row "Licensing Q-1..Q-7").
- **Options:** n/a (answered).
- **Answer:** APPROVED: one installation per entitlement, 12 months initial maintenance as catalogue default; subscription 30/60/30/30 days; 2 free transfers per 12 months then manual review; CLS retention per reviewed legal evidence (open, Q-SEC-003).
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: none · Responsible: Lead (D-048). Binding conditions: Original implementation/authorization conditions stay Evidence to close: none (approved)
- **References:** SRS 15.
- **Dependencies:** Q-SEC-003.

### Q-LIC-009 Numeric Trial attachment quota
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-2 [WS-LIC]
- **Phase/task:** 4.2 (OD-10; SRS 15.7, 20).
- **Question:** The configurable default value.
- **Why:** SRS 20 leaves it to the implementation.
- **Decisions:** OD-10.
- **Evidence:** VERIFIED(docs/ROADMAP.md OD-10).
- **Options:** value.
- **Answer:** PROPOSED: 500 MB per Trial installation, configurable in the licence policy; documented and tested.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: 500 MB per Trial installation, configurable in the licence policy; documented and tested.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: before slice starts · Responsible: Lead (D-048). Binding conditions: Lead confirms against code before implementation Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** SRS 15.7.
- **Dependencies:** none.

### Q-LIC-010 Edition identifiers
- **Status:** APPROVED · **Class:** COMMERCIAL · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-2 [WS-LIC]
- **Phase/task:** 4.2 catalogue.
- **Question:** Which editions exist in Release 1?
- **Why:** Reference.
- **Decisions:** licensing edition row of 2026-12-11 (`standard` only, "HASM Standard"; edition, licence model and deployment model separate).
- **Evidence:** VERIFIED(docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md later answers).
- **Options:** n/a (answered).
- **Answer:** APPROVED.
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: none · Responsible: Lead (D-048). Binding conditions: Original implementation/authorization conditions stay Evidence to close: none (approved)
- **References:** none.
- **Dependencies:** none.

### Q-LIC-011 Two-person approvers of licence operations (L3a) as verified principals
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** activation · **Batch:** BATCH-2 [WS-LIC]
- **Phase/task:** 4.2 central service (B6).
- **Question:** Approvers are caller-supplied strings today; bind them to authenticated portal identities?
- **Why:** Security finding of the blocker audit.
- **Decisions:** D-566.
- **Evidence:** VERIFIED(docs/PHASE-4.2-D569-BLOCKER-AUDIT.md B6).
- **Options:** bind / keep.
- **Answer:** PROPOSED: bind to Entra-authenticated portal identities with distinct-person check.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: bind to Entra-authenticated portal identities with distinct-person check.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: activation · Needed at: before activation · Responsible: Lead (D-048). Binding conditions: Lead confirms against code before implementation; presupposes the undecided hosting choice (Q-LIC-002) Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later activation gate stays tracked separately.
- **References:** none.
- **Dependencies:** Q-LIC-002.
## BKP: backup and restore

### Q-BKP-001 Restore cutover persistence migration (R1)
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-2 [WS-PLAT] · **DP:** DP-16
- **Phase/task:** 4.3 slice 7 (engine merged inert via #817).
- **Question:** Authorize the exact system SQL (`restore_cutover`, `Restoring` registry state, retention-pin kind 3) when drafted.
- **Why:** `RestoreSafeguards.CutoverAvailable` stays false without it.
- **Decisions:** D-081; D-143..D-153; D-229.
- **Evidence:** VERIFIED(docs/owner-requests/CP-9A-BACKUP-OWNER-REQUESTS.md R1).
- **Options:** authorize / change.
- **Answer:** PROPOSED: authorize exact bytes after generation and database-safety review.
- **ChatGPT review:** CONDITIONAL — Recommend the existing proposed answer: authorize exact bytes after generation and database-safety review.. Preserve all exact-head, independent-review, legal/professional and activation prerequisites; no authorization or evidence is asserted.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: before slice starts · Responsible: Owner. Binding conditions: Authorize exact bytes only after generation and database-safety review (D-081, D-143..D-153, D-229); exact-head independent review; no authorization asserted Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- **References:** docs/PHASE-4.3.md slice 7.
- **Dependencies:** Q-ADM-010, Q-BKP-002.

### Q-BKP-002 Approval operations for destination retirement and attestation (R2)
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-2 [WS-PLAT] · **DP:** DP-16
- **Phase/task:** 4.3 S8d-3 (closed commands refuse today).
- **Question:** Add `backup.destination.retire|attest|confirm_independence` to the closed approval-operation set and authorization rows (privileged, no preset).
- **Why:** The closed workflows cannot run otherwise.
- **Decisions:** D-264; D-265; D-096.
- **Evidence:** VERIFIED(docs/owner-requests/CP-9A-BACKUP-OWNER-REQUESTS.md R2).
- **Options:** authorize / change.
- **Answer:** PROPOSED: authorize after a number is allocated (if a data row is needed).
- **ChatGPT review:** CONDITIONAL — Recommend the existing proposed answer: authorize after a number is allocated (if a data row is needed).. Preserve all exact-head, independent-review, legal/professional and activation prerequisites; no authorization or evidence is asserted.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: before slice starts · Responsible: Owner. Binding conditions: Authorize only after a number is allocated, and only if a data row is needed (D-264, D-265, D-096); allocation from actual main (Q-ADM-010); exact-hash authorization Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- **References:** none.
- **Dependencies:** Q-ADM-010.

### Q-BKP-003 Lost-tail events at cutover: accounting review (R3)
- **Status:** PROPOSED · **Class:** ACCT-RESEARCH · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-2 [WS-PLAT]
- **Phase/task:** 4.3 slice 7.
- **Question:** When a company is restored to an earlier point, which events after the backup point (the "lost tail") are non-accounting, and must numbering "advance and void" and closed periods be re-applied?
- **Why:** `KnownNonAccountingTypes` is empty, so every lost event refuses cutover.
- **Decisions:** D-081; D-153.
- **Evidence:** VERIFIED(docs/owner-requests/CP-9A-BACKUP-OWNER-REQUESTS.md R3).
- **Options:** A classify a closed list of non-accounting events; accounting events always block, numbering advances past lost numbers and voids them; B allow loss with acknowledgement.
- **Answer:** PROPOSED: A (no silent loss of posted accounting events; SRS 19.3).
- **ChatGPT review:** CONDITIONAL — Recommend the existing proposed answer: A (no silent loss of posted accounting events; SRS 19.3).. Preserve all exact-head, independent-review, legal/professional and activation prerequisites; no authorization or evidence is asserted.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: before activation · Responsible: Owner. Binding conditions: Answer A: no silent loss of posted accounting events (SRS 19.3); ACCT-RESEARCH item: independent accounting review required, owner approval (Y) outstanding, professional validation outstanding; no authorization asserted Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- **References:** SRS 16.2, 21.8.
- **Dependencies:** Q-BKP-001.

### Q-BKP-004 Activation instructions 4.3-ACT, CUTOVER-ACT and REL-ACC
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-2 [WS-PLAT] · **DP:** DP-25 (audit OD-12)
- **Phase/task:** 4.3 slices 6, 7; release acceptance G.
- **Question:** When to instruct automatic backup deletion, live company restore cutover, and accept encrypted-backup evidence for release?
- **Why:** All three stay fail-closed by decision.
- **Decisions:** D-227, D-229, D-088.
- **Evidence:** VERIFIED(`hasm-query owner-open` rows 4.3-ACT, CUTOVER-ACT, REL-ACC).
- **Options:** instruct / defer.
- **Answer:** PROPOSED: defer to Beta preparation; deletion only with an approved retention policy per installation.
- **ChatGPT review:** CONDITIONAL — Recommend the existing proposed answer: defer to Beta preparation; deletion only with an approved retention policy per installation.. Preserve all exact-head, independent-review, legal/professional and activation prerequisites; no authorization or evidence is asserted.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: Beta preparation · Responsible: Owner. Binding conditions: Deletion only with approved retention; legal evidence (Q-SEC-003) Evidence to close: Activation instruction with exact-head evidence
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- **References:** SRS 16.
- **Dependencies:** Q-SEC-003, Q-BKP-003.

### Q-BKP-005 How scheduled backups are triggered
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-2 [WS-PLAT]
- **Phase/task:** 4.3 slice 4 (D-069 operator scheduling), installer.
- **Question:** SRS 16.1 requires scheduled backups; D-069 relies on the operator's OS scheduler. Does the installer register the schedule (Windows Task Scheduler / systemd timer) and does the UI show status?
- **Why:** Customers will not configure OS schedulers by hand.
- **Decisions:** D-069; D-071.
- **Evidence:** VERIFIED(docs/DECISIONS.md D-069 title).
- **Options:** installer-registered schedule / manual.
- **Answer:** PROPOSED: installer registers a daily default schedule; status visible to administrators; changing the schedule through an admin command.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: installer registers a daily default schedule; status visible to administrators; changing the schedule through an admin command.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: before slice starts · Responsible: Lead (D-048). Binding conditions: Lead confirms against code before implementation Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** SRS 16.1.
- **Dependencies:** Q-WIN-003, Q-LNX-003.

### Q-BKP-006 Offline recovery key generation and custody at installation
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-2 [WS-PLAT]
- **Phase/task:** 4.3 slice 5 (D-085, D-087, D-089); installer.
- **Question:** Is generation of the offline recovery key pair and an acknowledged custody step mandatory before the first backup of a production installation?
- **Why:** Unencrypted sets are DEV/TEST only (D-088).
- **Decisions:** D-085, D-087, D-088.
- **Evidence:** VERIFIED(docs/DECISIONS.md D-085, D-088).
- **Options:** mandatory / optional.
- **Answer:** PROPOSED: mandatory wizard step with export to removable media and an acknowledgement recorded in audit.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: mandatory wizard step with export to removable media and an acknowledgement recorded in audit.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: before slice starts · Responsible: Lead (D-048). Binding conditions: Lead confirms against code before implementation Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** SRS 16.1.
- **Dependencies:** Q-WIN-003.

### Q-BKP-007 RPO/RTO and retention defaults
- **Status:** APPROVED · **Class:** TECH · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-2 [WS-PLAT]
- **Phase/task:** 4.3.
- **Question:** Are RPO/RTO promised values?
- **Why:** Reference.
- **Decisions:** SRS 16.4; D-073 (measured, not promised); D-086 (daily at least 7, weekly at least 4, month/year-end per legal policy).
- **Evidence:** VERIFIED(docs/DECISIONS.md D-073, D-086).
- **Options:** n/a (answered).
- **Answer:** APPROVED.
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: none · Responsible: Lead (D-048). Binding conditions: Original implementation/authorization conditions stay Evidence to close: none (approved)
- **References:** SRS 16.4.
- **Dependencies:** none.

## UPD: updates

### Q-UPD-001 Update-signing key generation ceremony and custodian
- **Status:** OPEN · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** release · **Batch:** BATCH-2 [WS-PLAT]
- **Phase/task:** 4.4 signing; audit B-36.
- **Question:** Who generates the dedicated publisher update-signing key, when, and where is it kept offline?
- **Why:** D-231 sets the rule; the act and the custodian are owner matters.
- **Decisions:** D-231.
- **Evidence:** VERIFIED(docs/DECISIONS.md D-231).
- **Options:** owner act.
- **Answer:** OPEN: owner names the custodian; Cloud provides the ceremony runbook.
- **ChatGPT review:** OPEN — Recommend owner as accountable custodian with documented offline recovery and dedicated update key; Cloud prepares existing ceremony runbook. No real key generation, custody or signature claimed; actual owner appointment and ceremony remain required.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: release · Needed at: before RC · Responsible: Owner. Binding conditions: No key generated or custody claimed Evidence to close: Named custodian + ceremony record
- **Final resolution (PO 2026-12-14/15, D-637):** Dedicated publisher signing key under owner-controlled offline custody; the procedure is prepared; no production key is generated or exposed by agents. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- **Owner decision (2026-12-14):** D8: Defer commercial pricing, procurement, certificate purchases, hosting expenditure and customer Beta commitments to their milestones; continue independent implementation; Codex availability is not a blocker; keep existing Local tooling branches unmerged unless a genuine product dependency requires them. (recorded once in D-634 and `OWNER-DECISIONS-OUTSTANDING.md`; nothing here authorizes exact SQL, activation, spending or sign-off.)
- **References:** docs/RUNBOOK-KEY-ROTATION-AND-SUPPORT-BUNDLE.md.
- **Dependencies:** Q-UPD-002.

### Q-UPD-002 Code-signing certificate for installers and the desktop app
- **Status:** OPEN · **Class:** COMMERCIAL · **PO approval:** Y · **Blocks:** release · **Batch:** BATCH-2 [WS-PLAT] · **DP:** DP-21
- **Phase/task:** 4.5 E9, 4.4.
- **Question:** Procurement of an Authenticode certificate (OV/EV), issuing entity, and signing location.
- **Why:** "An owner matter" (E9); unsigned installers trigger SmartScreen warnings.
- **Decisions:** none.
- **Evidence:** VERIFIED(docs/PHASE-4.5-EARLY-PREVIEW-PLAN.md row E9).
- **Options:** OV / EV / cloud signing service.
- **Answer:** OPEN (commercial); recommendation to consider a cloud HSM-backed signing service so no private key sits on a build machine.
- **ChatGPT review:** OPEN — Recommend evaluate supported HSM/cloud signing service vs certificate with protected private key, based on legal entity eligibility, cost and Windows trust. Separate update and Authenticode keys. Do not procure or claim signing until owner selects provider and actual validation passes.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: release · Needed at: before RC · Responsible: Owner. Binding conditions: No procurement; separate update and Authenticode keys Evidence to close: Provider selection + signing run
- **Final resolution (PO 2026-12-14/15, D-637):** Implement the supported Windows signing procedure; certificate procurement is a release-stage owner action. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- **Owner decision (2026-12-14):** D8: Defer commercial pricing, procurement, certificate purchases, hosting expenditure and customer Beta commitments to their milestones; continue independent implementation; Codex availability is not a blocker; keep existing Local tooling branches unmerged unless a genuine product dependency requires them. (recorded once in D-634 and `OWNER-DECISIONS-OUTSTANDING.md`; nothing here authorizes exact SQL, activation, spending or sign-off.)
- **References:** D-231 (separate keys per purpose).
- **Dependencies:** Q-LIC-002.

### Q-UPD-003 Distribution channel for update packages
- **Status:** PROPOSED · **Class:** COMMERCIAL · **PO approval:** Y · **Blocks:** release · **Batch:** BATCH-2 [WS-PLAT]
- **Phase/task:** 4.4.
- **Question:** Where do customers download signed packages (licensing portal, website, support delivery on media)?
- **Why:** SRS 16.5 requires download or offline transfer; no channel is defined.
- **Decisions:** D-033; D-233.
- **Evidence:** VERIFIED(docs/SRS.md 16.5).
- **Options:** portal / website / media.
- **Answer:** PROPOSED: authenticated download area of the licensing portal, plus offline media through support.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: authenticated download area of the licensing portal, plus offline media through support.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: release · Needed at: RC · Responsible: Lead (D-048). Binding conditions: Lead confirms against code before implementation; portal download presupposes the undecided hosting choice (Q-LIC-002) Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later release gate stays tracked separately.
- **Owner decision (2026-12-14):** D8: Defer commercial pricing, procurement, certificate purchases, hosting expenditure and customer Beta commitments to their milestones; continue independent implementation; Codex availability is not a blocker; keep existing Local tooling branches unmerged unless a genuine product dependency requires them. (recorded once in D-634 and `OWNER-DECISIONS-OUTSTANDING.md`; nothing here authorizes exact SQL, activation, spending or sign-off.)
- **References:** SRS 16.5.
- **Dependencies:** Q-LIC-002.

### Q-UPD-004 Who applies updates; entitlement; rollback
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-2 [WS-PLAT]
- **Phase/task:** 4.4.
- **Question:** Reference.
- **Why:** Reference.
- **Decisions:** D-232 (named MFA admin plus independent approval); D-233 (entitlement); D-231 Q3 (no automatic rollback after reopening); D-177.
- **Evidence:** VERIFIED(docs/DECISIONS.md D-231..D-233).
- **Options:** n/a (answered).
- **Answer:** APPROVED.
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: none · Responsible: Lead (D-048). Binding conditions: Original implementation/authorization conditions stay Evidence to close: none (approved)
- **References:** SRS 16.5.
- **Dependencies:** none.

## WIN: Windows standalone and server installation

### Q-WIN-001 Installer exemption patch exact hash
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-2 [WS-PLAT] · **DP:** DP-18 (audit OD-5)
- **Phase/task:** 4.5 installer executors (`claude/lw-m12-installer`).
- **Question:** Authorize sha256 `fb900110...e86e` (revision 3); merge only after a passing Windows run.
- **Why:** The installer PR cannot be assembled otherwise.
- **Decisions:** PRE-MERGE-TARGET-VALIDATION (CLAUDE.md).
- **Evidence:** VERIFIED(`hasm-query owner-open` row OWNER-2026-12-14-INSTALLER-EXEMPTION-PATCH).
- **Options:** authorize / reject / revise.
- **Answer:** PROPOSED: authorize.
- **ChatGPT review:** CONDITIONAL — Recommend the existing proposed answer: authorize.. Preserve all exact-head, independent-review, legal/professional and activation prerequisites; no authorization or evidence is asserted.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: before slice starts · Responsible: Owner. Binding conditions: Authorize as proposed; target-platform validation (pre-merge rule): real-Windows evidence bound to the exact head before merge; a platform not available is NOT VERIFIED, never validated; independent review Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- **References:** docs/review-records/installer-exemption-patch-review.md.
- **Dependencies:** Q-WIN-005.

### Q-WIN-002 Installer layout questions Q1-Q12: acceptance of the concrete S1b solutions
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-2 [WS-PLAT] · **DP:** DP-23
- **Phase/task:** 4.5 E4-S1/S1b.
- **Question:** D-544 answered the direction and required concrete tested solutions for Q4, Q6, Q9, Q11 "before finalizing their implementation". Accept the S1b solutions (program-tree inheritance broken, preserved-set marker and journal chain, ancestor CreateChild rule, Logs strictness)?
- **Why:** DP-23 presents Q1-Q12 as undecided; D-544 already decided the direction.
- **Decisions:** D-544; D-531.
- **Evidence:** VERIFIED(docs/DECISIONS.md D-544; docs/PHASE-4.5-E4-INSTALLER-LAYOUT.md section 12 S1b).
- **Options:** accept / request changes.
- **Answer:** PROPOSED: accept, real-Windows verification still required. FINDING: DP-23 understates D-544.
- **ChatGPT review:** CONDITIONAL — Recommend the existing proposed answer: accept, real-Windows verification still required. FINDING: DP-23 understates D-544.. Preserve all exact-head, independent-review, legal/professional and activation prerequisites; no authorization or evidence is asserted.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: before slice starts · Responsible: Owner. Binding conditions: Accept; real-Windows verification still required; D-544: Q4, Q6, Q9 and Q11 are NOT final until a concrete tested solution is presented; finding: DP-23 understates D-544 Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- **References:** docs/PHASE-4.5-E4-INSTALLER-LAYOUT.md.
- **Dependencies:** Q-WIN-005.

### Q-WIN-003 Scope of the installation wizard (E6)
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-2 [WS-PLAT]
- **Phase/task:** 4.5 E6-E8, E10.
- **Question:** Which steps are mandatory: PostgreSQL (bundled or existing), system database, first administrator with MFA, first company, TLS certificate, recovery key, named security operator, backup schedule, licence/Trial step, desktop connection info?
- **Why:** SRS 2.6 lists wizard capabilities; several steps come from later decisions.
- **Decisions:** SRS 2.6; D-273 (wizard supports licensing); D-080; D-085.
- **Evidence:** VERIFIED(docs/PHASE-4.5-EARLY-PREVIEW-PLAN.md rows E6-E8).
- **Options:** list.
- **Answer:** PROPOSED: all listed steps, with Trial as the default licence path and a resumable, audited setup journal.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: all listed steps, with Trial as the default licence path and a resumable, audited setup journal.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: before slice starts · Responsible: Lead (D-048). Binding conditions: Lead confirms against code before implementation Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** SRS 2.6.
- **Dependencies:** Q-SEC-005, Q-BKP-006, Q-ADM-008.

### Q-WIN-004 Bundling PostgreSQL in the installer (E7)
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-2 [WS-PLAT]
- **Phase/task:** 4.5 E7 (deferred; existing PostgreSQL via E3 first).
- **Question:** Bundle a pinned PostgreSQL build (which major version) or require an existing installation?
- **Why:** SRS 2.6 supports local or external PostgreSQL; standalone customers need a bundled path.
- **Decisions:** SRS 2.6; D-084 (client/server version assertion).
- **Evidence:** VERIFIED(docs/PHASE-4.5-EARLY-PREVIEW-PLAN.md row E7). V-2 targets PostgreSQL 18.6 (docs/VERIFICATION-BACKLOG.md V-2).
- **Options:** bundle / existing only.
- **Answer:** PROPOSED: bundle the official PostgreSQL Windows binaries of one pinned major version (PostgreSQL License permits redistribution; licence review recorded), existing installations supported through E3.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: bundle the official PostgreSQL Windows binaries of one pinned major version (PostgreSQL License permits redistribution; licence review recorded), existing installations supported through E3.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: before slice starts · Responsible: Lead (D-048). Binding conditions: Lead confirms against code before implementation Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** PostgreSQL License (not re-read).
- **Dependencies:** Q-SEC-006.

### Q-WIN-005 Windows support matrix and validation environment
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** validation · **Batch:** BATCH-2 [WS-PLAT]
- **Phase/task:** V-1, V-2, B-17; Windows CI job (owner instruction needed for the workflow).
- **Question:** Which Windows versions are supported (Windows 10/11, Server 2019/2022/2025), who provides the clean VMs, and is a Windows CI job instructed?
- **Why:** No native evidence exists; pre-merge target validation requires real Windows.
- **Decisions:** D-626 (native acceptance at RC1); PRE-MERGE-TARGET-VALIDATION.
- **Evidence:** VERIFIED(docs/VERIFICATION-BACKLOG.md V-1, V-2 NOT VERIFIED).
- **Options:** matrix and environment.
- **Answer:** PROPOSED: Windows 11 and Server 2022 as tested targets, Windows 10 and Server 2019 best effort; owner VM for V-2 plus an instructed hosted Windows job for installer smoke tests.
- **ChatGPT review:** RECOMMEND — Recommend supported Windows 11 releases and Windows Server 2022/2025 as target matrix (validate each before support claim); Server 2019 conditional compatibility, Windows 10 not a normal supported production target after 14 Oct 2025 except explicitly verified supported ESU/LTSC case. Microsoft lifecycle https://learn.microsoft.com/en-us/lifecycle/products/windows-10-home-and-pro and https://learn.microsoft.com/en-us/lifecycle/products/windows-server-2025 . Existing target-platform validation rules remain.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: validation · Needed at: before installer validation · Responsible: Lead (D-048). Binding conditions: Each OS validated before any support claim; target-platform validation rule (D-626, pre-merge); native acceptance at RC1 (D-626) Evidence to close: Real-Windows runs per OS; matrix recorded
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later validation gate stays tracked separately.
- **References:** SRS 2.2.
- **Dependencies:** Q-QA-001.

### Q-WIN-006 Service account and data preservation on uninstall
- **Status:** APPROVED · **Class:** TECH · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-2 [WS-PLAT]
- **Phase/task:** 4.5 E4, E11.
- **Question:** Reference.
- **Why:** Reference.
- **Decisions:** D-544 (no data removal in Release 1, no user-profile roots, least privilege, handle-based deletion); D-531.
- **Evidence:** VERIFIED(docs/DECISIONS.md D-544).
- **Options:** n/a (answered).
- **Answer:** APPROVED.
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: none · Responsible: Lead (D-048). Binding conditions: Original implementation/authorization conditions stay Evidence to close: none (approved)
- **References:** none.
- **Dependencies:** none.

## LNX: Linux server installation

### Q-LNX-001 Linux server in Release 1 scope
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-2 [WS-PLAT] · **DP:** DP-24 (audit OD-14)
- **Phase/task:** 4.5; audit B-18 (the existing LW-M15 package is an API-reference package, not Linux).
- **Question:** SRS 2.4 places PostgreSQL on Windows Server or Linux Server; ARCHITECTURE section 2 says Windows Server and Linux Server support running the backend and databases "in suitable scenarios". Is a packaged, supported Linux backend deployment a Release 1 deliverable, or only Linux-hosted PostgreSQL?
- **Why:** No unit file, package or setup path exists; the audit treats it as "scope to confirm".
- **Decisions:** SRS 2.4; D-005; ARCHITECTURE 2.
- **Evidence:** VERIFIED(docs/SRS.md 2.4; docs/ARCHITECTURE.md line 39; docs/DECISIONS.md D-005 "Windows/Linux للسيرفر حسب الحاجة"). UNVERIFIED: absence of Linux packaging re-checked today (audit grep of 2026-12-14).
- **Options:** A backend and PostgreSQL on Linux supported (package plus systemd); B only PostgreSQL on Linux, backend on Windows.
- **Answer:** PROPOSED: A, since the approved documents name Linux for the backend; scope kept minimal (Q-LNX-002).
- **ChatGPT review:** RECOMMEND — Recommend A: Linux backend and PostgreSQL supported in Release 1, consistent with owner architecture; minimal server installer only, no Linux desktop scope.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: Sitting C/Batch-2 start · Responsible: Lead (D-048). Binding conditions: Accepted direction recorded: Linux backend + PostgreSQL minimal server (no Linux desktop); real-Linux validation (T-LNX-006) required before any support claim (pre-merge target validation, D-626) Evidence to close: Real-Linux run (T-LNX-006)
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** SRS 2.4.
- **Dependencies:** Q-LNX-002.

### Q-LNX-002 Linux distributions and packaging format
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-2 [WS-PLAT]
- **Phase/task:** Linux deployment package.
- **Question:** Which distributions (Ubuntu LTS, RHEL-compatible) and which format (tarball plus systemd unit, .deb, .rpm)?
- **Why:** Determines build and test effort.
- **Decisions:** none.
- **Evidence:** none in repository.
- **Options:** tarball / deb / rpm.
- **Answer:** PROPOSED: self-contained tarball plus a systemd unit and setup command, tested on Ubuntu 24.04 LTS and one RHEL-compatible release.
- **ChatGPT review:** RECOMMEND — Recommend Ubuntu 24.04 LTS as initial tested reference, self-contained tarball and systemd service; RHEL-compatible support only after actual validation. No new development environment; this is product deployment.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: before T-LNX-001 · Responsible: Lead (D-048). Binding conditions: RHEL-compatible only after actual validation Evidence to close: Real-distro validation
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** none.
- **Dependencies:** Q-LNX-003.

### Q-LNX-003 Setup equivalence on Linux (no graphical wizard)
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-2 [WS-PLAT]
- **Phase/task:** Linux deployment.
- **Question:** Is a scripted command-line setup with the same steps and checks as the Windows wizard acceptable for SRS 2.6?
- **Why:** SRS 2.6 asks for a setup wizard without naming the platform.
- **Decisions:** SRS 2.6.
- **Evidence:** VERIFIED(docs/SRS.md 2.6).
- **Options:** CLI setup / web-based first-run setup.
- **Answer:** PROPOSED: CLI setup reusing `Hasm.Admin` commands, same mandatory steps as Q-WIN-003.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: CLI setup reusing `Hasm.Admin` commands, same mandatory steps as Q-WIN-003.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: before slice starts · Responsible: Lead (D-048). Binding conditions: Lead confirms against code before implementation Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** SRS 2.6.
- **Dependencies:** Q-WIN-003.

### Q-LNX-004 Key protection and licence installation binding on Linux
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-2 [WS-LIC]
- **Phase/task:** 4.2 installation key pair (OS/TPM protection on Windows), E5.
- **Question:** Without DPAPI, how are installation keys protected and what binds a licence to a Linux installation (machine-id, TPM2 where present)?
- **Why:** The licensing architecture names OS/TPM protection designed for Windows.
- **Decisions:** D-566.
- **Evidence:** VERIFIED(docs/DECISIONS.md D-566 "installation key pair with proof of possession and OS/TPM protection").
- **Options:** design.
- **Answer:** PROPOSED: root-owned key file 0600 (TPM2 sealing if available), binding by installation key pair (not hardware fingerprint), transfers via support (D-035).
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: root-owned key file 0600 (TPM2 sealing if available), binding by installation key pair (not hardware fingerprint), transfers via support (D-035).. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: before slice starts · Responsible: Lead (D-048). Binding conditions: Lead confirms against code before implementation Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** none.
- **Dependencies:** Q-SEC-007.

## DSK: desktop (Tauri)

### Q-DSK-001 Offline drafts (4.7) and their migration
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-2 [WS-DSK]
- **Phase/task:** 4.7 (no code).
- **Question:** Which drafts may be created offline and how are unsynced drafts retained?
- **Why:** Reference; the needed migration is not authorized.
- **Decisions:** 4.7 row of 2026-12-11 (Q1 compatible sales/purchase/quotation/order/journal drafts, never offline approval, numbering, posting or stock change; Q2 encrypted retention until sync or discard, per user and company, revoke lost-device access, no remote-wipe claims); D-040.
- **Evidence:** VERIFIED(docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md row 4.7).
- **Options:** n/a (answered).
- **Answer:** APPROVED; the migration needs a later exact authorization.
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: implementation · Needed at: before slice starts · Responsible: Lead (D-048). Binding conditions: Original implementation/authorization conditions stay Evidence to close: none (approved)
- **References:** SRS 19.6.
- **Dependencies:** Q-ADM-010.

### Q-DSK-002 First-run backend address and the desktop CSP (E10)
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-2 [WS-DSK]
- **Phase/task:** 4.5 E10.
- **Question:** How does a desktop client learn the server address without weakening the build-time `connect-src` policy?
- **Why:** Central-server deployments need it; a security design is pending.
- **Decisions:** D-279.
- **Evidence:** VERIFIED(docs/PHASE-4.5-EARLY-PREVIEW-PLAN.md row E10).
- **Options:** A first-run dialog storing one validated HTTPS origin, CSP generated from it in the native layer; B installer-time configuration only.
- **Answer:** PROPOSED: A with B as the managed-deployment option; security review.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: A with B as the managed-deployment option; security review.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: before slice starts · Responsible: Lead (D-048). Binding conditions: Lead confirms against code before implementation Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** SRS 2.5.
- **Dependencies:** Q-SEC-005.

### Q-DSK-003 Printing from the desktop client
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-2 [WS-DSK]
- **Phase/task:** 3.26 print UI.
- **Question:** Server-rendered PDF opened in the OS viewer/print dialog, or direct printing (thermal printers)?
- **Why:** Thermal receipts often print directly.
- **Decisions:** none.
- **Evidence:** VERIFIED(src/backend/Hasm.Infrastructure/PrintTemplates/Layout/PrintLayoutModel.cs has thermal layout).
- **Options:** PDF / direct.
- **Answer:** PROPOSED: PDF in Release 1 for every paper size; direct thermal printing as a later platform adapter.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: PDF in Release 1 for every paper size; direct thermal printing as a later platform adapter.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: before slice starts · Responsible: Lead (D-048). Binding conditions: Lead confirms against code before implementation Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- **References:** CLAUDE.md platform adapters (printing allowed as adapter).
- **Dependencies:** Q-PRT-006.

### Q-DSK-004 Native acceptance timing
- **Status:** APPROVED · **Class:** PROFESSIONAL-VALIDATION/EXTERNAL-EVIDENCE · **PO approval:** N · **Blocks:** validation · **Batch:** BATCH-2 [WS-DSK]
- **Phase/task:** RM-9/RM-10, V-3.
- **Question:** When is owner native Windows/Tauri acceptance performed?
- **Why:** Reference.
- **Decisions:** D-626 (at RC1; automated native and hosted tests stay mandatory).
- **Evidence:** VERIFIED(docs/DECISIONS.md D-626).
- **Options:** n/a (answered).
- **Answer:** APPROVED.
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: validation · Needed at: RC1 validation · Responsible: Lead (D-048). Binding conditions: Original implementation/authorization conditions stay Evidence to close: none (approved)
- **References:** none.
- **Dependencies:** Q-QA-001.

## UI: user interface and localization

### Q-UI-001 Human Arabic terminology and content sign-off (V-5, V-6)
- **Status:** OPEN · **Class:** PROFESSIONAL-VALIDATION/EXTERNAL-EVIDENCE · **PO approval:** Y · **Blocks:** release · **Batch:** BATCH-2 [WS-UI]
- **Phase/task:** 4.8; learning content.
- **Question:** Who (an accountant fluent in Arabic) reviews terminology, field help and lessons, and when?
- **Why:** Only model reviews exist; nothing ships as reviewed without human sign-off.
- **Decisions:** D-338 (owner-approved Arabic list); glossary decisions D-359.
- **Evidence:** VERIFIED(docs/VERIFICATION-BACKLOG.md V-5, V-6, V-15).
- **Options:** same specialist as Q-ACC-017 / separate reviewer.
- **Answer:** OPEN: recommended to combine with the accounting specialist engagement; terms needing a decision include specific identification (V-15).
- **ChatGPT review:** OPEN — Recommend same qualified Arabic-speaking accounting specialist where suitable, otherwise separate reviewer; use approved glossary, review actual screens and help. Human signature and evidence remain pending.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: release · Needed at: RC · Responsible: Owner. Binding conditions: No human sign-off claimed Evidence to close: Signed review
- **Final resolution (PO 2026-12-14/15, D-637):** Prepare complete Arabic content and terminology; qualified human review is mandatory before commercial release. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- **Owner decision (2026-12-14):** D8: Defer commercial pricing, procurement, certificate purchases, hosting expenditure and customer Beta commitments to their milestones; continue independent implementation; Codex availability is not a blocker; keep existing Local tooling branches unmerged unless a genuine product dependency requires them. (recorded once in D-634 and `OWNER-DECISIONS-OUTSTANDING.md`; nothing here authorizes exact SQL, activation, spending or sign-off.)
- **References:** docs/UI-JOURNAL-TERMINOLOGY-MAP.md; R-07.
- **Dependencies:** Q-ACC-017, Q-UI-002.

### Q-UI-002 Authoritative Arabic IFRS terminology source (R-07)
- **Status:** OPEN · **Class:** LEGAL-REG-RESEARCH · **PO approval:** N · **Blocks:** validation · **Batch:** BATCH-2 [WS-UI]
- **Phase/task:** 3.13 screens and reports labels.
- **Question:** Obtain the official Arabic IFRS translation terms (revenue, contract asset, cost formulas, monetary item, exchange difference).
- **Why:** Host refused; terms are needed for consistent labels.
- **Decisions:** none.
- **Evidence:** VERIFIED(docs/ACCOUNTING-EXTERNAL-RESEARCH-REQUESTS.md R-07).
- **Options:** none until source.
- **Answer:** OPEN: owner or ChatGPT supplies R-07 (RP-09).
- **ChatGPT review:** OPEN — SOCPA Arabic IAS 2 and IAS 21 material located: https://socpa.org.sa/getattachment/Socpa/Professional-standards/Accounting-standards/Endorsed/20-IAS-2-2025.pdf.aspx?lang=ar-SA and https://socpa.org.sa/SOCPA/files/8e/8e2f45e9-1902-484d-bfb4-6d745deb2cfd.pdf . These are source leads, not a fully extracted verified glossary. Recommend existing approved terminology until Arabic text of relevant standards (including IFRS 15) and human review are recorded.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: validation · Needed at: before V-5/V-6 · Responsible: Owner/specialist. Binding conditions: Keep approved terminology until human-reviewed Arabic text recorded Evidence to close: Recorded Arabic standard text + review
- **Final resolution (PO 2026-12-14/15, D-637):** Authoritative Arabic accounting terminology where verified; one consistent glossary; no claim of an official translation without evidence. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- **References:** R-07.
- **Dependencies:** Q-UI-001.

### Q-UI-003 German interface in Release 1
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** none · **Batch:** BATCH-2 [WS-UI]
- **Phase/task:** Revision 6 (D-424, D-426, D-436, D-438).
- **Question:** Does Release 1 ship a German interface language, or only Arabic and English (SRS 1, 13.5)?
- **Why:** Revision 6 production implementation was authorized (2026-12-05), but only AR and EN are bundled; shipping German adds translation, QA and support scope.
- **Decisions:** owner directive 2026-12-05 point (2); D-438 (bundled languages only).
- **Evidence:** VERIFIED(docs/INTEGRATION-STATUS.md row OWNER-2026-12-05-SESSION-DIRECTIVES; docs/DECISIONS.md D-438).
- **Options:** AR/EN only / AR/EN/DE.
- **Answer:** PROPOSED: AR and EN only for Release 1; German stays prepared and unbundled.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: AR and EN only for Release 1; German stays prepared and unbundled.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: none · Needed at: none · Responsible: Lead (D-048). Binding conditions: Lead confirms against code before implementation Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later none gate stays tracked separately.
- **References:** SRS 1, 13.5.
- **Dependencies:** none.

### Q-UI-004 Codex repository access and activation (V-52)
- **Status:** OPEN · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-2 [WS-UI]
- **Phase/task:** UI capacity (Codex out of usage until 2026-12-19 per the lead, UNVERIFIED).
- **Question:** Confirm Codex's access form and whether any activation mechanism is enabled.
- **Why:** The UI lane is the binding calendar constraint in the audit model.
- **Decisions:** D-617.
- **Evidence:** VERIFIED(docs/VERIFICATION-BACKLOG.md V-52).
- **Options:** owner act.
- **Answer:** OPEN.
- **ChatGPT review:** OPEN — Recommend existing Codex access/role only, UI design/fidelity support within Batch 2, no third development track or new activation tooling. Actual access/availability remains owner/lead evidence.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: implementation · Needed at: before slice starts · Responsible: Owner. Binding conditions: Remains open; acceptance closes nothing Evidence to close: Recorded decision/answer + tests
- **Final resolution (PO 2026-12-14/15, D-637):** Codex is optional and not a dependency of any slice. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- **Owner decision (2026-12-14):** D8: Defer commercial pricing, procurement, certificate purchases, hosting expenditure and customer Beta commitments to their milestones; continue independent implementation; Codex availability is not a blocker; keep existing Local tooling branches unmerged unless a genuine product dependency requires them. (recorded once in D-634 and `OWNER-DECISIONS-OUTSTANDING.md`; nothing here authorizes exact SQL, activation, spending or sign-off.)
- **References:** docs/COORDINATION.md.
- **Dependencies:** none.

### Q-UI-005 Baseline of the cash-voucher reference (CV-REF) for UI fidelity closure
- **Status:** OPEN · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** validation · **Batch:** BATCH-2 [WS-UI]
- **Phase/task:** UI fidelity closure (task T-UI-001); added by the 2026-12-14 reconciliation (no earlier register entry matched).
- **Question:** Supply an approved standalone cash-voucher editor reference, or accept production-only evidence for the cash voucher screen?
- **Why:** No approved CV-REF reference exists, so design fidelity evidence for that screen cannot be compared against an approved design.
- **Decisions:** none recorded (docs/OWNER-DECISION-PACKAGE-2026-12-13.md item U-4 lists it as open).
- **Evidence:** VERIFIED(docs/OWNER-DECISION-PACKAGE-2026-12-13.md U-4).
- **Options:** A supply the artwork; B accept production-only evidence.
- **Answer:** OPEN: owner choice between A and B; no proposal beyond the two options.
- **ChatGPT review:** OPEN — Recommend A: use an owner-approved standalone reference if available; otherwise production evidence can demonstrate behavior but not claim visual fidelity to nonexistent artwork. Cloud/Codex prepares a proposed reference using existing design system; owner approval and AR/EN geometry evidence remain required.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: validation · Needed at: RC1 validation · Responsible: Owner. Binding conditions: Remains open; acceptance closes nothing Evidence to close: Recorded decision/answer + tests
- **Final resolution (PO 2026-12-14/15, D-637):** Option B. Codex Revision 5 design system and the F-4 voucher pattern are the authoritative design baseline for cash receipt/payment vouchers; no standalone artwork per voucher screen; production screenshots independently compared with the shared baseline are accepted design-validation evidence (AR RTL/EN LTR, responsive, keyboard, scrollbars, calculator, geometry at 1920x1080, 1366x768, 960x600); real defects fixed; pixel-exact fidelity against nonexistent artwork is never claimed; Codex availability is not a blocker. Design-choice question CLOSED. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- **Owner decision (2026-12-14):** D8: Defer commercial pricing, procurement, certificate purchases, hosting expenditure and customer Beta commitments to their milestones; continue independent implementation; Codex availability is not a blocker; keep existing Local tooling branches unmerged unless a genuine product dependency requires them. (recorded once in D-634 and `OWNER-DECISIONS-OUTSTANDING.md`; nothing here authorizes exact SQL, activation, spending or sign-off.)
- **References:** docs/OWNER-DECISION-PACKAGE-2026-12-13.md; docs/DESIGN-FIDELITY-DOD.md.
- **Dependencies:** none.

## QA: testing, performance, release acceptance

### Q-QA-001 Reference environment and data for performance validation (5.1)
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** validation · **Batch:** BATCH-2 [WS-REL] · **DP:** DP-24
- **Phase/task:** 5.1 real run (B-33).
- **Question:** Who provides the 8 vCPU / 32 GB / 500 GB SSD environment and when?
- **Why:** No reference run exists; stage-3 thresholds have no verdict.
- **Decisions:** SRS 18.1-18.3; D-038.
- **Evidence:** VERIFIED(docs/owner-requests/LW-M12-OWNER-REQUESTS.md OD-PERF).
- **Options:** owner hardware / rented cloud VM of the same size.
- **Answer:** PROPOSED: a rented cloud VM matching the spec is acceptable for the reference run if the owner agrees; by RC.
- **ChatGPT review:** CONDITIONAL — Recommend existing matching reference environment, local or rented VM only if needed and owner authorizes cost. No new development infrastructure. Measure real 50-concurrent-session scenarios per approved SRS; no performance claim without execution.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: validation · Needed at: RC · Responsible: Owner. Binding conditions: Owner authorizes cost; no performance claim without run Evidence to close: Executed run report
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the validation gate (table E) is outstanding.
- **Owner decision (2026-12-14):** D8: Defer commercial pricing, procurement, certificate purchases, hosting expenditure and customer Beta commitments to their milestones; continue independent implementation; Codex availability is not a blocker; keep existing Local tooling branches unmerged unless a genuine product dependency requires them. (recorded once in D-634 and `OWNER-DECISIONS-OUTSTANDING.md`; nothing here authorizes exact SQL, activation, spending or sign-off.)
- **References:** SRS 18.
- **Dependencies:** Q-QA-002.

### Q-QA-002 Performance thresholds of the load harness (OD-PERF)
- **Status:** APPROVED · **Class:** TECH · **PO approval:** N · **Blocks:** validation · **Batch:** BATCH-2 [WS-REL]
- **Phase/task:** 5.1 stage 3.
- **Question:** Which P95 thresholds judge the run?
- **Why:** Stage-3 thresholds are labelled proposals.
- **Decisions:** SRS 18.3 (search < 1 s, screen < 2 s, save/post invoice < 3 s, report < 5 s); D-038.
- **Evidence:** VERIFIED(docs/SRS.md 18.3).
- **Options:** n/a (answered by the SRS).
- **Answer:** APPROVED: the SRS values; harness thresholds must equal them.
- **ChatGPT review:** PRESERVE — Retain the cited existing decision without reopening it. Any remaining implementation, authorization, applicability or validation condition in the original entry remains binding.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: validation · Needed at: RC1 validation · Responsible: Lead (D-048). Binding conditions: Original implementation/authorization conditions stay Evidence to close: none (approved)
- **References:** SRS 18.3.
- **Dependencies:** Q-QA-001.

### Q-QA-003 Milestone definitions and the acceptance signatory
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** release · **Batch:** BATCH-2 [WS-REL]
- **Phase/task:** 5.3.
- **Question:** Confirm the Internal Alpha / Customer Beta / RC / Production definitions (assumed from docs/RELEASE-FORECAST-2026-12-04.md) and who signs Release 1 acceptance.
- **Why:** The audit marks the milestone definitions as an ASSUMPTION.
- **Decisions:** owner-reserved final acceptance (CLAUDE.md).
- **Evidence:** VERIFIED(docs/PROGRESS-AUDIT-2026-12-14.md section 11 "ASSUMPTION that they are still the owner's milestones").
- **Options:** confirm / redefine.
- **Answer:** PROPOSED: confirm as written; the owner is the only signatory.
- **ChatGPT review:** CONDITIONAL — Recommend the existing proposed answer: confirm as written; the owner is the only signatory.. Preserve all exact-head, independent-review, legal/professional and activation prerequisites; no authorization or evidence is asserted.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: release · Needed at: RC · Responsible: Owner. Binding conditions: Confirm as written: the owner is the only signatory of final acceptance (owner-reserved); no agent, reviewer or CI result substitutes for it Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the release gate (table E) is outstanding.
- **Owner decision (2026-12-14):** D8: Defer commercial pricing, procurement, certificate purchases, hosting expenditure and customer Beta commitments to their milestones; continue independent implementation; Codex availability is not a blocker; keep existing Local tooling branches unmerged unless a genuine product dependency requires them. (recorded once in D-634 and `OWNER-DECISIONS-OUTSTANDING.md`; nothing here authorizes exact SQL, activation, spending or sign-off.)
- **References:** docs/RELEASE1-ACCEPTANCE.md.
- **Dependencies:** none.

### Q-QA-004 Mapping of SRS scenarios 21.1-21.10 to automated tests
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** release · **Batch:** both [WS-REL]
- **Phase/task:** 5.3 acceptance B.
- **Question:** Which existing E2E/PostgreSQL tests prove each scenario and which need new tests or drills?
- **Why:** Mapping not verified.
- **Decisions:** none.
- **Evidence:** VERIFIED(docs/PROGRESS-AUDIT-2026-12-14.md section 16 row B).
- **Options:** n/a.
- **Answer:** PROPOSED: a traceability table in docs/RELEASE1-ACCEPTANCE.md maintained by Cloud.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: a traceability table in docs/RELEASE1-ACCEPTANCE.md maintained by Cloud.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: release · Needed at: RC · Responsible: Lead (D-048). Binding conditions: Lead confirms against code before implementation Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later release gate stays tracked separately.
- **References:** SRS 21.
- **Dependencies:** none.

### Q-QA-005 User and administrator documentation
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** release · **Batch:** BATCH-2 [WS-REL]
- **Phase/task:** acceptance J.
- **Question:** Languages, format (PDF, in-app help, web) and minimum content (installation, backup/restore, licensing, updates, daily operations).
- **Why:** Acceptance J is not met; no guide exists.
- **Decisions:** none.
- **Evidence:** VERIFIED(docs/RELEASE1-ACCEPTANCE.md section J).
- **Options:** format choices.
- **Answer:** PROPOSED: Arabic and English PDF guides plus the existing in-app assistance; human sign-off per Q-UI-001.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: Arabic and English PDF guides plus the existing in-app assistance; human sign-off per Q-UI-001.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: release · Needed at: RC · Responsible: Lead (D-048). Binding conditions: Lead confirms against code before implementation Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later release gate stays tracked separately.
- **References:** SRS 13.5.
- **Dependencies:** Q-UI-001.

### Q-QA-006 Beta customers and real data
- **Status:** OPEN · **Class:** COMMERCIAL · **PO approval:** Y · **Blocks:** release · **Batch:** BATCH-2 [WS-REL]
- **Phase/task:** Customer Beta milestone.
- **Question:** Is there a pilot customer for Beta, with which data and deployment model?
- **Why:** "Customer Beta" assumes a customer; migration and Windows validation depend on real data.
- **Decisions:** none.
- **Evidence:** none in the repository (UNVERIFIED).
- **Options:** owner act.
- **Answer:** OPEN.
- **ChatGPT review:** OPEN — Recommend internal synthetic-data Beta first, then opt-in pilot only with explicit customer agreement, lawful data handling, backups and scope limits. No pilot customer identified or contacted; real-data use remains open.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: release · Needed at: Beta · Responsible: Owner. Binding conditions: No pilot contacted; production customer data not authorized Evidence to close: Owner decision
- **Final resolution (PO 2026-12-14/15, D-637):** Synthetic test data only; no Beta customer or real data is required. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- **Owner decision (2026-12-14):** D8: Defer commercial pricing, procurement, certificate purchases, hosting expenditure and customer Beta commitments to their milestones; continue independent implementation; Codex availability is not a blocker; keep existing Local tooling branches unmerged unless a genuine product dependency requires them. (recorded once in D-634 and `OWNER-DECISIONS-OUTSTANDING.md`; nothing here authorizes exact SQL, activation, spending or sign-off.)
- **References:** none.
- **Dependencies:** Q-MIG-005.

### Q-QA-007 Upgrade path from preview installations
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** validation · **Batch:** BATCH-2 [WS-PLAT]
- **Phase/task:** 4.4/4.5; Windows preview (docs/WINDOWS-PREVIEW*.md).
- **Question:** Must existing internal preview installations upgrade in place to 1.0, or are they reinstalled?
- **Why:** Upgrade tests are mandatory (SRS 18.4); preview data may be test data only.
- **Decisions:** SRS 18.4; D-302.
- **Evidence:** VERIFIED(docs/DECISIONS.md D-302 title "Windows internal-preview upgrade helper").
- **Options:** upgrade / reinstall.
- **Answer:** PROPOSED: previews are reinstalled; upgrade tests run from the first released version onward plus one rehearsal from the last preview.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: previews are reinstalled; upgrade tests run from the first released version onward plus one rehearsal from the last preview.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: validation · Needed at: RC1 validation · Responsible: Lead (D-048). Binding conditions: Lead confirms against code before implementation Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later validation gate stays tracked separately.
- **References:** SRS 18.4.
- **Dependencies:** Q-WIN-005.

### Q-QA-008 Screen-reader evidence (V-3)
- **Status:** OPEN · **Class:** PROFESSIONAL-VALIDATION/EXTERNAL-EVIDENCE · **PO approval:** Y · **Blocks:** release · **Batch:** BATCH-2 [WS-UI]
- **Phase/task:** 4.8, RC.
- **Question:** Who performs NVDA/JAWS/Narrator testing on Web and Tauri (WebView2)?
- **Why:** Only axe scans exist.
- **Decisions:** D-379, D-413.
- **Evidence:** VERIFIED(docs/VERIFICATION-BACKLOG.md V-3).
- **Options:** owner / external tester.
- **Answer:** OPEN (owner arranges; Cloud provides the script of screens).
- **ChatGPT review:** OPEN — Recommend qualified tester using NVDA/Narrator on Web and Tauri, JAWS where required/available; use existing test script, capture versions and reproducible evidence. No accessibility sign-off claimed.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: release · Needed at: RC · Responsible: Owner. Binding conditions: Remains open; acceptance closes nothing Evidence to close: Recorded decision/answer + tests
- **Final resolution (PO 2026-12-14/15, D-637):** Real Windows screen-reader validation (web and desktop) is part of the final acceptance plan. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- **Owner decision (2026-12-14):** D8: Defer commercial pricing, procurement, certificate purchases, hosting expenditure and customer Beta commitments to their milestones; continue independent implementation; Codex availability is not a blocker; keep existing Local tooling branches unmerged unless a genuine product dependency requires them. (recorded once in D-634 and `OWNER-DECISIONS-OUTSTANDING.md`; nothing here authorizes exact SQL, activation, spending or sign-off.)
- **References:** WCAG 2.2 AA.
- **Dependencies:** Q-DSK-004.

### Q-QA-009 Security review closure for release (5.2)
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** release · **Batch:** BATCH-2 [WS-SEC]
- **Phase/task:** 5.2 independent review of the hardening head.
- **Question:** When is the independent 5.2 review run (on which head) and what is its scope?
- **Why:** Acceptance H requires no open Critical/High and a closed review.
- **Decisions:** D-039; "Security" row of 2026-12-11 (fix every Critical/High and security-relevant Medium before affected activation).
- **Evidence:** VERIFIED(docs/RELEASE1-ACCEPTANCE.md section H).
- **Options:** n/a.
- **Answer:** PROPOSED: on the RC head after SA-04/SA-05 and licensing re-review; Opus.
- **ChatGPT review:** RECOMMEND — Recommend the existing proposed answer: on the RC head after SA-04/SA-05 and licensing re-review; Opus.. Lead confirms compatibility with approved requirements and current code before implementation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: release · Needed at: RC · Responsible: Lead (D-048). Binding conditions: Lead confirms against code before implementation Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later release gate stays tracked separately.
- **References:** docs/SECURITY-AUDIT-5.2-PREP-2026-12-11.md.
- **Dependencies:** Q-SEC-002, Q-LIC-001.
