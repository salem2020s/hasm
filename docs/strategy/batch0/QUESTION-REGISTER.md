# Batch 0 question register (WORK IN PROGRESS)

Incomplete checkpoint; see README.md when complete.

## ACC: accounting, journal posting, reversals, periods, closing

### Q-ACC-001 Order and form of the instruction that opens the D-214 posting gates
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** TBD [WS-POST] · **DP:** DP-11 (audit OD-1)
- **Phase/task:** 3.13 effects, 3.14 S2b/S3b, 3.15 S7-S12, 3.16 B2-B6, 3.17 B1-B6, 3.19 entries, 3.22 posting; audit B-19, package CP-3.
- **Question:** In which order may posting paths be activated, and is one staged instruction (each gate opened only when its own review record is bound to the exact head) acceptable, or does every gate need its own instruction?
- **Why:** Nothing posts in production today; every financial path is merged inert or wired-gated. Without an activation instruction Customer Beta is impossible.
- **Decisions:** D-214 (posting closed until recorded independent accounting and security reviews), P2 of 2026-12-11 (stays closed until PA-3, PA-7, authorization and review prerequisites are done; do not re-ask), D-618 (activation gates closed), D-619 (no blanket authorization).
- **Evidence:** VERIFIED(docs/DECISIONS.md D-214, D-618, D-619); VERIFIED(docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md row P2); VERIFIED(src/backend/Hasm.Api/Company/CommercialEndpoints.cs registers only `purchase_order`, per docs/PROGRESS-AUDIT-2026-12-14.md 7.1).
- **Options:** A one consolidated staged instruction (3.14 vouchers and transfers, 3.13 effects, purchase, sales, receipts/payments, cheques, clearing), each gate opened only after its review record is bound to the exact head; B a separate instruction per gate; C keep everything closed until V-13 professional validation.
- **Answer:** PROPOSED: A with the evidence discipline of B (D-619 is respected because each gate still needs its exact-head evidence); C only as a Production (not Beta) condition. P2 forbids re-asking whether to open; this question asks only order and form.
- **References:** SRS 5.2, 19.2-19.3; docs/PHASE-3.14.md; docs/PHASE-3.14-PRE-ACTIVATION-GAP-AUDIT.md.
- **Dependencies:** Q-CASH-002, Q-ACC-005, Q-ADM-001 (presets), Q-ACC-017 (V-13), every per-module activation question.

### Q-ACC-002 Correction of posted entries: reversal versus adjustment
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** TBD [WS-POST]
- **Phase/task:** all posting phases.
- **Question:** May a posted entry or posted document be edited or deleted, and how is it corrected?
- **Why:** Every posting module needs the correction path.
- **Decisions:** SRS 5.3, 19.3, 21.2; D-009; D-051 (cancel only before any effect); D-044 (back-dated compensation by separate entries).
- **Evidence:** VERIFIED(docs/SRS.md section 5, 19); VERIFIED(docs/DECISIONS.md D-009, D-051, D-044).
- **Options:** n/a (answered).
- **Answer:** APPROVED: never edited or deleted; corrected by an independent reversal or adjustment document with references, approvals and audit.
- **References:** SRS 21.2.
- **Dependencies:** Q-ACC-003, Q-CDF-001.

### Q-ACC-003 Date of a reversal journal
- **Status:** APPROVED · **Class:** ACCT-RESEARCH · **PO approval:** N · **Blocks:** none · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.2C ledger (done), every reversal family.
- **Question:** May a reversal be dated before its original, and how are year-end closing and opening entries reversed?
- **Why:** Reversal families of later modules (vouchers, commercial, cheques) reuse the rule.
- **Decisions:** P1-6 (ACCOUNTING-STANDARDS entry), D-455 (R1/R2, company 0055), D-476 (R3, company 0058, `reversal_before_original`).
- **Evidence:** VERIFIED(docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md P1-6); VERIFIED(docs/DECISIONS.md D-455, D-476).
- **Options:** n/a (answered).
- **Answer:** APPROVED: never before the original; closed periods respected; closing and opening reversals carry the date of the reversed entry.
- **References:** IAS 8 (recollection only, see Q-ACC-004).
- **Dependencies:** Q-ACC-004, Q-ACC-021.

### Q-ACC-004 Prior-period errors: correction only, or restatement of comparatives
- **Status:** PROPOSED · **Class:** ACCT-RESEARCH · **PO approval:** Y · **Blocks:** validation · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.2C closing (done), 3.3 statements; release validation.
- **Question:** When an error in a Final Closed year is found, does Release 1 only post a correction in the current open period, or must it also restate comparatives (IAS 8 retrospective restatement)?
- **Why:** P1-6 records the restatement procedure as PENDING-EVIDENCE; Final Closed periods accept no posting (SRS 19.5), so a restatement can only be a presentation feature.
- **Decisions:** P1-6 ("prior-period errors go through separately controlled correction and restatement procedures"; restatement PENDING-EVIDENCE); SRS 19.5.
- **Evidence:** VERIFIED(docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md P1-6). UNVERIFIED: whether any restatement presentation exists in the statement engine (not found by name).
- **Options:** A correction in the current open period with a reference to the original and a disclosure note only; B A plus a presentation-only restated comparative column in statements; C reopen the closed year.
- **Answer:** PROPOSED: A for Release 1, B recorded as a compliance gap for V-13 review; C contradicts SRS 19.5 for Final Closed periods.
- **References:** IAS 8 (text not recorded as read in S-2 for this point: PENDING-EVIDENCE); Syrian applicability R-01.
- **Dependencies:** Q-ACC-017.

### Q-ACC-005 Posting into Soft Closed periods (PA-1)
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** implementation · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.14 S2b/S3b soft-closed rule (gap (b) of the pre-activation audit).
- **Question:** Who may approve or reverse a voucher or transfer dated in a Soft Closed period?
- **Why:** Both cash posting services refuse soft-closed periods outright today; the approved rule is not built.
- **Decisions:** D-157; D-545 (PA-1 "yes").
- **Evidence:** VERIFIED(docs/PHASE-3.14-PRE-ACTIVATION-GAP-AUDIT.md rows (b), PA-1; `CashVoucherPostingService.cs` 128 calls `allowSoftClosed: false`).
- **Options:** n/a (answered).
- **Answer:** APPROVED: the approver or reverser must hold the existing `company.journalsoftclosed.post` (company scope); no new code. Implementation still open (TECH).
- **References:** SRS 5.4.
- **Dependencies:** Q-ACC-001.

### Q-ACC-006 What blocks a period close, and is there a materiality threshold
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** activation · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.2C closing; close-readiness for 3.13 Pending, 3.17, 3.18, 3.20, 3.8C/3.8D.
- **Question:** Which unresolved items block Soft or Final close (accounting Pending documents, V-12 rounding residuals, unacknowledged reconciliation reversal flags, FX base residuals D-459, failed revaluation documents, pending recurring runs), and is any amount below a threshold "immaterial"?
- **Why:** SRS 5.5 and 21.4 require material pending differences to block close but name no threshold; each module adds its own blocker and they must be presented together.
- **Decisions:** SRS 5.5, 9.6, 21.4; D-216 (T-1); D-459; D-571 (S6 rounding tolerance zero); D-572 (reconciliation tolerance zero); D-548 (prevent period closure while effects unresolved).
- **Evidence:** VERIFIED(docs/DECISIONS.md D-459, D-571, D-572, D-548). UNVERIFIED: a single close-readiness report that lists every blocker family (not found).
- **Options:** A every unresolved item blocks (zero threshold), with one consolidated close-readiness report; B a configurable materiality threshold per company; C warning only.
- **Answer:** PROPOSED: A, consistent with the zero tolerances already decided; B would be a new accounting policy and is not recommended.
- **References:** SRS 5.5; IAS 1/IAS 8 materiality (not read: PENDING-EVIDENCE).
- **Dependencies:** Q-CDF-013 (V-12), Q-FX-001, Q-CASH-012.

### Q-ACC-007 Year-end carry-forward of inventory layers, open items and open documents
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.2C year end, 3.8D, 3.17, 3.18 (f).
- **Question:** SRS 5.6 requires carrying balances, layers and open documents without duplication or loss. Are cost layers and open receivable items carried by re-creation at year end, or do they continue unchanged while only the GL is closed and reopened by the opening entry?
- **Why:** 3.18 (f) and 3.17 allocation need a definite rule before year-end code changes.
- **Decisions:** SRS 5.6; D-455; D-459; D-018 (cost per item x warehouse).
- **Evidence:** VERIFIED(docs/SRS.md 5.6); VERIFIED(docs/PHASE-3.18.md row (f) "carry-forward of foreign + base"). UNVERIFIED: whether 3.2C re-creates anything besides the opening journal.
- **Options:** A layers, open items and open documents are continuous (no re-creation); only GL balances move through the closing/opening entries; B re-create opening layers and items per year.
- **Answer:** PROPOSED: A (no duplication by construction; B would create a second source of truth).
- **References:** SRS 5.6.
- **Dependencies:** Q-FX-001, Q-FX-011.

### Q-ACC-008 Back-dated posting: date permissions and limits
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** activation · **Batch:** TBD [WS-POST]
- **Phase/task:** every posting module; 3.2C approval policy conditions (OD-14); 3.8D.
- **Question:** SRS 4.2 requires permissions over "dates". Is back-dating into an Open period free for any poster, or does it need a permission or an approval condition (for example more than N days before today)?
- **Why:** The only date-related permission in the catalogue is `company.journalsoftclosed.post`; OD-14 lists back-dated posting as a risk class without a rule.
- **Decisions:** SRS 4.2, 9.5-9.7; OD-14 (risk classes added per module); D-020; D-044.
- **Evidence:** VERIFIED(src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs lines 120, 297: only `company.journalsoftclosed.post` is date-related); VERIFIED(docs/ROADMAP.md OD-14).
- **Options:** A no restriction inside Open periods; B a company-configurable approval condition "document date older than N days" in the existing policy engine (default off); C a dedicated back-date permission.
- **Answer:** PROPOSED: B (reuses the engine, no new permission, default off preserves current behaviour).
- **References:** SRS 4.2, 9.7.
- **Dependencies:** Q-ADM-003.

### Q-ACC-009 Inter-branch clearing account mapping and approver (AR-35 / P11)
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** implementation · **Batch:** TBD [WS-POST] · **DP:** DP-07 (audit OD-8)
- **Phase/task:** 3.22 (a) mapping, posting, settlements; audit B-25.
- **Question:** How are inter-branch clearing accounts mapped and who approves the mapping?
- **Why:** 3.22 posting waits for it. The progress audit and DP-07 treat it as OPEN because `docs/INTEGRATION-STATUS.md` (row OWNER-2026-12-14-CLEARING-BALANCE-MOVEMENT) says "still open".
- **Decisions:** P11 of the 2026-12-11 consolidated directive: "Explicit company-level inter-branch clearing mappings, maker-checker, no preset grants" (design); OWNER-2026-12-14-CLEARING-BALANCE-MOVEMENT (report semantics only).
- **Evidence:** VERIFIED(docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md row P11); VERIFIED(docs/OWNER-DECISIONS-FINAL-2026-12-10.md row P11 "3.22 waits", which predates the answer).
- **Options:** n/a (answered).
- **Answer:** APPROVED (direction, 2026-12-11): explicit company-level mapping, maker-checker, no preset grants. FINDING: the "still open" remark of 2026-12-14 contradicts the 2026-12-11 record; the owner is asked only to confirm that P11 of 2026-12-11 is the governing record (one-line confirmation, see OWNER-DECISIONS-OUTSTANDING).
- **References:** docs/ACCOUNTING-REFERENCE-PLAYBOOK.md AR-35 (ENG proposal).
- **Dependencies:** Q-ACC-010, Q-ACC-011.

### Q-ACC-010 Which transactions create inter-branch clearing entries
- **Status:** PROPOSED · **Class:** ACCT-RESEARCH · **PO approval:** Y · **Blocks:** implementation · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.22 posting.
- **Question:** Which events produce automatic due-to/due-from lines between branches: stock transfers between warehouses of different branches, cash transfers between branch cashboxes, a voucher of branch A settling a document of branch B, manual journals with lines in several branches?
- **Why:** D-156 posts every voucher line to the voucher's own branch "until 3.22"; 3.22 must define the replacement.
- **Decisions:** SRS 3.6 (settlements between branches); D-007; D-156; P11.
- **Evidence:** VERIFIED(docs/DECISIONS.md D-156 "every line posts to the voucher's own branch until 3.22 (Q11)").
- **Options:** A clearing lines only for explicitly cross-branch documents (transfers and cross-branch settlement), manual journals must balance per branch; B automatic clearing lines for any journal whose lines span branches; C no automatic lines, users post clearing manually.
- **Answer:** PROPOSED: A (deterministic, auditable, no hidden lines in manual journals); B only if the owner wants per-branch balanced trial balances for every journal (see Q-ACC-011).
- **References:** AR-35 (ENG proposal only).
- **Dependencies:** Q-ACC-009, Q-ACC-011, Q-INV-012.

### Q-ACC-011 Must each branch have a self-balancing trial balance
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.22, 3.23 branch reports.
- **Question:** Is a branch-level balance sheet / trial balance required to balance on its own (which forces clearing lines on every cross-branch effect), or is branch reporting only an analytical filter?
- **Why:** Decides whether 3.22 needs B of Q-ACC-010 and how 3.23 branch reports are labelled.
- **Decisions:** SRS 3.5-3.6, 13.1 (branch reports); REPORTING-REQUIREMENTS 10 ("branch-level reporting where authorized").
- **Evidence:** VERIFIED(docs/REPORTING-REQUIREMENTS.md section 3A item 10).
- **Options:** A analytical filter only (labelled "not self-balancing"); B self-balancing branches.
- **Answer:** PROPOSED: A for Release 1 unless the owner requires branch balance sheets; B is a larger posting change.
- **References:** none authoritative (management accounting choice).
- **Dependencies:** Q-ACC-010.

### Q-ACC-012 Formal consolidation versus simple aggregation
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** TBD [WS-FX]
- **Phase/task:** 3.24.
- **Question:** Is formal consolidation (eliminations, intercompany, FX consolidation) part of Release 1?
- **Why:** Scope of 3.24.
- **Decisions:** OD-1 / D-217.
- **Evidence:** VERIFIED(docs/ROADMAP.md OD-1; docs/DECISIONS.md D-217).
- **Options:** n/a (answered).
- **Answer:** APPROVED: simple aggregation only; never presented as consolidated statements.
- **References:** SRS 3.7-3.8.
- **Dependencies:** Q-FX-008.

### Q-ACC-013 Revenue recognition timing and Shape-2 (invoice-carried revenue)
- **Status:** APPROVED · **Class:** ACCT-RESEARCH · **PO approval:** N · **Blocks:** none · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.13 S4d3-5i/5j, 3.16 B3.
- **Question:** When is revenue recognised and which document carries it in separate mode?
- **Why:** Governs every sales posting path.
- **Decisions:** D-527 (ODP-02 = A, transfer of control, COGS per IAS 2.34); D-548 (O2 for Shape 2); P6/ESC-1 of 2026-12-11; D-471 P1-1; D-546.
- **Evidence:** VERIFIED(docs/DECISIONS.md D-527, D-548, D-546); VERIFIED(docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md P6/ESC-1).
- **Options:** n/a (answered).
- **Answer:** APPROVED: recognition at the evidenced transfer-of-control date, no forced invoice re-dating, no duplicate revenue, later invoicing is a reclassification; Syrian applicability PENDING-EVIDENCE (R-01).
- **References:** IFRS 15.31, 15.38, 15.105-108; IAS 2.34 (EVIDENCE READ, S-2).
- **Dependencies:** Q-ACC-017, Q-ACC-020.

### Q-ACC-014 Right-of-return model (ESC-2): how are expected returns estimated
- **Status:** PROPOSED · **Class:** ACCT-RESEARCH · **PO approval:** Y · **Blocks:** implementation · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.16 returns / ESC-2 design (`docs/ESC-1-ESC-2-ACCOUNTING-DESIGN.md`).
- **Question:** ESC-2 puts the IFRS 15 B20-B27 refund liability and recovery asset into Release 1 scope. Who determines the expected-return amount: a manual, approved company estimate per period, or a computed historical rate?
- **Why:** The model cannot be implemented without a measurement input; an invented statistical rule would be a new accounting policy.
- **Decisions:** ESC-2 of 2026-12-11 (in scope, separate from actual returns and statutory tax); D-203.
- **Evidence:** VERIFIED(docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md row ESC-2). UNVERIFIED: the measurement section of docs/ESC-1-ESC-2-ACCOUNTING-DESIGN.md (not read in full).
- **Options:** A manual estimate document per period and product group, independently approved, adjusted at each period end; B computed from historical return rates; C defer measurement (refund liability only on actual returns).
- **Answer:** PROPOSED: A (no invented algorithm, auditable); C would contradict ESC-2.
- **References:** IFRS 15 B20-B27 (EVIDENCE READ per D-527 record); Syrian applicability PENDING-EVIDENCE.
- **Dependencies:** Q-SAL-008, Q-ACC-017.

### Q-ACC-015 Rounding-residual reconciliation mechanism for partial deliveries (V-12)
- **Status:** PROPOSED · **Class:** ACCT-RESEARCH · **PO approval:** Y · **Blocks:** release · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.13 S4d-8 recovery, V-12.
- **Question:** How is an unresolved partial-delivery rounding residual (a document left Pending by the cumulative rule) resolved: which account, which approval, which document?
- **Why:** V-12 is a Release 1 acceptance item; internal development accepts the Pending state but release does not.
- **Decisions:** D-471 P1-3 and D-528 ODP-08 = B (cumulative rounding, unsupported composition Pending); D-353; FE-2 (configurable rounding handling as a future enhancement, D-313).
- **Evidence:** VERIFIED(docs/VERIFICATION-BACKLOG.md V-12 "OPEN: NOT IMPLEMENTED"); VERIFIED(docs/DECISIONS.md D-528).
- **Options:** A a dedicated base-only residual correction document posting to a company-mapped rounding account, maker-checker, mandatory reason, no automatic tolerance (mirrors Q-FX-001); B automatic write-off under a threshold; C keep Pending forever (blocks close).
- **Answer:** PROPOSED: A; B conflicts with the zero-tolerance decisions; C makes affected periods unclosable.
- **References:** OR-2 (IFRS contains no rounding rule; tax rounding PENDING-EVIDENCE).
- **Dependencies:** Q-TAX-002, Q-FX-001, Q-ACC-006.

### Q-ACC-016 Applicability of IFRS to Syrian unlisted entities (R-01 to R-03)
- **Status:** OPEN · **Class:** LEGAL-REG-RESEARCH · **PO approval:** Y · **Blocks:** release · **Batch:** TBD [WS-REL]
- **Phase/task:** all accounting phases; V-13, V-48.
- **Question:** Which accounting framework is legally required for the target customers (unlisted companies, traders, sole proprietors) in Syria: full IFRS, IFRS for SMEs, or national rules?
- **Why:** Every IFRS-based design conclusion is labelled "Syrian applicability PENDING-EVIDENCE"; a commercial release may not claim compliance without it (D-550, ODP-24).
- **Decisions:** D-550 (IFRS is the design reference, applicability pending); D-609; D-528 ODP-24; P14 of 2026-12-11.
- **Evidence:** VERIFIED(docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md F-1 "UNRESOLVED"); VERIFIED(docs/ACCOUNTING-EXTERNAL-RESEARCH-REQUESTS.md R-01 to R-03, hosts refused).
- **Options:** none can be proposed without the sources.
- **Answer:** OPEN: obtain R-02 (Companies Law 29/2011 financial-statement articles) and R-03 (Law 33/2009) texts; then the specialist confirms (Q-ACC-017). PENDING-EVIDENCE.
- **References:** F-1 (IFRS Syria profile, 2016), R-01..R-03.
- **Dependencies:** Q-ACC-017, Q-FX-003.

### Q-ACC-017 Engagement of a qualified Syrian accounting specialist (V-13, V-48)
- **Status:** PROPOSED · **Class:** PROFESSIONAL-VALIDATION/EXTERNAL-EVIDENCE · **PO approval:** Y · **Blocks:** release · **Batch:** TBD [WS-REL] · **DP:** DP-22 (audit OD-2)
- **Phase/task:** V-13, V-48; audit B-08.
- **Question:** When is the specialist engaged, and which sources does the owner supply?
- **Why:** Mandatory before commercial release (ODP-24, P14); calendar lead time is weeks; nothing in the repository can substitute it.
- **Decisions:** D-472, D-528 ODP-24, D-550, D-609, P14/ODP-24 of 2026-12-11.
- **Evidence:** VERIFIED(docs/VERIFICATION-BACKLOG.md V-13, V-48); VERIFIED(docs/ACCOUNTING-EXTERNAL-RESEARCH-REQUESTS.md R-09).
- **Options:** A engage now for a staged review (revenue, purchasing, tax, FX, valuation, opening balances); B engage at release candidate; (dropping it contradicts D-472 and is not offered).
- **Answer:** PROPOSED: A; Cloud prepares the consolidated package (about 24 agent-hours, audit B-08).
- **References:** RESEARCH-PLAN.md RP-01.
- **Dependencies:** most ACCT-RESEARCH questions.

### Q-ACC-018 Guard gap in migrations 0055/0058 for reversal rows inserted in status 5 or 6
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** TBD [WS-POST]
- **Phase/task:** OR-15; ODP-15.
- **Question:** Authorize the exact Class B guard migration that closes the gap when it is presented.
- **Why:** Direction approved, bytes not yet authorized; reversal integrity must hold before posting activation.
- **Decisions:** D-529 ODP-15 = A (direction only).
- **Evidence:** VERIFIED(docs/DECISIONS.md D-529); VERIFIED(docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md OR-15).
- **Options:** authorize the exact hash / request changes.
- **Answer:** PROPOSED: authorize after the independent database-safety review of the generated file; template "I authorize exact bytes sha256 <hash> of <path>".
- **References:** docs/MIGRATION-GUARD.md.
- **Dependencies:** Q-ACC-001.

### Q-ACC-019 Manual journals that credit a cash or bank account (overdraft check)
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** activation · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.14 PA-2.
- **Question:** The rule that refuses a manual journal overdrawing a ledger account bound to a cash or bank account is already live. PA-2 was confirmed only "conditionally after validating bank overdraft and cash-account scenarios". Which scenarios must pass before the condition is lifted?
- **Why:** D-545 leaves PA-2 conditional; the test list is not defined.
- **Decisions:** D-213; D-545 (PA-2 conditional); D-551; P13 (overdraft only via authorized facilities).
- **Evidence:** VERIFIED(docs/PHASE-3.14-PRE-ACTIVATION-GAP-AUDIT.md PA-2 and "behaviour change" note); VERIFIED(docs/DECISIONS.md D-545).
- **Options:** A the validation set: physical cashbox never negative, bank account with and without a facility, concurrent payments and transfers, reversal of a receipt that would overdraw, manual journal with mixed lines; B ratify without further tests.
- **Answer:** PROPOSED: A, recorded in docs/PHASE-3.14-PA2-VALIDATION-REPORT.md (exists; content not re-read: UNVERIFIED whether it already covers all five).
- **References:** SRS 10.1; D-213.
- **Dependencies:** Q-CASH-003.

### Q-ACC-020 Shape-2 recovery questions (S4d-8 Q1-Q10)
- **Status:** APPROVED · **Class:** ACCT-RESEARCH · **PO approval:** N · **Blocks:** none · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.13 S4d-8 R3-R7.
- **Question:** Recovery of approved, stock-issued documents that cannot post (creator attribution, mapping version, permissions, cancellation).
- **Why:** Activation criteria of S4d-8 depend on them.
- **Decisions:** ODP-25 (OR-3..OR-6 retained); P3, P4, P5 of 2026-12-11; D-528 ODP-04, ODP-05; D-554.
- **Evidence:** VERIFIED(docs/OWNER-DECISION-REPORT-2026-12-13.md line 205 "S4d-8 Q4/Q9/Q10 ... Q1-Q3 ... already decided"); VERIFIED(docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md P3-P5).
- **Options:** n/a (answered).
- **Answer:** APPROVED: keep D-348 creator attribution with separate audit of the recovery actor; refuse on mapping-version conflict; separate recover/resolve permissions, no preset grants, independent actors. Remaining S4d-8 Q5/Q8 per OR-8 stay PENDING-EVIDENCE/owner as recorded there (UNVERIFIED whether any is still live).
- **References:** OR-3..OR-8.
- **Dependencies:** Q-CDF-008.

### Q-ACC-021 Year-end close with foreign-currency base residuals (D-459 interim guard)
- **Status:** APPROVED · **Class:** ACCT-RESEARCH · **PO approval:** N · **Blocks:** none · **Batch:** TBD [WS-FX]
- **Phase/task:** 3.2C year end; 3.18 (f).
- **Question:** May a year be closed while a settled foreign position leaves a base residual?
- **Why:** Interim rule until 3.18 (f).
- **Decisions:** D-459; D-528 ODP-20 (policy part: D-459 stays the interim safeguard).
- **Evidence:** VERIFIED(docs/DECISIONS.md D-459, D-528).
- **Options:** n/a (answered).
- **Answer:** APPROVED: no; the guard stays until 3.18 (f) replaces it under exact authorization (Q-FX-011).
- **References:** IAS 21.23, 21.28 (EVIDENCE READ).
- **Dependencies:** Q-FX-001, Q-FX-011.
## CDF: commercial document lifecycle, numbering, recurring documents, notifications

### Q-CDF-001 Cancellation versus reversal of a commercial document
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.13 framework, 3.15, 3.16.
- **Question:** When may an approved document be cancelled instead of reversed?
- **Why:** Every document type needs the boundary.
- **Decisions:** D-051 (cancel only before any stock or ledger effect, explicit permission, reason, audit); SRS 19.3.
- **Evidence:** VERIFIED(docs/DECISIONS.md D-051).
- **Options:** n/a (answered).
- **Answer:** APPROVED: cancel only before any effect; afterwards only a reversal or return/credit document.
- **References:** SRS 4.4.
- **Dependencies:** Q-ACC-002.

### Q-CDF-002 Official number allocation and voided numbers
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.13, numbering service.
- **Question:** When is the official number allocated and may a voided number be reused?
- **Why:** Needed by every registered type.
- **Decisions:** D-015, D-050, D-067, D-068.
- **Evidence:** VERIFIED(docs/DECISIONS.md D-050, D-067, D-068).
- **Options:** n/a (answered).
- **Answer:** APPROVED: allocated at first approval inside the approval transaction (per fiscal year of the document date), kept through re-approval, never reused; the document date stays inside the numbered fiscal year.
- **References:** SRS 7.6.
- **Dependencies:** Q-CDF-003, Q-CDF-004.

### Q-CDF-003 Numbering per branch and configurable prefixes for commercial types
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** activation · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.13/3.16 S2 default prefixes `QT`, `SO`, `DN`, `INV`, `RTN`; numbering register (LW-M14 M-H).
- **Question:** SRS 7.6 requires numbering flexible by company, branch, type and fiscal year. Commercial types use the default `year-sequence` rule because the built-in registry cannot configure them (D-067). What is the Release 1 default and when may a rule be changed?
- **Why:** Activation of sales/purchase types exposes their numbering rule; a later change of a rule mid-year breaks continuity.
- **Decisions:** SRS 7.6; D-015; D-067 (rule of a commercial type not configurable yet).
- **Evidence:** VERIFIED(docs/DECISIONS.md D-067); VERIFIED(docs/PHASE-3.16.md row S2 default prefixes, "TEAM choices, configurable once the type is listed").
- **Options:** A per company per type per fiscal year, optional branch segment configurable per type, rule changes allowed only before the first number of a fiscal year; B mandatory per-branch sequences; C keep the non-configurable default.
- **Answer:** PROPOSED: A (meets SRS 7.6 without forcing branch sequences on single-branch companies); C fails SRS 7.6.
- **References:** SRS 7.6.
- **Dependencies:** Q-CDF-004, Q-CDF-009.

### Q-CDF-004 Is gap-free continuous numbering a legal requirement in Syria
- **Status:** OPEN · **Class:** LEGAL-REG-RESEARCH · **PO approval:** N · **Blocks:** validation · **Batch:** TBD [WS-REL]
- **Phase/task:** numbering register and continuity report (LW-M14 M-H); 3.13.
- **Question:** Must invoice and voucher numbers be gap-free (and is a voided number an acceptable gap with an explanation), under Syrian commercial or tax rules?
- **Why:** Numbers are allocated at approval and never reused, so voids leave gaps by design; the continuity report shows them. Whether that satisfies the law is unknown.
- **Decisions:** D-015, D-050.
- **Evidence:** VERIFIED(docs/ACCOUNTING-EXTERNAL-RESEARCH-REQUESTS.md R-04 "required invoice particulars", R-06 electronic books). UNVERIFIED: any Syrian numbering rule (no source read).
- **Options:** none until evidence.
- **Answer:** OPEN: research R-04/R-06; current behaviour (gaps explained by the register) stays.
- **References:** Commercial Law 33/2007 (L-1, books), R-04, R-06.
- **Dependencies:** Q-PRT-010.

### Q-CDF-005 Direct versus separate stock-effect mode
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.13 G7.
- **Question:** Where is the mode chosen and when is it frozen?
- **Why:** 3.15/3.16 registration.
- **Decisions:** D-052 (per document at draft, frozen at approval); D-314, D-317 (per-company per-flow mode policy).
- **Evidence:** VERIFIED(docs/DECISIONS.md D-052, D-314).
- **Options:** n/a (answered).
- **Answer:** APPROVED.
- **References:** SRS 7.2-7.4.
- **Dependencies:** none.

### Q-CDF-006 Slice 5k guard replacement: exact body authorization
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.13 S4d3-5k (OR-11).
- **Question:** Authorize the exact replacement of guard `f_8b49ace7` for slice 5k when the reviewed bytes are presented.
- **Why:** OQ-A answered A (no advance authorization); the slice cannot merge without the exact authorization.
- **Decisions:** D-471 (OQ-A); D-529 ODP-10 (Q1-Q4 A: built and reviewed but not merged until exact authorization).
- **Evidence:** VERIFIED(docs/DECISIONS.md D-529); VERIFIED(docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md OR-11).
- **Options:** authorize the hash / request changes.
- **Answer:** PROPOSED: authorize after independent review of the generated file and the full PostgreSQL run.
- **References:** docs/MIGRATION-GUARD.md.
- **Dependencies:** Q-TAX-009 (second replacement for tax).

### Q-CDF-007 Production registration of sales and purchase document types
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.16 Q-S11 (quotation, sales order), 3.15 remaining types, LW-M13 M-D/M-F endpoints (unwired by pin).
- **Question:** Instruct the registration of `quotation` and `sales_order` (role 0, no effect) and, later, of effect-carrying types, each in one reviewed PR that updates the production-gate pins deliberately.
- **Why:** Registration is activation (D-618); the gate is built (Q-S11, Q-S13) but production registers only `purchase_order`.
- **Decisions:** D-049; D-618; D-530 ODP-16 (Q-S1..Q-S10 defaults A).
- **Evidence:** VERIFIED(docs/PHASE-3.16.md Q-S11 "owner-gated with the activation"); VERIFIED(docs/PROGRESS-AUDIT-2026-12-14.md 7.1 "production registers only purchase_order").
- **Options:** A register role-0 sales types now (no stock or ledger effect) and effect types per Q-ACC-001; B register nothing until posting opens.
- **Answer:** PROPOSED: A (role-0 types carry no financial effect, so they can become usable before D-214 opens; needs the presets of Q-ADM-001).
- **References:** SRS 7.1.
- **Dependencies:** Q-ACC-001, Q-ADM-001.

### Q-CDF-008 S4d-8 activation criteria R3 to R7
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** activation · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.13 S4d-8; audit CP-2 milestone 3.
- **Question:** Which measurable criteria (recovery path tested, rounding reachability, Pending close-blockers, permission separation) must hold before commercial accounting effects are registered?
- **Why:** Effects stay unregistered until S4d-8; the criteria document is a lead deliverable, then an activation instruction (Q-ACC-001).
- **Decisions:** D-548 (safe Pending recovery, prevent close); D-528 ODP-08 ("activation (S4d-8) only after the recovery gates pass").
- **Evidence:** VERIFIED(docs/PHASE-3.13-S4D-8-RECOVERY-DESIGN.md exists; content not re-read: UNVERIFIED which criteria are final).
- **Options:** lead-defined list.
- **Answer:** PROPOSED: the lead (Opus review) writes the criteria; no owner decision unless a criterion changes accounting policy.
- **References:** docs/PHASE-3.13-S4D8-R1-PLAN.md.
- **Dependencies:** Q-ACC-001, Q-ACC-015, Q-ACC-020.

### Q-CDF-009 Short close of orders (SHORT-CLOSE-READINGS)
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** activation · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.13 short close; 3.15 purchase order, 3.16 sales order.
- **Question:** Which readings of D-201 (tolerance and short close) are applied when a closable product type is registered?
- **Why:** The register row remains flagged; short close of `sales_order` stays inert until applied.
- **Decisions:** D-201; D-267 (implementation readings).
- **Evidence:** VERIFIED(docs/INTEGRATION-STATUS.md row SHORT-CLOSE-READINGS "only the registration of a closable product ... is blocked"); VERIFIED(docs/DECISIONS.md D-267).
- **Options:** apply D-267 readings at registration / revisit.
- **Answer:** PROPOSED: apply D-267 as recorded, pinned by `ShortCloseProductionGateTests`, in the registration PR of Q-CDF-007.
- **References:** SRS 7.2.
- **Dependencies:** Q-CDF-007.

### Q-CDF-010 Recurring documents: may runs auto-approve or auto-post
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** TBD [WS-OPS]
- **Phase/task:** 3.21 (N-321-1, AR-34); recurring template migration (DP-17).
- **Question:** SRS 12.2 makes drafts the default and allows conditional automatic approval/posting. Does Release 1 offer the automatic option (with which conditions), or drafts only?
- **Why:** The template migration cannot be drafted until this is answered (DP-02/DP-17); retry answers 501 today.
- **Decisions:** SRS 12.2-12.3, 21.7; D-024; D-212 (automation never bypasses approvals).
- **Evidence:** VERIFIED(docs/owner-requests/LW-M12-OWNER-REQUESTS.md N-321-1/2, AR-34); VERIFIED(docs/api-contracts/recurring-documents.md retry `501 recurring_retry_not_available`).
- **Options:** A drafts only in Release 1; B auto-submit into the normal approval policy (never auto-approve); C auto-approve and post when the policy has no approver requirement and the period is open.
- **Answer:** PROPOSED: B (meets "automatic" without bypassing approvals, satisfies 21.7); C conflicts with D-212 for vouchers.
- **References:** SRS 12.2, 21.7.
- **Dependencies:** Q-CDF-011, Q-CDF-012.

### Q-CDF-011 Recurring documents: catch-up window and stale-claim policy
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** TBD [WS-OPS]
- **Phase/task:** 3.21 engine (N-321-2, N-321-3).
- **Question:** Default catch-up window (back-fill of missed cycles) and stale-claim expiry and retry bound.
- **Why:** Engine policies chosen by Local without a decision row.
- **Decisions:** SRS 12.3 (idempotent, pause, failure alerts); D-048.
- **Evidence:** VERIFIED(docs/evidence/lw-m3/NEEDS.md N-321-2 default 0 days, N-321-3 claim expiry 30 min).
- **Options:** keep / change values.
- **Answer:** PROPOSED: catch-up 0 days default, company-configurable up to 31 days; stale claim 30 min then `claim_expired` with bounded retry; idempotency key mandatory in the document factory. Record as a D-048 decision.
- **References:** SRS 12.3.
- **Dependencies:** Q-CDF-010.

### Q-CDF-012 Recurring documents: where the scheduler runs
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** TBD [WS-OPS]
- **Phase/task:** 3.21 scheduler wiring (hosted service).
- **Question:** In-process hosted service of the API, a separate Windows service/systemd unit, or the OS scheduler (as backups use)?
- **Why:** The run engine and ledger exist; nothing triggers them.
- **Decisions:** D-069 (backups scheduled by the operator's OS scheduler).
- **Evidence:** VERIFIED(docs/PROGRESS-AUDIT-2026-12-14.md 5.2 row 3.21 "scheduler wiring (hosted service)").
- **Options:** A in-process hosted service with a database lease (single active instance); B OS scheduler calling an admin command.
- **Answer:** PROPOSED: A (works identically on Windows and Linux; the lease prevents double runs).
- **References:** SRS 12.3.
- **Dependencies:** Q-LNX-001.

### Q-CDF-013 Recurring document failure and approval alerts
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** TBD [WS-OPS]
- **Phase/task:** 3.21 with Notification Center (3.13-NC).
- **Question:** SRS 12.3 requires failure and approval alerts. Are they delivered through the Notification Center inbox as an alert source?
- **Why:** NC is the only approved alert channel; external channels are deferred.
- **Decisions:** D-576; D-616 (in-app, 60-second polling).
- **Evidence:** VERIFIED(docs/DECISIONS.md D-576, D-616).
- **Options:** NC alert source / separate list.
- **Answer:** PROPOSED: a `recurring_run_failed` alert source in the NC inbox, like `cheque_due` (NC S7).
- **References:** docs/PHASE-NOTIFICATION-CENTER.md.
- **Dependencies:** Q-CDF-010.

### Q-CDF-014 Recurring template persistence migration
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** implementation · **Batch:** TBD [WS-OPS] · **DP:** DP-17
- **Phase/task:** 3.21 (company migration candidate 0078 in the DP-14 allocation proposal).
- **Question:** Authorize the exact SQL of `recurring_template`, `skipped` status and `paused_at/by` once drafted.
- **Why:** Pause and skip are not persisted today.
- **Decisions:** D-528 ODP-01 (Class B individual authorization).
- **Evidence:** VERIFIED(docs/owner-requests/LW-M12-OWNER-REQUESTS.md section 1).
- **Options:** authorize / change.
- **Answer:** PROPOSED: draft after Q-CDF-010; authorize exact bytes after independent review.
- **References:** docs/MIGRATION-AUTHORIZATION-INDEX-2026-12-11.md.
- **Dependencies:** Q-CDF-010, Q-QA-014 (migration numbering).

### Q-CDF-015 Notification Center external channels
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** TBD [WS-OPS]
- **Phase/task:** 3.13-NC.
- **Question:** Email, SMS, WhatsApp or chat in Release 1?
- **Why:** Scope.
- **Decisions:** SRS 4.6; D-576; D-616.
- **Evidence:** VERIFIED(docs/SRS.md 4.6; docs/DECISIONS.md D-616).
- **Options:** n/a (answered).
- **Answer:** APPROVED: in-app only, 60-second polling, watermark viewed state, no new escalation rules; external channels deferred.
- **References:** D-102 (SMTP for security notifications is a separate 4.1 channel).
- **Dependencies:** none.

### Q-CDF-016 Approval policies for single-user and two-user companies
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.2C policy engine; Trial (two users).
- **Question:** May a sole user approve their own documents when SoD policies apply?
- **Why:** Trial allows two users; small companies may have one.
- **Decisions:** P12 of 2026-12-11 (no single-user self-approval bypass); D-553; D-578 (two-person migration profile).
- **Evidence:** VERIFIED(docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md P12).
- **Options:** n/a (answered).
- **Answer:** APPROVED: no bypass; independent attestor and approver.
- **References:** SRS 4.3.
- **Dependencies:** Q-ADM-003.

### Q-CDF-017 Zero-valued receipt lines and independent gifts
- **Status:** APPROVED · **Class:** ACCT-RESEARCH · **PO approval:** N · **Blocks:** none · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.13 S3e.
- **Question:** May a receipt line carry zero value?
- **Why:** The register still lists S3E-ZERO-AMOUNT-2026-12-04 as open.
- **Decisions:** D-608 (E-8 = A answers the register row S3E-ZERO-AMOUNT-2026-12-04, D-422).
- **Evidence:** VERIFIED(docs/DECISIONS.md D-608 "Answers register row S3E-ZERO-AMOUNT-2026-12-04"); VERIFIED(`hasm-query owner-open` still lists the row as open).
- **Options:** n/a (answered).
- **Answer:** APPROVED: refused in Release 1 pending evidence; same-purchase bonus handling preserved. FINDING: the register row should be closed (tracker housekeeping, no owner question).
- **References:** OR-18, R-08.
- **Dependencies:** Q-PUR-010.

### Q-CDF-018 Document flow view: 404 versus 403 for uncovered branches
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** activation · **Batch:** TBD [WS-RPT]
- **Phase/task:** LW-M14 M-I document flow (V-84).
- **Question:** Should the document-flow read answer 404 (hide existence) or 403 like `CommercialDocumentManagementService.GetAsync` for a branch the caller does not cover?
- **Why:** Inconsistent existence disclosure between two reads of the same document.
- **Decisions:** SRS 19.4 (no cross-scope visibility).
- **Evidence:** VERIFIED(docs/VERIFICATION-BACKLOG.md V-84).
- **Options:** 404 everywhere / 403 everywhere.
- **Answer:** PROPOSED: 404 for both reads (does not reveal existence); align `GetAsync` when wiring.
- **References:** none.
- **Dependencies:** Q-RPT-008.
## SAL: sales

### Q-SAL-001 Phase 3.16 defaults Q-S1 to Q-S10
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.16 S2-B6.
- **Question:** Quotation lifecycle (Q-S1), revenue shapes (Q-S2), cash/mixed (Q-S3), overrides (Q-S4), credit hook (Q-S5), representatives (Q-S6), invoice-level discount (Q-S7), return settlement (Q-S8), tracked items (Q-S9), retrospective discounts (Q-S10).
- **Why:** Defaults of every 3.16 slice.
- **Decisions:** D-530 ODP-16 = A (Q-S2 governed by ODP-02, Q-S3 dependent on D-214).
- **Evidence:** VERIFIED(docs/DECISIONS.md D-530); VERIFIED(docs/PHASE-3.16.md table Q-S1..Q-S10).
- **Options:** n/a (answered).
- **Answer:** APPROVED: the "A" defaults of docs/PHASE-3.16.md section 8 (no quotation expiry or re-pricing, direct invoice and symmetric delivery pair first, cash/mixed refused until D-214 and the linkage exist, overrides refused by default, credit hook inert, representative reference only, invoice-level adjustments refused, returns credit the control account, tracked items refused, no retrospective discounts). Residual items are separate questions below.
- **References:** SRS 7, 8.
- **Dependencies:** Q-SAL-002, Q-SAL-003, Q-SAL-004.

### Q-SAL-002 Cash and mixed sales: how the cash part produces a receipt
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.16 B6; 3.14 vouchers; 3.17 allocation.
- **Question:** When a sale is cash or mixed, is a receipt voucher created automatically at sale approval, or does the cashier issue a separate voucher that is then allocated?
- **Why:** Q-S3 default only refuses until "the owner defines the voucher linkage"; SRS 7.1 requires cash/credit/mixed.
- **Decisions:** SRS 7.1; D-211 Q3 (no invented receivable/advance posting); D-212 (independent approval of vouchers, automation never bypasses); D-530 (Q-S3 depends on D-214).
- **Evidence:** VERIFIED(docs/PHASE-3.16.md Q-S3 row and B6 row `payment_mode_not_supported`).
- **Options:** A separate approved receipt voucher (normal 3.14 path) plus an automatic allocation proposal to the invoice; B voucher drafted automatically from the sale and submitted into its own approval; C one combined document posting revenue and cash.
- **Answer:** PROPOSED: B (one cashier action, voucher keeps its independent approval, no double effect); C violates the separation of the voucher approval.
- **References:** SRS 10.2, 19.2.
- **Dependencies:** Q-ACC-001, Q-AR-002.

### Q-SAL-003 Credit-limit enforcement mode and exposure base for Release 1
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** activation · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.16 S4 seam, 3.17 R4/B6 (`CreditLimitEvaluator` WarnOnly).
- **Question:** The interim default is record-and-warn (Q-R6 under ODP-17 "interim scope only"). What is the Release 1 behaviour when a sale exceeds the limit, and what is the exposure base (open receivables, approved uninvoiced orders, post-dated cheques in portfolio, unapproved drafts)?
- **Why:** SRS 7.1 and 10.1 list credit limits; OD-14 names "credit limit exceeded" as an approval risk class; warn-only may not meet the requirement.
- **Decisions:** D-530 ODP-17 (interim); OD-14.
- **Evidence:** VERIFIED(docs/PHASE-3.17.md R4 "policy enum WarnOnly default, Refuse named but selected by nothing"; Q-R6 row).
- **Options:** A per-company setting warn / require approval / block, default "require approval" through the policy engine; B warn only; C block only. Base: open receivables plus approved uninvoiced orders plus incoming cheques not yet collected, in base currency.
- **Answer:** PROPOSED: A with default "require approval"; exposure base as listed; mixed-currency exposures converted at the latest rate for the check only (Indeterminate today, see Q-AR-012).
- **References:** SRS 7.1, 10.1; OD-14.
- **Dependencies:** Q-AR-012, Q-CASH-006.

### Q-SAL-004 Sales of lot-, serial- or expiry-tracked items
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** TBD [WS-INV]
- **Phase/task:** 3.16 Q-S9; 3.8C S6 (returns of tracked goods).
- **Question:** Q-S9 default refuses tracked items in sales. SRS 9.1 requires lots, serials and expiry. When do sales (and deliveries) of tracked items become possible in Release 1?
- **Why:** If the refusal stays, a company that turns tracking on cannot sell those items: an SRS gap.
- **Decisions:** D-530 (Q-S9 default refuse); D-219; D-256 (CQ-3 no expired dispatch); OQ-5 (3.8C).
- **Evidence:** VERIFIED(docs/PHASE-3.16.md Q-S9 row; `Costing/InventoryCostingService.cs:168,:180` `tracked_item_not_supported_yet` cited there).
- **Options:** A enable in a dedicated slice after 3.16 B2/B3 and 3.8C S6, with lot/serial naming at delivery (D-490 style explicit naming); B keep refused in Release 1 and document the gap.
- **Answer:** PROPOSED: A (SRS 9.1 is mandatory); the owner is asked because it reverses an accepted default.
- **References:** SRS 9.1; D-219.
- **Dependencies:** Q-INV-003, Q-INV-001.

### Q-SAL-005 Service lines: revenue without cost of goods sold
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.16 B2; ODP-13 ("services, non-stocked lines and returns remain not computed until properly designed").
- **Question:** How do non-stocked service lines post: revenue only, no COGS, no stock effect?
- **Why:** ODP-13 leaves the cost snapshot of services undesigned; sales invoices commonly mix goods and services.
- **Decisions:** D-528 ODP-13.
- **Evidence:** VERIFIED(docs/DECISIONS.md D-528 ODP-13).
- **Options:** A revenue only, cost snapshot "not applicable" (not zero), margin check skipped for services; B refuse service lines.
- **Answer:** PROPOSED: A (no inventory exists to measure; matches OD-5 "not applicable, never zero").
- **References:** IAS 2 scope (services are not inventory unless held for sale; not re-read).
- **Dependencies:** Q-SAL-006.

### Q-SAL-006 Margin monitoring for services and returns
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** implementation · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.13 S5b margin (ODP-12, ODP-13).
- **Question:** Does the below-minimum-margin approval apply to service lines (no cost) and to returns?
- **Why:** ODP-12 requires independent approval below minimum margin; services have no cost snapshot.
- **Decisions:** D-528 ODP-12 = A, ODP-13 = A.
- **Evidence:** VERIFIED(docs/DECISIONS.md D-528).
- **Options:** A margin check only on stocked goods lines; B include services with a configured standard cost.
- **Answer:** PROPOSED: A (no invented cost).
- **References:** SRS 8.3.
- **Dependencies:** Q-SAL-005.

### Q-SAL-007 Returns without an original document
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.16 B4.
- **Question:** May a sales return be posted without referencing the original invoice/delivery?
- **Why:** Retail practice sometimes returns without a receipt.
- **Decisions:** D-203 (original document required, remaining returnable quantity, original snapshots, refuse when cost not provable).
- **Evidence:** VERIFIED(docs/DECISIONS.md D-203).
- **Options:** n/a (answered).
- **Answer:** APPROVED: no; refuse.
- **References:** AR-24.
- **Dependencies:** Q-ACC-014.

### Q-SAL-008 Return settlement: credit, refund liability or cash refund
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.16 B4, 3.17.
- **Question:** What does a return do to the customer balance?
- **Why:** Q-S8.
- **Decisions:** D-530 (Q-S8 default A).
- **Evidence:** VERIFIED(docs/PHASE-3.16.md Q-S8 row).
- **Options:** n/a (answered).
- **Answer:** APPROVED: credit the customer control account; a refund or cash payout is a separate 3.17 action.
- **References:** AR-24.
- **Dependencies:** Q-ACC-014.

### Q-SAL-009 Payment terms and due dates sealed at approval (P-TERMS)
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** implementation · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.16 Q-S14, P-TERMS slice; 3.17 R1 (0069).
- **Question:** Are payment mode, term days and due date read live from the customer role or sealed into the document?
- **Why:** Ageing needs a stable due date.
- **Decisions:** Q-R11/Q-R1 of 2026-12-11 ("Due-date sealing at approval").
- **Evidence:** VERIFIED(docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md row Q-R11/Q-R1); VERIFIED(docs/PHASE-3.16.md Q-S14 "sealing them into the document (P-TERMS) is a later slice").
- **Options:** n/a (answered).
- **Answer:** APPROVED: sealed at approval. P-TERMS implementation is still open (TECH).
- **References:** SRS 10.1.
- **Dependencies:** Q-AR-008.

## PUR: purchasing

### Q-PUR-001 Partial supplier invoice whose net differs from the proportional receipt share (Q-CP4a-1)
- **Status:** OPEN · **Class:** ACCT-RESEARCH · **PO approval:** Y · **Blocks:** implementation · **Batch:** TBD [WS-POST] · **DP:** DP-06
- **Phase/task:** 3.15 S6-S8; V-47; audit B-07.
- **Question:** What is posted when a partial supplier invoice differs from its proportional receipt valuation: a variance account, an inventory valuation adjustment, or refusal?
- **Why:** E-7 forbids write-off and wants a policy, but states no posting rule; S6 cannot be completed.
- **Decisions:** D-607 (E-7 partial-invoice policy wanted, no write-off, fail closed until E-6 and E-2 verified); D-313 Q-P3 A (variance and revaluation as future enhancement FE-1).
- **Evidence:** VERIFIED(docs/PHASE-3.15-CP4A-S6-REV6-AND-OWNER-REQUESTS.md on main, section 7 item 1; interim refusal `value_differs_from_receipt_valuation`).
- **Options:** A post the difference to inventory while the goods are on hand and to COGS/price variance for consumed quantity (IAS 2 cost of purchase); B a purchase price variance account always; C keep refusing (users correct the receipt first).
- **Answer:** OPEN (no recommendation in the sources; C is the safe interim and stays). Specialist question for RP-03.
- **References:** IAS 2.10-11 (EVIDENCE READ); D-258 LQ-12 (late costs).
- **Dependencies:** Q-ACC-017, Q-PUR-008, Q-TAX-004.

### Q-PUR-002 Receipt recognition date fact and link (Q-CP4a-2, E-5)
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** Y · **Blocks:** implementation · **Batch:** TBD [WS-POST] · **DP:** DP-06
- **Phase/task:** 3.15 S6 clearing date rule.
- **Question:** Which fact gives the receipt recognition journal's effective date and links it to a receipt line: the journal entry date, or a sealed link row?
- **Why:** No sealed receipt-line to recognition link exists; interim refusal `receipt_recognition_unknown`.
- **Decisions:** D-605 (E-5: no clearing journal before the receipt's effective date/period).
- **Evidence:** VERIFIED(docs/PHASE-3.15-CP4A-S6-REV6-AND-OWNER-REQUESTS.md section 7 item 2).
- **Options:** A sealed link row written at receipt posting; B derive from the journal entry date.
- **Answer:** PROPOSED: A (explicit lineage, no inference); UNVERIFIED as owner preference.
- **References:** D-605.
- **Dependencies:** Q-PUR-007.

### Q-PUR-003 Who posts the uninvoiced-return journal (Q-CP4a-3, S8-2, V-43)
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** Y · **Blocks:** implementation · **Batch:** TBD [WS-POST] · **DP:** DP-06
- **Phase/task:** 3.15 S8 returns (kind 2 rows).
- **Question:** Does the purchasing service or the stock engine post the journal of a return of goods not yet invoiced, with which source key, and what evidence proves an ambiguous lineage?
- **Why:** Kind 2 rows are refused until decided.
- **Decisions:** D-601 (E-1: explicit original transaction lineage, ambiguous allocations fail closed).
- **Evidence:** VERIFIED(docs/PHASE-3.15-CP4A-S6-REV6-AND-OWNER-REQUESTS.md section 7 item 3); VERIFIED(docs/VERIFICATION-BACKLOG.md V-43).
- **Options:** A the purchase-return document is the business event (event key = its posting occurrence); the stock engine posts the stock leg and the GRNI reversal in the same transaction, bound like kind 1; B a separate purchasing journal.
- **Answer:** PROPOSED: A (one event, one transaction, SRS 19.2); ambiguous lineage stays refused. Lead may reclassify as TECH (Opus) rather than an owner question.
- **References:** SRS 19.2.
- **Dependencies:** Q-PUR-007.

### Q-PUR-004 GRNI reconciliation: net debit equality (Q-CP4a-4, R6-2)
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** Y · **Blocks:** implementation · **Batch:** TBD [WS-POST] · **DP:** DP-06
- **Phase/task:** 3.15 S6 (E-3).
- **Question:** Accept NET debit equality on the declared GRNI account as the E-3 component reconciliation (instead of debit-side equality)?
- **Why:** Design choice of revision 6; review requested.
- **Decisions:** D-603 (E-3 exact reconciliation of GRNI-related components).
- **Evidence:** VERIFIED(docs/PHASE-3.15-CP4A-S6-REV6-AND-OWNER-REQUESTS.md section 7 item 4).
- **Options:** net debit / debit side.
- **Answer:** PROPOSED: accept net debit equality.
- **References:** D-603.
- **Dependencies:** Q-PUR-007.

### Q-PUR-005 Late landed cost after goods are sold (Q-CP4a-5, V-45)
- **Status:** APPROVED · **Class:** ACCT-RESEARCH · **PO approval:** N · **Blocks:** implementation · **Batch:** TBD [WS-POST] · **DP:** DP-06
- **Phase/task:** 3.15 S9/S10 landed cost.
- **Question:** What happens to a freight or duty charge that arrives after part of the goods was sold?
- **Why:** Interim `late_charge_not_supported`.
- **Decisions:** D-218 (OD-2); D-258 LQ-8 (late capitalization needs a separately reviewed amendment of the revaluation mechanism, not enabled early; never silently expensed while claiming complete costs).
- **Evidence:** VERIFIED(docs/ROADMAP.md 3.15 notes quoting D-258); VERIFIED(docs/PHASE-3.15-CP4A-S6-REV6-AND-OWNER-REQUESTS.md item 5).
- **Options:** n/a for Release 1 direction.
- **Answer:** APPROVED: stays refused until the reviewed amendment exists. FINDING: DP-06 item 5 re-asks a question D-258 already answered; only the amendment design (TECH, Opus) is open.
- **References:** IAS 2.10-11; docs/PHASE-3.15-LANDED-COST-CONTRACT.md.
- **Dependencies:** Q-INV-009.

### Q-PUR-006 Switch receipt-share arithmetic to the exact derivation (Q-CP4a-7)
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** TBD [WS-POST] · **DP:** DP-06
- **Phase/task:** 3.15 S6.
- **Question:** Use `ExactReceiptValuationDerivation` (equals the SQL on every vector) for share arithmetic?
- **Why:** Parity between C# and SQL.
- **Decisions:** D-048.
- **Evidence:** VERIFIED(docs/PHASE-3.15-CP4A-S6-REV6-AND-OWNER-REQUESTS.md item 7).
- **Options:** yes / no.
- **Answer:** PROPOSED: yes (technical parity, no policy).
- **References:** none.
- **Dependencies:** Q-PUR-007.

### Q-PUR-007 S6 revision 6 design and register SQL authorization
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** implementation · **Batch:** TBD [WS-POST] · **DP:** DP-15
- **Phase/task:** 3.15 S6 persistence, S12.
- **Question:** Approve the DESIGN of the revision 6 draft (sha256 `861463f4...abf`, logical names) now, then the exact generated SQL later.
- **Why:** No S6 persistence without it; superseded hashes must never be authorized.
- **Decisions:** D-609 (new revision with its exact hash, no approval of `ca307d18...00fa`); D-528 ODP-01 B.
- **Evidence:** VERIFIED(docs/owner-requests DP-15 text on branch origin/docs/owner-decision-package-2026-12-14; docs/PHASE-3.15-CP4A-S6-REV6-AND-OWNER-REQUESTS.md section 2).
- **Options:** design approval now / wait.
- **Answer:** PROPOSED: design approval now with the DP-15 template; exact SQL after generator, delta review and a real cluster run (77 cases, 9 mutants, C31..C40).
- **References:** docs/PHASE-3.15-S6-MIGRATION-AUTHORIZATION-PACKAGE.md.
- **Dependencies:** Q-PUR-001..Q-PUR-004, Q-ADM-010.

### Q-PUR-008 Expected tax on supplier invoices and recoverable split (Q-CP4a-6, E-2, V-44)
- **Status:** OPEN · **Class:** LEGAL-REG-RESEARCH · **PO approval:** Y · **Blocks:** activation · **Batch:** TBD [WS-POST] · **DP:** DP-06
- **Phase/task:** 3.15 S6-S8, 3.13 S4d-7.
- **Question:** What is the authoritative tax source for a supplier invoice (sealed order tax, receipt tax, or invoice tax), with effective-dated rules, tax point, rounding, and recoverable versus non-recoverable split?
- **Why:** Everything taxed is refused today (D-602); no Syrian indirect-tax text has been read.
- **Decisions:** D-602 (direction approved, no SQL re-derivation until source and rule exist); OR-19; V-18.
- **Evidence:** VERIFIED(docs/DECISIONS.md D-602; docs/VERIFICATION-BACKLOG.md V-44).
- **Options:** none until evidence (R-04, R-05).
- **Answer:** OPEN: stays FAIL-CLOSED; see Q-TAX-001.
- **References:** IAS 2.11 (non-recoverable taxes in cost; EVIDENCE READ); R-04.
- **Dependencies:** Q-TAX-001, Q-TAX-002.

### Q-PUR-009 Composite supplier invoices with non-receipt lines; corrections of approved invoices
- **Status:** APPROVED · **Class:** ACCT-RESEARCH · **PO approval:** N · **Blocks:** implementation · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.15 (V-45, V-46).
- **Question:** How are expense/landed-cost lines on a goods invoice, and corrections of an approved invoice with clearing rows, handled?
- **Why:** Composite invoices are refused meanwhile.
- **Decisions:** D-603 (E-3 linked documents), D-604 (E-4 append-only linked correction/release rows).
- **Evidence:** VERIFIED(docs/VERIFICATION-BACKLOG.md V-45, V-46).
- **Options:** n/a (direction answered).
- **Answer:** APPROVED (direction): linked documents with source-invoice linkage; append-only correction/release mechanism with its own design, review and migration authorization. Design work remains (TECH, Opus).
- **References:** D-603, D-604.
- **Dependencies:** Q-PUR-007.

### Q-PUR-010 Free goods, bonuses and gifts on purchases
- **Status:** OPEN · **Class:** PROFESSIONAL-VALIDATION/EXTERNAL-EVIDENCE · **PO approval:** N · **Blocks:** validation · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.13 S3e, 3.15.
- **Question:** How are independent gifts and genuinely zero-value inbound goods measured (nil or another amount) and where is the credit posted?
- **Why:** Same-purchase bonus is approved; gifts stay refused pending evidence (R-08).
- **Decisions:** D-528 ODP-14; D-608.
- **Evidence:** VERIFIED(docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md OR-18; docs/ACCOUNTING-EXTERNAL-RESEARCH-REQUESTS.md R-08).
- **Options:** none until evidence.
- **Answer:** OPEN: refusal stays; specialist pointer requested (RP-05).
- **References:** IAS 2.10-11; R-08.
- **Dependencies:** Q-ACC-017.

### Q-PUR-011 Foreign-currency landed charges after Phase 3.18
- **Status:** PROPOSED · **Class:** ACCT-RESEARCH · **PO approval:** N · **Blocks:** implementation · **Batch:** TBD [WS-FX]
- **Phase/task:** 3.15 S9 (D-565), 3.18.
- **Question:** Once 3.18 exists, at which rate is a foreign-currency charge converted before allocation to receipt lines in base currency?
- **Why:** D-258 refuses unsupported foreign-currency charges until 3.18; D-565 refuses foreign-currency receipt valuations.
- **Decisions:** D-258; D-565.
- **Evidence:** VERIFIED(docs/DECISIONS.md D-565 title).
- **Options:** A the charge document's own dated rate (transaction-date rate), allocation in base; B the receipt's rate.
- **Answer:** PROPOSED: A (IAS 21.21 transaction-date rate; EVIDENCE READ per S-2); settlement differences of the charge go through 3.18.
- **References:** IAS 21.21-22.
- **Dependencies:** Q-FX-007.

### Q-PUR-012 Purchase-order settled defaults (P1..P13, SC-Q1/2, PW)
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.15.
- **Question:** Purchasing package answers (receipt without PO in separate mode, receipt correction document, all invoices credit, payable account, inventory account).
- **Why:** Reference for implementers.
- **Decisions:** D-313; D-571 (S6 option A payable account, S7-1 option B inventory account).
- **Evidence:** VERIFIED(docs/INTEGRATION-STATUS.md row OWNER-REVIEW-3.15; docs/DECISIONS.md D-571).
- **Options:** n/a (answered).
- **Answer:** APPROVED.
- **References:** docs/OWNER-DECISION-PACKAGE-PHASE-3.15.md.
- **Dependencies:** none.

### Q-PUR-013 Purchase price variance and invoice revaluation (FE-1)
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.15.
- **Question:** Is a supplier invoice that differs from the receipt valuation accepted with a variance in Release 1?
- **Why:** Common in practice.
- **Decisions:** D-313 Q-P3 = A (refuse; variance and revaluation recorded as future enhancement FE-1); D-571 (exact match retained, tolerance disabled).
- **Evidence:** VERIFIED(docs/INTEGRATION-STATUS.md row OWNER-REVIEW-3.15).
- **Options:** n/a (answered).
- **Answer:** APPROVED: refused; users correct the receipt (receipt-correction document, P11-2). Interacts with Q-PUR-001 for partial invoices.
- **References:** none.
- **Dependencies:** Q-PUR-001.
## INV: inventory and costing

### Q-INV-001 Shape of the expiry-disposal account mapping (3.8C OQ-1)
- **Status:** PROPOSED · **Class:** ACCT-RESEARCH · **PO approval:** Y · **Blocks:** implementation · **Batch:** TBD [WS-INV] · **DP:** DP-08
- **Phase/task:** 3.8C S3c expired-stock disposal; audit B-26.
- **Question:** The owner chose a dedicated company-configured expiry-disposal mapping (CQ-16); which shape: (a) optional counter-account per item group in the versioned inventory accounting configuration, (b) one company-wide expiry-loss account, (c) an account chosen per disposal document from a restricted class?
- **Why:** S3c stays BLOCKED until answered.
- **Decisions:** D-256 (CQ-16); D-219.
- **Evidence:** VERIFIED(docs/PHASE-3.8C-IMPLEMENTATION-PLAN.md section 11 OQ-1, recommendation (a)).
- **Options:** (a), (b), (c).
- **Answer:** PROPOSED: (a) as the plan recommends (reuses the versioned configuration and its review path, fails closed per group); accounting reviewer confirms the debit class (expense vs loss).
- **References:** IAS 2.34 (write-down/loss recognised as expense; EVIDENCE READ in S-2 for 2.34).
- **Dependencies:** Q-INV-002.

### Q-INV-002 Is Phase 3.8C complete without reservations (OQ-4)
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** none · **Batch:** TBD [WS-INV]
- **Phase/task:** 3.8C roadmap row; reservations track (D-257).
- **Question:** Keep one phase "not complete until reservations merge" or split the roadmap row into 3.8C (lots/serials/expiry) and a separate reservations entry?
- **Why:** Progress measurement and dependency readiness; changing ROADMAP is an owner/lead act.
- **Decisions:** D-257.
- **Evidence:** VERIFIED(docs/PHASE-3.8C-IMPLEMENTATION-PLAN.md OQ-4, recommendation (b)).
- **Options:** (a) one phase; (b) split.
- **Answer:** PROPOSED: (b); reservations remain Release 1 scope.
- **References:** docs/PHASE-3.8C-RESERVATIONS-CONTRACT.md.
- **Dependencies:** Q-INV-005.

### Q-INV-003 Which 3.13 return slice carries tracking details of commercial returns (OQ-5)
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** TBD [WS-INV]
- **Phase/task:** 3.8C S6.
- **Question:** Sequencing of returns of tracked goods.
- **Why:** S6 starts only after the receiving slice is recorded.
- **Decisions:** none (lead decision per the plan).
- **Evidence:** VERIFIED(docs/PHASE-3.8C-IMPLEMENTATION-PLAN.md OQ-5).
- **Options:** lead records the slice in docs/COORDINATION.md.
- **Answer:** PROPOSED: the 3.16 B4 sales-return slice and the 3.15 S8 purchase-return slice each carry tracking details for their direction; lead records it.
- **References:** D-203.
- **Dependencies:** Q-SAL-004.

### Q-INV-004 Third parent for tracking entries of a stock adjustment (OQ-8)
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** implementation · **Batch:** TBD [WS-INV]
- **Phase/task:** 3.8C S4a part 2 (posting the net of a tracked stocktake).
- **Question:** Authorize the exact protected guard replacement and migration that adds the adjustment-posting-line parent (direction approved in principle).
- **Why:** A non-zero tracked stocktake net is refused today.
- **Decisions:** D-529 ODP-07 (direction A in principle; not the protected change); D-485 shape.
- **Evidence:** VERIFIED(docs/OWNER-PACKAGE-OQ-8.md; docs/DECISIONS.md D-529).
- **Options:** authorize exact diff / request changes.
- **Answer:** PROPOSED: authorize when the exact migration and allowlist diff are presented with the F9-b verification.
- **References:** docs/MIGRATION-GUARD.md.
- **Dependencies:** Q-ADM-010.

### Q-INV-005 Reservation defaults (Q-R1 to Q-R6)
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** TBD [WS-INV]
- **Phase/task:** reservations contract.
- **Question:** Permissions, expiry default and maximum, tracked-item reservations, consumption, cross-warehouse, low-stock alert basis.
- **Why:** Contract inputs.
- **Decisions:** D-530 ODP-18 = A defaults except Q-R7.
- **Evidence:** VERIFIED(docs/PHASE-3.8C-RESERVATIONS-CONTRACT.md table Q-R1..Q-R6; docs/DECISIONS.md D-530).
- **Options:** n/a (answered).
- **Answer:** APPROVED: warehouse-scoped create/release; expiry mandatory, default 24 hours, maximum 30 days; tracked items refused; no automatic consumption; one warehouse per reservation; low-stock alert on physical on-hand with available shown.
- **References:** D-257.
- **Dependencies:** Q-INV-006.

### Q-INV-006 May a stock-reducing posting override a reservation (Q-R7)
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** TBD [WS-INV]
- **Phase/task:** reservations contract section 6.
- **Question:** Can a mandatory posting (for example a reversal the system must complete, or the approved negative-stock exception) override a reservation?
- **Why:** ODP-18 excluded Q-R7 and requires a separate reviewed design.
- **Decisions:** D-530 ODP-18 (Q-R7 separate design).
- **Evidence:** VERIFIED(docs/PHASE-3.8C-RESERVATIONS-CONTRACT.md Q-R7 and item 5 "default refuse `stock_reserved`").
- **Options:** A never override, release first (blocks system reversals); B reversals and corrections bypass reservations with an audited automatic release of the affected reservation; C privileged audited override.
- **Answer:** PROPOSED: B for reversals and corrections of already posted documents only (they restore a prior state and must not be blockable), A for every new issue; C not offered.
- **References:** SRS 9.1; D-019.
- **Dependencies:** Q-INV-005.

### Q-INV-007 Valuation method conversion and its guard modification (3.8D Q4)
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** implementation · **Batch:** TBD [WS-INV] · **DP:** DP-09 (Q4 part)
- **Phase/task:** 3.8D Q4 conversion (audit B-4 guard diff).
- **Question:** Authorize the exact guard modification needed by the prospective method conversion when presented.
- **Why:** Design approved, guard change not authorized; conversion workflow evidence pending (P1-8).
- **Decisions:** D-045; D-193; D-199 (direction only).
- **Evidence:** VERIFIED(docs/DECISIONS.md D-199; docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md P1-8 "conversion workflow PENDING-EVIDENCE").
- **Options:** authorize exact diff / defer conversion beyond Release 1.
- **Answer:** PROPOSED: build and review first, authorize the exact diff; if not ready by RC, the owner decides an explicit scope deferral (SRS 9.2 requires "controls for changing the method").
- **References:** IAS 8 (change in accounting policy; not re-read).
- **Dependencies:** Q-INV-008.

### Q-INV-008 Inventory revaluation contract RQ-1 to RQ-16
- **Status:** APPROVED · **Class:** ACCT-RESEARCH · **PO approval:** N · **Blocks:** implementation · **Batch:** TBD [WS-INV] · **DP:** DP-09 (RQ part)
- **Phase/task:** 3.8D Q3 revaluation.
- **Question:** Account mapping, credit side, posting timing, measurement basis, unit of comparison, reversal, evidence, cancellation, lineage approach, approver, period cut-off, Trial counting.
- **Why:** DP-09 and audit OD-10 present RQ-1..16 as OPEN.
- **Decisions:** D-255 (owner decision 2026-11-22: RQ-1..4 defaults, RQ-5 (b) per item/warehouse position, RQ-6 write-down only, RQ-7/8 evidence and narrow cancellation, RQ-9 lineage-preserving approach subject to database-safety review and reader-regression evidence, RQ-10..13 conservative defaults, RQ-14/15 strict cut-off, RQ-16 one Trial transaction).
- **Evidence:** VERIFIED(docs/DECISIONS.md D-255; docs/PHASE-3.8D-REVALUATION-CONTRACT.md lines 7-16 quote the owner text); VERIFIED(docs/OWNER-DECISION-REPORT-2026-12-13.md line 205 lists RQ-1..16 as decided).
- **Options:** n/a (answered).
- **Answer:** APPROVED. FINDING: DP-09 and audit OD-10 are stale on this point; only the RQ-9 pre-implementation evidence (independent database-safety review, reader regression) and the Q4 guard diff (Q-INV-007) remain.
- **References:** IAS 2.28-33 (write-down); contract section 9.
- **Dependencies:** Q-INV-009, Q-INV-007.

### Q-INV-009 Revaluation write-up (reversal of write-downs) in Release 1
- **Status:** APPROVED · **Class:** PROFESSIONAL-VALIDATION/EXTERNAL-EVIDENCE · **PO approval:** N · **Blocks:** validation · **Batch:** TBD [WS-INV]
- **Phase/task:** 3.8D revaluation (RQ-6).
- **Question:** May a write-down be reversed when value recovers?
- **Why:** IAS 2 requires reversal of a write-down when circumstances change; Release 1 supports write-down only.
- **Decisions:** D-255 RQ-6 (write-down only; jurisdictions or policies requiring reversals identified as unsupported).
- **Evidence:** VERIFIED(docs/DECISIONS.md D-255).
- **Options:** n/a (answered).
- **Answer:** APPROVED: write-down only; the gap must be in the V-48 professional package and the release notes.
- **References:** IAS 2.33 (recollection, NOT VERIFIED in S-2 for this paragraph).
- **Dependencies:** Q-ACC-017.

### Q-INV-010 Back-dated compensation journal writer contract (3.8D CI)
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** TBD [WS-INV]
- **Phase/task:** 3.8D CI journal writer, P close-probe, E4/E5 endpoint wiring; audit B-27.
- **Question:** The audit lists "owner contract for CI" as a blocker. Is any owner decision missing, or does D-044 plus X1-X8 (D-190, D-191) already define the compensation entries, leaving only an Opus-reviewed engineering contract?
- **Why:** The executor refuses `compensation_not_integrated`.
- **Decisions:** D-044 (restore original accounts and dimensions through separately approved, traceable compensation entries); D-190, D-191; D-214 (activation).
- **Evidence:** VERIFIED(docs/DECISIONS.md D-044, D-190, D-191). UNVERIFIED: which "owner contract" the audit refers to (no register row found by that name).
- **Options:** A engineering contract under D-044 with Opus review, activation under Q-ACC-001; B new owner package.
- **Answer:** PROPOSED: A; escalate only a concrete conflict found while writing it.
- **References:** docs/PHASE-3.8D-PLAN-EXECUTION-DESIGN.md.
- **Dependencies:** Q-ACC-001.

### Q-INV-011 Transfers between branches: one-step or with goods in transit
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** TBD [WS-INV]
- **Phase/task:** 3.7 transfers (done), 3.22 inter-branch.
- **Question:** Is a warehouse transfer between branches a single posting (issue and receipt at once) or a two-step dispatch/receipt with an in-transit position?
- **Why:** Physical distance between branches usually needs in-transit; 3.22 clearing depends on it.
- **Decisions:** SRS 3.6, 9.3; D-018 (actual cost moves with the transfer).
- **Evidence:** UNVERIFIED: transfer document implementation detail (not re-read); docs/PHASE-3.7C.md not opened.
- **Options:** A keep one-step in Release 1; B add an in-transit virtual warehouse per branch pair.
- **Answer:** PROPOSED: A unless the owner requires in-transit tracking (B is a new workflow).
- **References:** SRS 3.6.
- **Dependencies:** Q-ACC-010.

### Q-INV-012 Consignment stock (goods held for or at third parties)
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** none · **Batch:** TBD [WS-INV]
- **Phase/task:** none (no roadmap phase).
- **Question:** Is consignment in or out part of Release 1?
- **Why:** SRS 9 does not mention it; customers may ask.
- **Decisions:** none.
- **Evidence:** VERIFIED(docs/SRS.md section 9 lists items, units, lots, serials, expiry, stocktake, transfers, reservations only).
- **Options:** in scope / out of scope.
- **Answer:** PROPOSED: out of Release 1 scope (no SRS source); recorded so it is not invented later.
- **References:** SRS 1 (scope).
- **Dependencies:** none.

### Q-INV-013 Negative stock exception and provisional cost
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** TBD [WS-INV]
- **Phase/task:** 3.7 (done).
- **Question:** Is negative stock allowed?
- **Why:** Reference.
- **Decisions:** D-019; SRS 9.4.
- **Evidence:** VERIFIED(docs/DECISIONS.md D-019).
- **Options:** n/a (answered).
- **Answer:** APPROVED: refused by default; limited authorized exception for eligible moving-average items with provisional cost and later settlement; never FIFO, lot or serial.
- **References:** SRS 9.4.
- **Dependencies:** none.

### Q-INV-014 Specific identification costing for serial items
- **Status:** APPROVED · **Class:** ACCT-RESEARCH · **PO approval:** N · **Blocks:** none · **Batch:** TBD [WS-INV]
- **Phase/task:** 3.8C.
- **Question:** Do serial items carry their own cost?
- **Why:** IAS 2.23 requires specific identification for non-interchangeable items.
- **Decisions:** D-219 (no specific identification; lots/serials are quantity dimensions); OQ-3 option (b) acknowledgement (D-485, D-488).
- **Evidence:** VERIFIED(docs/DECISIONS.md D-219, D-488).
- **Options:** n/a (answered).
- **Answer:** APPROVED: no; companies acknowledge "quantity-only" tracking at activation. Compliance gap goes to V-48.
- **References:** IAS 2.23 (not recorded as read; PENDING-EVIDENCE).
- **Dependencies:** Q-ACC-017.

### Q-INV-015 Cost-of-sales statement and informational valuation columns
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** TBD [WS-RPT]
- **Phase/task:** 3.8E.
- **Question:** Statement availability before posted COGS, and historical selling/last purchase price definitions.
- **Why:** Reference.
- **Decisions:** OD-4, OD-5, T-4; D-528 ODP-21 (B with C fallback).
- **Evidence:** VERIFIED(docs/ROADMAP.md OD-4, OD-5, T-4).
- **Options:** n/a (answered).
- **Answer:** APPROVED: "not applicable" (never zero) until inventory data exists; informational columns labelled with date and basis, never affecting valuation.
- **References:** REPORTING-REQUIREMENTS 5.1-5.2.
- **Dependencies:** none.

### Q-INV-016 Opening tracking data at cutover (lots, serials, expiry)
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** TBD [WS-MIG]
- **Phase/task:** 3.27 inventory opening (topic 4) with 3.8C.
- **Question:** How are lot numbers, serials and expiry dates of opening stock imported?
- **Why:** Tracked items cannot be received without tracking details once the gate is on.
- **Decisions:** 3.27 topic 4 (dedicated migration inventory movements and clearing, 2026-12-11).
- **Evidence:** VERIFIED(docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md topic 4).
- **Options:** A tracking columns in the canonical opening-inventory template, posted through the migration movement with tracking entries; B import untracked and require a later reassignment.
- **Answer:** PROPOSED: A.
- **References:** D-219.
- **Dependencies:** Q-MIG-006.
## AR: receivables and payables

### Q-AR-001 Phase 3.17 defaults Q-R1 to Q-R8 and R3 answers
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.17 R1-R5, B1-B7.
- **Question:** Party ledger derivation, allocation approval, notes, FX on settlement, credit limit, ageing, impairment; R3 allocation rules.
- **Why:** Reference for 3.17 slices.
- **Decisions:** D-530 ODP-17 = A (interim; IFRS 9 ECL and IAS 32 gaps retained); Q-R3-1..8 (2026-12-11); Q-R3-9..13 and Q-R11/Q-R1 (2026-12-11 consolidated).
- **Evidence:** VERIFIED(docs/PHASE-3.17.md Q-R table and R3 owner answers; docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md).
- **Options:** n/a (answered).
- **Answer:** APPROVED: ledger derived from documents and allocations reconciled to the control account; independent approver for allocations; notes linked and capped; FX on settlement refused until 3.18; ageing by due date with configurable buckets; impairment out of scope as a recorded gap; only the verified control-account portion of a voucher is allocable; minor-unit precision enforced; set-off refused pending evidence.
- **References:** SRS 10.
- **Dependencies:** Q-AR-005, Q-AR-007.

### Q-AR-002 Allocation permission codes and presets
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** TBD [WS-POST] · **DP:** DP-01 (view part)
- **Phase/task:** 3.17 allocation routes; LW-M14 M-F allocation read surface.
- **Question:** Which codes govern allocation (view, allocate, request un-allocation, approve un-allocation) and in which presets?
- **Why:** No `company.allocations.*` code exists; the LW-M14 read uses `company.receivables.view` as a temporary boundary.
- **Decisions:** D-528 ODP-03 = C (dedicated least-privilege presets); D-254; D-096.
- **Evidence:** VERIFIED(docs/VERIFICATION-BACKLOG.md V-86 `company.allocations.view`); VERIFIED(docs/PROGRESS-AUDIT-2026-12-14.md 7.1 "no permission code company.allocations").
- **Options:** dedicated codes in no preset / dedicated preset / existing preset.
- **Answer:** PROPOSED: `company.allocations.view` (ordinary), `.allocate` and `.unallocate.request` (ordinary), `.unallocate.approve` (privileged); placed in the operational presets of Q-ADM-001, none in Company Administrator.
- **References:** SRS 10.4.
- **Dependencies:** Q-ADM-001.

### Q-AR-003 Customer advances and supplier prepayments
- **Status:** PROPOSED · **Class:** ACCT-RESEARCH · **PO approval:** Y · **Blocks:** implementation · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.17 (advances), 3.14 vouchers.
- **Question:** SRS 10.3 requires advances (دفعات مقدمة). How is an advance received before any invoice recorded and later applied?
- **Why:** Q-R3-13 refuses unsupported advances; D-156 forbids automatic advance posting; no advance model exists.
- **Decisions:** SRS 10.3; D-156; Q-R3-13 (2026-12-11).
- **Evidence:** VERIFIED(docs/PHASE-3.17.md "no advance model"); VERIFIED(docs/DECISIONS.md D-156).
- **Options:** A an advance receipt voucher credits a company-mapped customer-advance liability (contract liability) account with the party reference; applying it to an invoice is an approved allocation that reclassifies advance to receivable; B treat advances as unallocated credits on the receivable control account.
- **Answer:** PROPOSED: A (separates contract liabilities from receivables, IFRS 15.105-106 presentation); B is simpler but nets liabilities into receivables.
- **References:** IFRS 15.105-107 (EVIDENCE READ per P6 record); Syrian set-off/advance law PENDING-EVIDENCE.
- **Dependencies:** Q-AR-001, Q-SAL-002.

### Q-AR-004 Unallocated receipts and overpayments
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** implementation · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.17 R3/B1.
- **Question:** When a receipt exceeds the open invoices, does the excess stay as an unallocated credit on the party (allocable later) and appear on the statement?
- **Why:** SRS 10.3 names over/unallocated amounts.
- **Decisions:** Q-R3-9 (only the verified control-account portion is allocable); Q-R3-4.
- **Evidence:** VERIFIED(docs/PHASE-3.17.md Q-R3-9 text).
- **Options:** A remains an open credit item of the party, shown on the statement, allocable later; B refuse receipts above open items.
- **Answer:** PROPOSED: A.
- **References:** SRS 10.3.
- **Dependencies:** Q-AR-003.

### Q-AR-005 Ageing bucket storage and the "invoice date" of purchase due dates
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.17 R2 (Q-PT-1, Q-PT-5).
- **Question:** (1) Are ageing bounds a company setting or a report parameter? (2) For purchase invoices, is the due date counted from the document date (implemented) or the supplier's invoice date?
- **Why:** Open items in docs/PHASE-3.17.md.
- **Decisions:** Q-R7 default (configurable 0/30/60/90 display setting); Q-R11 (due date sealed at approval).
- **Evidence:** VERIFIED(docs/PHASE-3.17.md Q-PT-1, Q-PT-5).
- **Options:** (1) setting / parameter; (2) document date / supplier date.
- **Answer:** PROPOSED: (1) report parameter with a company default; (2) supplier invoice date when present, document date otherwise, sealed at approval (terms usually run from the supplier's invoice).
- **References:** AR-26.
- **Dependencies:** Q-SAL-009.

### Q-AR-006 Statement sign convention and base-currency totals (Q-PT-4)
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** activation · **Batch:** TBD [WS-RPT]
- **Phase/task:** 3.17 statements; receivables statement route (wired, returns nothing: no entry source registered).
- **Question:** Where are the sign and classification per document type defined, and when do statements show base-currency totals?
- **Why:** The production composition registers no statement entry source.
- **Decisions:** Q-R11/Q-R1 (statements derived from authorized documents and allocations with exact GL reconciliation).
- **Evidence:** VERIFIED(docs/PHASE-3.17.md Q-PT-4; docs/PROGRESS-AUDIT-2026-12-14.md 20.2 row 4).
- **Options:** sign per type registration / per statement.
- **Answer:** PROPOSED: sign and side declared by each type registration (3.15/3.16), base totals at the sealed document rate; register the sources in the type activation PRs.
- **References:** none.
- **Dependencies:** Q-CDF-007.

### Q-AR-007 Set-off between receivable and payable of the same party
- **Status:** OPEN · **Class:** LEGAL-REG-RESEARCH · **PO approval:** N · **Blocks:** implementation · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.17 (Q-R3-13).
- **Question:** May a customer's receivable be offset against the same party's payable (a party that is both customer and supplier)?
- **Why:** Refused today pending Syrian set-off evidence.
- **Decisions:** Q-R3-13 (2026-12-11).
- **Evidence:** VERIFIED(docs/PHASE-3.17.md Q-R3-13).
- **Options:** none until evidence.
- **Answer:** OPEN: research Syrian Civil Code set-off (المقاصة) articles; refusal stays.
- **References:** R-01 (Civil Code).
- **Dependencies:** Q-ACC-016.

### Q-AR-008 Bad debts and write-offs in Release 1
- **Status:** PROPOSED · **Class:** ACCT-RESEARCH · **PO approval:** Y · **Blocks:** validation · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.17 Q-R8.
- **Question:** With ECL out of scope (gap), may a user write off an uncollectible invoice, and through which document?
- **Why:** Without any path the receivable stays open forever.
- **Decisions:** D-530 ODP-17 (Q-R8 out of scope, gap retained).
- **Evidence:** VERIFIED(docs/PHASE-3.17.md Q-R8).
- **Options:** A a credit-note-like write-off document allocated to the invoice, posting to a mapped bad-debt expense account, independently approved; B manual journal only (does not close the open item); C nothing.
- **Answer:** PROPOSED: A (closes the open item and keeps GL and subledger reconciled); ECL stays a disclosed gap.
- **References:** IFRS 9 5.4.4 write-off (recollection, NOT VERIFIED).
- **Dependencies:** Q-ACC-017.

### Q-AR-009 Credit-limit exposure in mixed currencies
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** activation · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.17 R4 (`CreditLimitEvaluator`: mixed currency is Indeterminate).
- **Question:** How are exposures in several currencies compared with a limit?
- **Why:** Mixed currency yields Indeterminate (fail closed) today.
- **Decisions:** none.
- **Evidence:** VERIFIED(docs/PHASE-3.17.md R4 text).
- **Options:** A limit in base currency, exposures converted at the latest effective rate for the check only (no posting); B per-currency limits.
- **Answer:** PROPOSED: A.
- **References:** none.
- **Dependencies:** Q-SAL-003.

## CASH: cash, banking, cheques

### Q-CASH-001 Pre-activation owner items PA-1 to PA-8
- **Status:** APPROVED · **Class:** OWNER-AUTHORIZATION · **PO approval:** N · **Blocks:** activation · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.14 posting activation.
- **Question:** Soft-closed rule, overdraft rule, reversal-line guard, rejection to draft, policy engine, recovery of stuck reversals, presets, review recording.
- **Why:** Prerequisites of D-214 for cash.
- **Decisions:** D-545 (PA-1 yes; PA-2 conditional; PA-3 proceed reconciling 0066/D-540; PA-4 drafting only; PA-5 yes; PA-6 not now; PA-7 least privilege and SoD tests; PA-8 approve concept, design revocation before activation); PA-3 of 2026-12-11.
- **Evidence:** VERIFIED(docs/DECISIONS.md D-545; docs/PHASE-3.14-PRE-ACTIVATION-GAP-AUDIT.md PA table).
- **Options:** n/a (answered).
- **Answer:** APPROVED as directions; remaining owner acts are the exact SQL of the PA-3 guard and PA-4 replacement when presented, and the D-214 activation (Q-ACC-001).
- **References:** docs/PHASE-3.14-PA7-MIGRATION-AUTHORIZATION-PACKAGE.md.
- **Dependencies:** Q-CASH-002, Q-ACC-019.

### Q-CASH-002 Exact SQL of the PA-3 reversal-dimension guard and the PA-4 rejection replacement
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.14 PA-3 (company 0066 reconciliation with D-540), PA-4.
- **Question:** Authorize the exact bytes when presented.
- **Why:** Both precede cash posting activation.
- **Decisions:** D-545; PA-3 of 2026-12-11 (prepare reviewed guard; document privileged-DBA residual risk; no SQL authorized).
- **Evidence:** VERIFIED(docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md row PA-3).
- **Options:** authorize / request changes.
- **Answer:** PROPOSED: authorize after independent database-safety review.
- **References:** docs/PHASE-3.14-PA3-REVERSAL-DIMENSION-GUARD.md.
- **Dependencies:** Q-ADM-010.

### Q-CASH-003 Negative cashbox and bank overdraft
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.14.
- **Question:** May a cashbox or bank account go negative?
- **Why:** Reference.
- **Decisions:** D-213; P13 of 2026-12-11.
- **Evidence:** VERIFIED(docs/DECISIONS.md D-213).
- **Options:** n/a (answered).
- **Answer:** APPROVED: physical cashbox never; bank only within an authorized, configured overdraft facility and limit.
- **References:** SRS 10.1.
- **Dependencies:** Q-ACC-019.

### Q-CASH-004 Cheque identity (Q-CHQ-1)
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.19 register (company 0071).
- **Question:** Is (direction, bank name, cheque number) a sufficient identity, given that banks reuse numbers across accounts?
- **Why:** Duplicate detection and uniqueness.
- **Decisions:** none.
- **Evidence:** VERIFIED(docs/PHASE-3.19.md Q-CHQ-1).
- **Options:** A add the drawer account number (incoming) or own bank account (outgoing) to the identity; B keep, warn on suspected duplicates.
- **Answer:** PROPOSED: A for new rows if 0071 allows without schema change; otherwise B with a uniqueness check in the service (UNVERIFIED which columns 0071 has).
- **References:** none.
- **Dependencies:** none.

### Q-CASH-005 Re-presentation of a returned incoming cheque (Q-CHQ-2)
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.19 state machine.
- **Question:** After a return, may the same cheque be deposited again, or must a new cheque be received?
- **Why:** Returned is terminal today; re-presentation is common practice.
- **Decisions:** SRS 11.1; OD-13; Cheques row of 2026-12-11 (explicit authorized transitions, no invented statutory rules).
- **Evidence:** VERIFIED(src/backend/Hasm.Infrastructure/Ledger/ChequeStateMachine.cs line 11 "Re-presentation after return is NOT modelled").
- **Options:** A explicit transition Returned to Portfolio with reason and audit, reversing the return entries per policy; B new cheque only.
- **Answer:** PROPOSED: A, configurable per company (default off) until the specialist confirms practice (RP-04).
- **References:** Syrian Commercial Law cheque provisions (not read: PENDING-EVIDENCE).
- **Dependencies:** Q-CASH-008.

### Q-CASH-006 Outgoing cheques: returned and stop-payment states (Q-CHQ-3)
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.19.
- **Question:** Should issued cheques support "returned by bank" and "stopped/cancelled after issue" with reversing entries?
- **Why:** Outgoing Portfolio goes only to Collected or Cancelled today.
- **Decisions:** SRS 11.1.
- **Evidence:** VERIFIED(docs/PHASE-3.19.md Q-CHQ-3).
- **Options:** add both states / keep.
- **Answer:** PROPOSED: add Returned (bank refused, liability restored) and Stopped (reversal before presentation), each audited with reason.
- **References:** SRS 11.1.
- **Dependencies:** Q-CASH-008.

### Q-CASH-007 Cheque permission codes and policy maker-checker (Q-CHQ-4, Q-CHQ-5)
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.19 management wrapper, policy service.
- **Question:** Which codes (view, register, transition, configure policy) and does a policy version need maker-checker approval?
- **Why:** The services carry no authorization by design; codes are undefined.
- **Decisions:** D-528 ODP-03 C; D-206 (maker-checker for mappings).
- **Evidence:** VERIFIED(docs/PHASE-3.19.md Q-CHQ-4, Q-CHQ-5).
- **Options:** codes per action, branch scope; maker-checker yes/no.
- **Answer:** PROPOSED: `company.cheques.view|register|transition` (branch scope) and `company.chequepolicy.configure|approve` (privileged); policy versions maker-checker like the other mappings.
- **References:** OD-13.
- **Dependencies:** Q-ADM-001.

### Q-CASH-008 Cheque endorsement (مظهّر)
- **Status:** OPEN · **Class:** LEGAL-REG-RESEARCH · **PO approval:** Y · **Blocks:** implementation · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.19 (state `Endorsed` exists and is refused).
- **Question:** SRS 11.1 lists endorsement "where the system and local rules allow". Is endorsing a received cheque to a supplier allowed, and what entries does it create?
- **Why:** The transition is refused pending R-01.
- **Decisions:** SRS 11.1; D-022.
- **Evidence:** VERIFIED(src/backend/Hasm.Infrastructure/Ledger/ChequeStateMachine.cs lines 6, 10, 27: `Endorsed` refused).
- **Options:** none until evidence.
- **Answer:** OPEN: research Syrian Commercial Law cheque endorsement articles (RP-04); refusal stays.
- **References:** R-01; Commercial Law 33/2007 (L-1 read for books only).
- **Dependencies:** Q-ACC-016.

### Q-CASH-009 Cheque intermediate accounts and entries per state
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** implementation · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.19 entries.
- **Question:** Which accounts receive entries at receipt, deposit, collection and return?
- **Why:** Entries slice.
- **Decisions:** OD-13 (per-company configurable policy, default account set; no legislation hard-coded); Cheques row of 2026-12-11.
- **Evidence:** VERIFIED(docs/ROADMAP.md OD-13).
- **Options:** n/a (answered).
- **Answer:** APPROVED: per-company policy validated against the chart; the default set reuses the chart-template cheque accounts.
- **References:** SRS 11.2.
- **Dependencies:** Q-CASH-007.

### Q-CASH-010 Bank reconciliation closing rule (N-320-3)
- **Status:** PROPOSED · **Class:** ACCT-RESEARCH · **PO approval:** Y · **Blocks:** implementation · **Batch:** TBD [WS-OPS]
- **Phase/task:** 3.20 close/decide (no close route today); V-37.
- **Question:** May a reconciliation session close while book items are outstanding (uncleared cheques, deposits in transit) as long as statement balance equals book balance adjusted by the listed outstanding items exactly? Must a non-zero unexplained difference block?
- **Why:** The manager does not require a zero difference; tolerance is zero by D-572, but outstanding items are normal.
- **Decisions:** D-572 (zero tolerance, no write-off, closer differs from reviewer); B-Q1/B-Q2 of 2026-12-11.
- **Evidence:** VERIFIED(docs/evidence/lw-m3/NEEDS.md N-320-3); VERIFIED(docs/DECISIONS.md D-572).
- **Options:** A close allowed when the adjusted difference is exactly zero; outstanding items carried to the next session; B require every line matched; C allow an acknowledged difference.
- **Answer:** PROPOSED: A (standard reconciliation; C contradicts zero tolerance).
- **References:** SRS 11.3-11.4.
- **Dependencies:** Q-CASH-012.

### Q-CASH-011 Statement source store for imported bank files (N-320-4) and MT940/CAMT raw records (N-320-2)
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** TBD [WS-OPS]
- **Phase/task:** 3.20 import (answers 501 today).
- **Question:** Where are original statement bytes retained (V-36 condition 2), and how is a per-line raw record kept for MT940/CAMT.053?
- **Why:** Import is disabled until a durable store exists.
- **Decisions:** D-587 (B.8 conditions: hash and retain original bytes); 0074/3.20(c) of 2026-12-11 (CSV/XLSX first).
- **Evidence:** VERIFIED(docs/evidence/lw-m3/NEEDS.md N-320-2, N-320-4); VERIFIED(docs/VERIFICATION-BACKLOG.md V-36).
- **Options:** A store as an encrypted company file under the attachment storage (same key management, retention per D-221), hash in the session row; B database blob.
- **Answer:** PROPOSED: A; MT940/CAMT parsers keep the raw record text (no fabricated evidence) when those adapters are built later.
- **References:** D-221.
- **Dependencies:** Q-SEC-009.

### Q-CASH-012 Correction of a reviewed reconciliation (V-37)
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** Y · **Blocks:** activation · **Batch:** TBD [WS-OPS]
- **Phase/task:** 3.20; 0074 activation.
- **Question:** How is a reviewed session with a found problem corrected without forced closure?
- **Why:** The owner withdrew the "close and correct next session" fallback.
- **Decisions:** D-587; V-36 condition 4.
- **Evidence:** VERIFIED(docs/VERIFICATION-BACKLOG.md V-37).
- **Options:** A reject-to-matching state with reason, independent re-review, append-only history; B reopen of closed sessions (forbidden: closed reconciliations immutable).
- **Answer:** PROPOSED: A, separately designed and reviewed, plus any migration authorization; scenario disabled until then.
- **References:** D-572 (closed immutable).
- **Dependencies:** Q-ADM-010.

### Q-CASH-013 Bank charges and new FX differences found during reconciliation
- **Status:** PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** TBD [WS-OPS]
- **Phase/task:** 3.20 adjustments.
- **Question:** SRS 11.4 requires a separate adjustment document under approvals. Which document: a payment voucher drafted from the statement line, or a journal?
- **Why:** No adjustment document exists; no automatic write-off allowed.
- **Decisions:** SRS 11.4; D-572.
- **Evidence:** VERIFIED(docs/SRS.md 11.4).
- **Options:** A draft cash payment/receipt voucher linked to the statement line, normal approval; B draft manual journal.
- **Answer:** PROPOSED: A (voucher approval path and cash rules apply; the match then links the approved voucher).
- **References:** SRS 11.4.
- **Dependencies:** Q-ACC-001.

### Q-CASH-014 Reconciliation activation (0074) and LW-M12 reconciliation permissions
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** TBD [WS-OPS] · **DP:** DP-02
- **Phase/task:** 3.20 (API without close wired by #802).
- **Question:** Presets for `company.reconciliation.{import,match,review,acknowledge}` and the activation instruction of 0074 once V-36 conditions 1-3 are enforced in code (V-57).
- **Why:** Nobody holds the codes; conditions 1-3 are caller-supplied today.
- **Decisions:** D-587 (0074 authorized at rev5, inert); D-572; D-630.
- **Evidence:** VERIFIED(docs/VERIFICATION-BACKLOG.md V-36, V-57).
- **Options:** presets per DP-02 A/B/C.
- **Answer:** PROPOSED: dedicated presets (DP-02 A), review/acknowledge privileged; activation only after V-57 is fixed.
- **References:** docs/owner-requests/LW-M12-OWNER-REQUESTS.md.
- **Dependencies:** Q-ADM-001.
## FX: foreign currency

### Q-FX-001 Clearing of FX rounding residuals (Q-FX-1)
- **Status:** APPROVED · **Class:** ACCT-RESEARCH · **PO approval:** N · **Blocks:** activation · **Batch:** TBD [WS-FX]
- **Phase/task:** 3.18 (e)/(f); OR-20.
- **Question:** How is a base remainder at zero foreign balance (or at an unchanged rate) cleared?
- **Why:** D-459 blocks year end meanwhile.
- **Decisions:** Q-FX-1 of 2026-12-11 (design a dedicated mapped rounding-residual correction, maker-checker, reason, audit, never FX gain/loss; activation and guard replacement pending evidence and exact authorization).
- **Evidence:** VERIFIED(docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md row Q-FX-1). FINDING: docs/PHASE-3.18.md still says "owner-reserved (Q-FX-1)"; the progress audit 9.3 already noted Q-FX was decided.
- **Options:** n/a (direction answered).
- **Answer:** APPROVED (direction). Open owner acts: exact authorization of the year-end guard replacement (Q-FX-011); tax effect PENDING-EVIDENCE.
- **References:** IAS 21.28 (EVIDENCE READ); OR-20.
- **Dependencies:** Q-FX-011, Q-ACC-015.

### Q-FX-002 Exchange-rate sources and rate types (Q-FX-2)
- **Status:** APPROVED · **Class:** LEGAL-REG-RESEARCH · **PO approval:** N · **Blocks:** validation · **Batch:** TBD [WS-FX]
- **Phase/task:** 3.18 (c) rate source and closing confirmation (exact SQL needed).
- **Question:** One rate per currency and date, or several rate types; which source is legally required?
- **Why:** Remeasurement needs the closing-rate rule.
- **Decisions:** Q-FX-2 of 2026-12-11 (configurable auditable rate sources/types; record the applicable rate; never invent the Syrian legal source or auto-pick a rate).
- **Evidence:** VERIFIED(docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md row Q-FX-2). FINDING: docs/PHASE-3.18.md F10 still describes "R1 holds ONE rate" as the default and Q-FX-2 as open; the 3.18 (c) design must follow the decided configurable rate types.
- **Options:** n/a (direction answered).
- **Answer:** APPROVED (configurable rate types); the legally required source for Syrian entities remains PENDING-EVIDENCE (RP-06).
- **References:** IAS 21.8, 21.26.
- **Dependencies:** Q-FX-003, Q-FX-010.

### Q-FX-003 Hyperinflation (IAS 29) and the Syrian pound
- **Status:** OPEN · **Class:** PROFESSIONAL-VALIDATION/EXTERNAL-EVIDENCE · **PO approval:** Y · **Blocks:** release · **Batch:** TBD [WS-FX]
- **Phase/task:** 3.18 docs; Q-FX-3.
- **Question:** Is the Syrian pound a hyperinflationary currency under IAS 29 indicators for entities that apply IFRS, and if so, what does Release 1 do (refuse, disclose a gap, or support restatement)?
- **Why:** Q-FX-3 says IAS 29 must not be permanently excluded without an applicability evaluation; the target market's functional currency makes this material.
- **Decisions:** Q-FX-3 of 2026-12-11 (classified supported/unsupported with documented gaps, fail closed; IAS 29 not excluded without evaluation); AR-42.
- **Evidence:** VERIFIED(docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md row Q-FX-3). UNVERIFIED: any inflation data or professional view (none in the repository).
- **Options:** A evaluate now with the specialist; until then unsupported and disclosed; B support IAS 29 restatement in Release 1 (large scope).
- **Answer:** OPEN: research and specialist view (RP-07); interim: unsupported, fail closed, disclosed.
- **References:** IAS 29 paras 3-4 indicators (not read); IAS 21.42-43.
- **Dependencies:** Q-ACC-016, Q-ACC-017.

### Q-FX-004 Remeasurement basis: reversal on the next day versus cumulative delta
- **Status:** PROPOSED · **Class:** ACCT-RESEARCH · **PO approval:** Y · **Blocks:** implementation · **Batch:** TBD [WS-FX]
- **Phase/task:** 3.18 (e) period-end remeasurement.
- **Question:** Is the period-end remeasurement of monetary items posted and automatically reversed on the first day of the next period, or posted as the delta between the new closing value and the previous carrying value?
- **Why:** The arithmetic library chooses no basis (open question 1 of docs/PHASE-3.18-OPEN-QUESTIONS.md).
- **Decisions:** D-527 ODP-20 (IAS 21 monetary retranslation in 3.18).
- **Evidence:** VERIFIED(docs/PHASE-3.18-OPEN-QUESTIONS.md item 1).
- **Options:** A delta to a tracked carrying value per account and currency (no reversal entries); B post and auto-reverse.
- **Answer:** PROPOSED: A (realized differences at settlement use the tracked carrying value, matching the F4 worked example of docs/PHASE-3.18.md); B doubles entries and complicates settlement.
- **References:** IAS 21.23, 21.28 (EVIDENCE READ).
- **Dependencies:** Q-FX-005.

### Q-FX-005 Monetary versus non-monetary classification source
- **Status:** PROPOSED · **Class:** ACCT-RESEARCH · **PO approval:** Y · **Blocks:** implementation · **Batch:** TBD [WS-FX]
- **Phase/task:** 3.18 (e).
- **Question:** Where does the system learn that an account holds monetary items (retranslated) or non-monetary ones (historical rate)?
- **Why:** Open question 2 of the 3.18 open-questions file; no classification exists.
- **Decisions:** none.
- **Evidence:** VERIFIED(docs/PHASE-3.18-OPEN-QUESTIONS.md item 2).
- **Options:** A an explicit account attribute set in the chart, defaulted by account type (cash, bank, receivables, payables monetary; inventory, prepayments for goods, advances received for goods non-monetary), change audited and blocked after foreign postings; B inferred at run time.
- **Answer:** PROPOSED: A.
- **References:** IAS 21.16 (definition, not recorded as read).
- **Dependencies:** Q-FX-004, Q-AR-003.

### Q-FX-006 Lack of exchangeability and multiple official rates
- **Status:** OPEN · **Class:** ACCT-RESEARCH · **PO approval:** Y · **Blocks:** validation · **Batch:** TBD [WS-FX]
- **Phase/task:** 3.18 (c).
- **Question:** If the market has several rates or a currency is not exchangeable (IAS 21 amendment on lack of exchangeability), which rate does a company use and how is it evidenced?
- **Why:** Open question 3 of the 3.18 file; Q-FX-2 forbids auto-picking a rate.
- **Decisions:** Q-FX-2 of 2026-12-11.
- **Evidence:** VERIFIED(docs/PHASE-3.18-OPEN-QUESTIONS.md item 3).
- **Options:** none until the specialist view.
- **Answer:** OPEN: the configurable rate type and evidence fields of Q-FX-002 hold the user's choice; the estimation rule is a specialist question (RP-06).
- **References:** IAS 21.19A-19F (2023 amendment; not read).
- **Dependencies:** Q-FX-002.

### Q-FX-007 Realized differences on partial settlements
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** TBD [WS-FX]
- **Phase/task:** 3.18 (d); 3.17 settlement (Q-R5 refuses until 3.18).
- **Question:** Release proportionally on intermediate settlements and the exact remainder on the final one?
- **Why:** Needed for 3.17 B-slices in foreign currency.
- **Decisions:** P10 of 2026-12-11 (no equal-rate requirement; never hide differences by tolerance).
- **Evidence:** VERIFIED(docs/PHASE-3.18.md F4 worked example; `FxDifferenceArithmetic` exists, unwired).
- **Options:** as the plan / other.
- **Answer:** PROPOSED: as the plan (proportional release half away from zero, exact final residual, residual at an unchanged rate is a rounding residual per Q-FX-001).
- **References:** IAS 21.28.
- **Dependencies:** Q-FX-001.

### Q-FX-008 Mixed-currency aggregation and presentation currency (3.24)
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** TBD [WS-FX]
- **Phase/task:** 3.24 mixed currency (refused today); 3.18 F13.
- **Question:** Which rates convert another company's figures into the presentation currency of an aggregation report?
- **Why:** Mixed currency is refused fail closed.
- **Decisions:** D-217 (aggregation, never consolidation); Q-FX-3.
- **Evidence:** VERIFIED(docs/PHASE-3.18.md F13).
- **Options:** A closing rate for balances, period average or transaction rate for income/expense, difference shown separately, labelled aggregation; B closing rate for everything.
- **Answer:** PROPOSED: A as F13 states.
- **References:** IAS 21.39-40 (EVIDENCE READ).
- **Dependencies:** Q-FX-002.

### Q-FX-009 Manual rate override and rate validation
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** TBD [WS-FX]
- **Phase/task:** 3.1x currencies (live); D-556.
- **Question:** May a user override the dated rate?
- **Why:** Reference.
- **Decisions:** SRS 5.7; D-011; D-556.
- **Evidence:** VERIFIED(docs/SRS.md 5.7; docs/DECISIONS.md D-556 title).
- **Options:** n/a (answered).
- **Answer:** APPROVED: with permission, reason and audit; central validator live.
- **References:** docs/FX-RATE-VALIDATION-AUDIT.md.
- **Dependencies:** none.

### Q-FX-010 Base currency change after data exists
- **Status:** APPROVED · **Class:** TECH · **PO approval:** N · **Blocks:** none · **Batch:** TBD [WS-FX]
- **Phase/task:** company configuration.
- **Question:** May the base currency change once postings exist?
- **Why:** Reference.
- **Decisions:** D-456.
- **Evidence:** VERIFIED(docs/DECISIONS.md D-456 title "refused while ...").
- **Options:** n/a (answered).
- **Answer:** APPROVED: refused.
- **References:** none.
- **Dependencies:** none.

### Q-FX-011 Replacement of the year-end foreign-balance guard (3.18 f)
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** TBD [WS-FX]
- **Phase/task:** 3.18 (f) year end and carry-forward.
- **Question:** Authorize the exact guard diff (and any Class B migration) that replaces the D-459 check once remeasurement and residual clearing exist.
- **Why:** Marked AUTH in the 3.18 plan.
- **Decisions:** D-459; Q-FX-1 of 2026-12-11.
- **Evidence:** VERIFIED(docs/PHASE-3.18.md row (f) "AUTH for the guard diff").
- **Options:** authorize / keep D-459.
- **Answer:** PROPOSED: authorize after Opus review and database-safety review of the exact diff.
- **References:** IAS 21.23.
- **Dependencies:** Q-FX-001, Q-FX-004.

## TAX: taxes and rounding

### Q-TAX-001 Syrian indirect-tax regime applicable to sales and purchases (R-04)
- **Status:** OPEN · **Class:** LEGAL-REG-RESEARCH · **PO approval:** Y · **Blocks:** activation · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.13 S4d-7 tax wiring; 3.15 E-2; 3.16 taxed sales; 3.23 tax report.
- **Question:** Which indirect taxes or fees apply (for example the consumption spending fee), with which taxable event, base (net of discounts or not), inclusive pricing, rates by category and effective dates?
- **Why:** Taxed commercial documents stay Pending/refused until evidence exists (OR-10, OR-19, D-602); SRS 6.4 defers national e-invoicing but the engine still needs the rules a company must configure.
- **Decisions:** SRS 6; D-012; D-602; D-529 ODP-09, ODP-11; OR-10, OR-19.
- **Evidence:** VERIFIED(docs/ACCOUNTING-EXTERNAL-RESEARCH-REQUESTS.md R-04, hosts refused).
- **Options:** none until evidence.
- **Answer:** OPEN: research R-04 (RP-02). Note: the engine is rule-configurable (SRS 6.1); HASM must not ship invented rates (V-44).
- **References:** R-04, R-05.
- **Dependencies:** Q-TAX-002, Q-PUR-008.

### Q-TAX-002 Tax rounding rule (per line or per document, increment)
- **Status:** OPEN · **Class:** LEGAL-REG-RESEARCH · **PO approval:** Y · **Blocks:** activation · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.10 tax engine (live), 3.13 partial invoicing (D-204 "configured tax rounding method").
- **Question:** Does Syrian practice or law prescribe line-level or document-level rounding of tax, and an increment?
- **Why:** P1-10 tax rounding PENDING-EVIDENCE; D-457 refuses early on pricing/tax net mismatch.
- **Decisions:** P1-10 (OWNER-DIRECTION, tax rounding per verified rules); D-204; D-457.
- **Evidence:** VERIFIED(docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md P1-10, OR-19).
- **Options:** configurable per company (line / document, increment) once the legal default is known.
- **Answer:** OPEN: keep configurable modes with no claimed legal default; research R-04.
- **References:** R-04.
- **Dependencies:** Q-TAX-001, Q-ACC-015.

### Q-TAX-003 Tax-inclusive prices: back-calculation and discount interaction
- **Status:** PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.10/3.11 (live), 3.16 B2.
- **Question:** For inclusive prices, is the net derived per line before discounts or after, and how is the residual of back-calculation handled so that pricing, tax and posting agree (no silent disagreement, P1-10)?
- **Why:** D-457 refuses mismatches; inclusive sales are common.
- **Decisions:** P1-10; D-457; OD-8 (net sales from the snapshot).
- **Evidence:** VERIFIED(docs/DECISIONS.md D-457 example qty 3 x 0.835).
- **Options:** A discount first, then extract tax from the discounted inclusive amount, gross fixed and tax = gross - round(net); B extract tax first.
- **Answer:** PROPOSED: A (the customer-facing gross never changes); keep the early refusal for unrepresentable cases.
- **References:** OR-19.
- **Dependencies:** Q-TAX-002.

### Q-TAX-004 Withholding tax on payments
- **Status:** PROPOSED · **Class:** LEGAL-REG-RESEARCH · **PO approval:** Y · **Blocks:** none · **Batch:** TBD [WS-POST]
- **Phase/task:** none (3.16 lists withholding as "no approved source").
- **Question:** Is income-tax withholding on supplier payments part of Release 1?
- **Why:** Not in the SRS; Syrian income tax law may require it for some payees.
- **Decisions:** SRS 6.4 (national compliance as future localization modules).
- **Evidence:** VERIFIED(docs/PHASE-3.16.md out-of-scope list "withholding tax and customs (no approved source)").
- **Options:** in scope / out of scope with extension point.
- **Answer:** PROPOSED: out of Release 1 (localization module later); research R-05 to know what is excluded.
- **References:** Income Tax Law 24/2003 (L-2 read for accounting rules only).
- **Dependencies:** Q-TAX-001.

### Q-TAX-005 Explicit tax categories and the CHECK replacement of company 0022
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** implementation · **Batch:** TBD [WS-POST]
- **Phase/task:** A-2b (D-520); ODP-11.
- **Question:** Authorize the exact protected CHECK replacement when presented.
- **Why:** Direction approved without Syrian definitions.
- **Decisions:** D-529 ODP-11 (B as direction); D-520.
- **Evidence:** VERIFIED(docs/DECISIONS.md D-529, D-520 title).
- **Options:** authorize / change.
- **Answer:** PROPOSED: authorize after review.
- **References:** none.
- **Dependencies:** Q-TAX-006, Q-ADM-010.

### Q-TAX-006 Separate tax migration and second guard replacement for S4d-7
- **Status:** PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.13 S4d-7 (OR-10).
- **Question:** Authorize the tax migration and the second replacement of `f_8b49ace7` when presented.
- **Why:** Taxed documents stay Pending until then.
- **Decisions:** D-529 ODP-09 (A/A; no advance authorization).
- **Evidence:** VERIFIED(docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md OR-10).
- **Options:** authorize / change.
- **Answer:** PROPOSED: authorize after 5k (Q-CDF-006) and after the tax evidence of Q-TAX-001.
- **References:** OR-10.
- **Dependencies:** Q-CDF-006, Q-TAX-001.

### Q-TAX-007 Tax report: statutory or analytical
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** TBD [WS-RPT]
- **Phase/task:** 3.23 tax report.
- **Question:** Are returns netted against invoices and is the report statutory?
- **Why:** Reference.
- **Decisions:** P7 of 2026-12-11 (invoices and returns separately, labelled non-statutory until jurisdiction evidence).
- **Evidence:** VERIFIED(docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md P7).
- **Options:** n/a (answered).
- **Answer:** APPROVED.
- **References:** IFRS 15 B20-B27 for financial statements.
- **Dependencies:** none.

### Q-TAX-008 Missing tax rule, snapshot immutability and e-invoicing
- **Status:** APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** TBD [WS-POST]
- **Phase/task:** 3.10 (live).
- **Question:** What happens when no tax rule applies; may old invoices be recomputed; is e-invoicing in scope?
- **Why:** Reference.
- **Decisions:** P1-9, D-520 (missing or expired rule refused); SRS 6.3; SRS 1 and 6.4 (e-invoicing out of scope).
- **Evidence:** VERIFIED(docs/SRS.md 6.3-6.4; docs/DECISIONS.md D-520 title).
- **Options:** n/a (answered).
- **Answer:** APPROVED: refuse; immutable snapshot; e-invoicing excluded.
- **References:** SRS 6.
- **Dependencies:** none.
