# Batch 0 Supplement — Execution answer register (223 questions)

Snapshot: 2026-12-15, Cloud integration commit c4b3ac94b99bc8a87a6807b0433eef14dd2e7aed. Prepared by ChatGPT for owner review. Documentation only; no authorization, production activation, protected change, new migration, professional opinion or test result is asserted. The canonical register, recorded owner decisions and stricter binding conditions prevail. Never treat this supplement as a new authority or override. Later exact-head records supersede this snapshot.

Source: [docs/strategy/batch0/QUESTION-REGISTER.md](https://github.com/salem2020s/hasm/blob/c4b3ac94b99bc8a87a6807b0433eef14dd2e7aed/docs/strategy/batch0/QUESTION-REGISTER.md). Each entry preserves the original answer and final resolution, including any binding conditions. Additional proposals below are review candidates, not approvals. OPEN status is not permission to override a gate.

## Q-ACC-001 Order and form of the instruction that opens the D-214 posting gates
- Original status: PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-POST] · **DP:** DP-11 (audit OD-1)
- Canonical answer: PROPOSED: A with the evidence discipline of B (D-619 is respected because each gate still needs its exact-head evidence); C only as a Production (not Beta) condition. P2 forbids re-asking whether to open; this question asks only order and form.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: ACT · Responsible: Owner (instruction), Cloud (evidence pack T-ACC-008). Binding conditions: Gate-by-gate exact-head evidence AND explicit recorded owner instruction per gate; nothing opened by the acceptance Evidence to close: Per-gate review record bound to exact head + owner instruction
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding. Entries citing OD-n/T-n remain owner-only and OPEN.
- Remaining evidence categories: exact authorization, activation/release.

## Q-ACC-002 Correction of posted entries: reversal versus adjustment
- Original status: APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: APPROVED: never edited or deleted; corrected by an independent reversal or adjustment document with references, approvals and audit.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: per entry · Responsible: Cloud (implementation). Binding conditions: Original implementation/authorization conditions in the entry stay binding Evidence to close: n/a for the decision; implementation evidence per entry
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-ACC-003 Date of a reversal journal
- Original status: APPROVED · **Class:** ACCT-RESEARCH · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: APPROVED: never before the original; closed periods respected; closing and opening reversals carry the date of the reversed entry.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: per entry · Responsible: Cloud (implementation). Binding conditions: Original implementation/authorization conditions in the entry stay binding Evidence to close: n/a for the decision; implementation evidence per entry
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-ACC-004 Prior-period errors: correction only, or restatement of comparatives
- Original status: PROPOSED · **Class:** ACCT-RESEARCH · **PO approval:** Y · **Blocks:** validation · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: PROPOSED: A for Release 1, B recorded as a compliance gap for V-13 review; C contradicts SRS 19.5 for Final Closed periods.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: validation · Needed at: REL (compliance claim) / IMPL for B · Responsible: Specialist (V-13), Owner (scope of B in Release 1), Cloud (design). Binding conditions: Owner approval of B; V-13 specialist; closed year never reopened by default; presentation-only; reconcile to immutable ledger; if unavailable disclose and block any IAS 8 compliance claim; tests: material prior-year error, restated opening equity/comparatives, impracticability disclosure Evidence to close: Recorded V-13 view + owner scope decision + passing reconciliation tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the validation gate (table E) is outstanding.
- Remaining evidence categories: evidence, activation/release.

## Q-ACC-005 Posting into Soft Closed periods (PA-1)
- Original status: APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: APPROVED: the approver or reverser must hold the existing `company.journalsoftclosed.post` (company scope); no new code. Implementation still open (TECH).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: implementation · Needed at: IMPL · Responsible: Cloud (implementation). Binding conditions: Original implementation/authorization conditions in the entry stay binding Evidence to close: n/a for the decision; implementation evidence per entry
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-ACC-006 What blocks a period close, and is there a materiality threshold
- Original status: PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: PROPOSED: A, consistent with the zero tolerances already decided; B would be a new accounting policy and is not recommended.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: activation · Needed at: IMPL · Responsible: Owner (confirmation) + Cloud. Binding conditions: Accepted direction A: distinguish harmless unposted drafts or future scheduled runs from actual unresolved effects; Cloud enumerates the blockers and preserves existing close rules; NO rounding write-off threshold; control rule, not an IFRS materiality conclusion; lead confirms compatibility with current code before implementation Evidence to close: Tests and review record at implementation
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later activation gate stays tracked separately.
- Remaining evidence categories: activation/release.

## Q-ACC-007 Year-end carry-forward of inventory layers, open items and open documents
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: PROPOSED: A (no duplication by construction; B would create a second source of truth).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: IMPL · Responsible: Cloud (lead, D-048). Binding conditions: Lead confirms compatibility with current code before implementation Evidence to close: Tests and review record at implementation
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-ACC-008 Back-dated posting: date permissions and limits
- Original status: PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: PROPOSED: B (reuses the engine, no new permission, default off preserves current behaviour).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: ACT · Responsible: Cloud (lead: design and catalogue-only code), Owner (preset grant authorization only). Binding conditions: B+C accepted as direction. C = new catalogue-only date permission (lead, D-048, D-554 precedent; privileged, in no preset). Any preset grant of it goes through D-254 with exact-hash authorization (R-4). Default per the accepted direction: back-dating restricted to holders of the permission; whether existing behaviour changes for current users is reported once as a tension with the register answer B "default off". Configurable age threshold and approval via the existing policy engine; audit effective date and actor; never bypass closed periods Evidence to close: Policy-engine tests incl. closed-period non-bypass; catalogue-only code reviewed; owner exact-hash authorization only if a preset grant is requested
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- Remaining evidence categories: evidence, activation/release.

## Q-ACC-009 Inter-branch clearing account mapping and approver (AR-35 / P11)
- Original status: APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST] · **DP:** DP-07 (audit OD-8)
- Canonical answer: APPROVED (direction, 2026-12-11): explicit company-level mapping, maker-checker, no preset grants. FINDING: the "still open" remark of 2026-12-14 contradicts the 2026-12-11 record; the owner is asked only to confirm that P11 of 2026-12-11 is the governing record (one-line confirmation, see OWNER-DECISIONS-OUTSTANDING).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: implementation · Needed at: IMPL · Responsible: Cloud (implementation). Binding conditions: Original implementation/authorization conditions in the entry stay binding Evidence to close: n/a for the decision; implementation evidence per entry
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-ACC-010 Which transactions create inter-branch clearing entries
- Original status: PROPOSED · **Class:** ACCT-RESEARCH · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: PROPOSED: A (deterministic, auditable, no hidden lines in manual journals); B only if the owner wants per-branch balanced trial balances for every journal (see Q-ACC-011).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: IMPL · Responsible: Cloud + independent reviewer. Binding conditions: Independent accounting review validates Q-ACC-010+011 together; no hidden lines in manual journals Evidence to close: Review record on 3.22 design
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- Remaining evidence categories: evidence.
- Supplement execution proposal: Joint review with Q-ACC-011: explicit cross-branch transfer/settlement only, configured reciprocal accounts, deterministic links, no hidden manual-journal lines. Company-wide tie-out; no independent branch balance-sheet claim.

## Q-ACC-011 Must each branch have a self-balancing trial balance
- Original status: PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: PROPOSED: A for Release 1 unless the owner requires branch balance sheets; B is a larger posting change.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: IMPL · Responsible: Owner (confirmation) + Cloud. Binding conditions: Accepted direction: analytical branch reports for Release 1 labelled as not necessarily self-balancing; no claim of separate branch financial statements; explicit cross-branch documents still reconcile company-wide; full branch balance sheets need an explicit later scope decision; lead confirms compatibility with current code before implementation Evidence to close: Tests and review record at implementation
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.
- Supplement execution proposal: Release 1 analytical branch reporting, labelled not necessarily self-balancing. Lead code compatibility and joint independent review with Q-ACC-010 required.

## Q-ACC-012 Formal consolidation versus simple aggregation
- Original status: APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-FX]
- Canonical answer: APPROVED: simple aggregation only; never presented as consolidated statements.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: per entry · Responsible: Cloud (implementation). Binding conditions: Original implementation/authorization conditions in the entry stay binding Evidence to close: n/a for the decision; implementation evidence per entry
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-ACC-013 Revenue recognition timing and Shape-2 (invoice-carried revenue)
- Original status: APPROVED · **Class:** ACCT-RESEARCH · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: APPROVED: recognition at the evidenced transfer-of-control date, no forced invoice re-dating, no duplicate revenue, later invoicing is a reclassification; Syrian applicability PENDING-EVIDENCE (R-01).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: per entry · Responsible: Cloud (implementation). Binding conditions: Original implementation/authorization conditions in the entry stay binding Evidence to close: n/a for the decision; implementation evidence per entry
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-ACC-014 Right-of-return model (ESC-2): how are expected returns estimated
- Original status: PROPOSED · **Class:** ACCT-RESEARCH · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: PROPOSED: A (no invented algorithm, auditable); C would contradict ESC-2.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: IMPL · Responsible: Cloud, Specialist. Binding conditions: Documented method, evidence, approval, period-end reassessment; no default rate; Syrian applicability pending Evidence to close: Examples + tests; specialist view
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- Remaining evidence categories: evidence.

## Q-ACC-015 Rounding-residual reconciliation mechanism for partial deliveries (V-12)
- Original status: PROPOSED · **Class:** ACCT-RESEARCH · **PO approval:** Y · **Blocks:** release · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: PROPOSED: A; B conflicts with the zero-tolerance decisions; C makes affected periods unclosable.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: release · Needed at: REL · Responsible: Cloud, Owner (exact SQL if any). Binding conditions: Only independently verified arithmetic residuals; mapped rounding account, maker-checker, reason; no automatic write-off; V-12 stays open Evidence to close: V-12 closure evidence
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the release gate (table E) is outstanding.
- Remaining evidence categories: evidence, activation/release.

## Q-ACC-016 Applicability of IFRS to Syrian unlisted entities (R-01 to R-03)
- Original status: OPEN · **Class:** LEGAL-REG-RESEARCH · **PO approval:** Y · **Blocks:** release · **Batch:** both [WS-REL]
- Canonical answer: OPEN: obtain R-02 (Companies Law 29/2011 financial-statement articles) and R-03 (Law 33/2009) texts; then the specialist confirms (Q-ACC-017). PENDING-EVIDENCE.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: release · Needed at: REL · Responsible: Owner (obtain texts), Specialist. Binding conditions: Legal applicability stays pending; no universal IFRS compliance claim; profile is historical (2016), internally inconsistent about unlisted entities (F-1), and not current law Evidence to close: Current consolidated laws R-02/R-03 + specialist determination by entity type
- **Final resolution (PO 2026-12-14/15, D-637):** Accounting requirements configurable (company-level reporting framework settings); no unsupported legal/IFRS compliance claim anywhere in product text; unsupported framework features fail closed. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- Remaining evidence categories: evidence, activation/release.

## Q-ACC-017 Engagement of a qualified Syrian accounting specialist (V-13, V-48)
- Original status: PROPOSED · **Class:** PROFESSIONAL-VALIDATION/EXTERNAL-EVIDENCE · **PO approval:** Y · **Blocks:** release · **Batch:** BATCH-2 [WS-REL] · **DP:** DP-22 (audit OD-2)
- Canonical answer: PROPOSED: A; Cloud prepares the consolidated package (about 24 agent-hours, audit B-08).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: release · Needed at: REL · Responsible: Owner (procurement), Cloud (package). Binding conditions: No engagement or signature claimed; commercial release gated Evidence to close: Signed specialist report on file
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the release gate (table E) is outstanding.
- Remaining evidence categories: evidence, activation/release.

## Q-ACC-018 Guard gap in migrations 0055/0058 for reversal rows inserted in status 5 or 6
- Original status: PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: PROPOSED: authorize after the independent database-safety review of the generated file; template "I authorize exact bytes sha256 <hash> of <path>".
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: ACT · Responsible: Owner, Cloud. Binding conditions: Exact-bytes SHA-256 authorization only after independent database-safety review; acceptance authorizes NO bytes Evidence to close: Owner exact-hash instruction + review record
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- Remaining evidence categories: exact authorization, activation/release.

## Q-ACC-019 Manual journals that credit a cash or bank account (overdraft check)
- Original status: PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: PROPOSED: A, recorded in docs/PHASE-3.14-PA2-VALIDATION-REPORT.md (exists; content not re-read: UNVERIFIED whether it already covers all five).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: activation · Needed at: ACT · Responsible: Cloud. Binding conditions: Rerun PA-2 scenarios on the actual head incl. concurrent payments and reversal overdraft; condition not lifted by this review Evidence to close: Executed scenario results on exact head
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later activation gate stays tracked separately.
- Remaining evidence categories: activation/release.

## Q-ACC-020 Shape-2 recovery questions (S4d-8 Q1-Q10)
- Original status: APPROVED · **Class:** ACCT-RESEARCH · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: APPROVED: keep D-348 creator attribution with separate audit of the recovery actor; refuse on mapping-version conflict; separate recover/resolve permissions, no preset grants, independent actors. Remaining S4d-8 Q5/Q8 per OR-8 stay PENDING-EVIDENCE/owner as recorded there (UNVERIFIED whether any is still live).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: per entry · Responsible: Cloud (implementation). Binding conditions: Original implementation/authorization conditions in the entry stay binding Evidence to close: n/a for the decision; implementation evidence per entry
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-ACC-021 Year-end close with foreign-currency base residuals (D-459 interim guard)
- Original status: APPROVED · **Class:** ACCT-RESEARCH · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-FX]
- Canonical answer: APPROVED: no; the guard stays until 3.18 (f) replaces it under exact authorization (Q-FX-011).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: per entry · Responsible: Cloud (implementation). Binding conditions: Original implementation/authorization conditions in the entry stay binding Evidence to close: n/a for the decision; implementation evidence per entry
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-CDF-001 Cancellation versus reversal of a commercial document
- Original status: APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: APPROVED: cancel only before any effect; afterwards only a reversal or return/credit document.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: M-3.13 · Responsible: Lead. Binding conditions: n/a Evidence to close: n/a
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-CDF-002 Official number allocation and voided numbers
- Original status: APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: APPROVED: allocated at first approval inside the approval transaction (per fiscal year of the document date), kept through re-approval, never reused; the document date stays inside the numbered fiscal year.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: M-3.13 · Responsible: Lead. Binding conditions: n/a Evidence to close: n/a
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-CDF-003 Numbering per branch and configurable prefixes for commercial types
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** activation · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: PROPOSED: A (meets SRS 7.6 without forcing branch sequences on single-branch companies); C fails SRS 7.6.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: activation · Needed at: M-3.16 S2 · Responsible: Lead. Binding conditions: rule change only before first number of a fiscal year; if migration needed it is AUTH Evidence to close: numbering tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later activation gate stays tracked separately.
- Remaining evidence categories: activation/release.

## Q-CDF-004 Is gap-free continuous numbering a legal requirement in Syria
- Original status: OPEN · **Class:** LEGAL-REG-RESEARCH · **PO approval:** N · **Blocks:** validation · **Batch:** BATCH-1 [WS-REL]
- Canonical answer: OPEN: research R-04/R-06; current behaviour (gaps explained by the register) stays.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: validation · Needed at: M-RC · Responsible: Spec. Binding conditions: keep monotonic scoped numbers, immutable voided numbers, gap register and audit; no statutory claim Evidence to close: R-04/R-06 evidence
- **Final resolution (PO 2026-12-14/15, D-637):** Sequential numbering per series; void records immutable; a number is never reused; auditable explanations for voids/gaps; no legal-compliance claim. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- Remaining evidence categories: evidence, activation/release.

## Q-CDF-005 Direct versus separate stock-effect mode
- Original status: APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: APPROVED.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: M-3.13 · Responsible: Lead. Binding conditions: n/a Evidence to close: n/a
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-CDF-006 Slice 5k guard replacement: exact body authorization
- Original status: PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: PROPOSED: authorize after independent review of the generated file and the full PostgreSQL run.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: M-3.13 5k · Responsible: PO (AUTH). Binding conditions: AUTH exact bytes after independent review + full PG run Evidence to close: exact-hash authorization
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- Remaining evidence categories: exact authorization, activation/release.

## Q-CDF-007 Production registration of sales and purchase document types
- Original status: PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: PROPOSED: A (role-0 types carry no financial effect, so they can become usable before D-214 opens; needs the presets of Q-ADM-001).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: M-3.16 · Responsible: PO + Lead. Binding conditions: registration is activation: one reviewed PR, deliberate pin update; effect types follow Q-ACC-001; presets Q-ADM-001 Evidence to close: instruction + exact-head evidence
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- Remaining evidence categories: exact authorization, activation/release.

## Q-CDF-008 S4d-8 activation criteria R3 to R7
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** activation · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: PROPOSED: the lead (Opus review) writes the criteria; no owner decision unless a criterion changes accounting policy.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: activation · Needed at: M-3.13 S4d-8 · Responsible: Lead (Opus). Binding conditions: no policy change without owner Evidence to close: criteria doc
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later activation gate stays tracked separately.
- Remaining evidence categories: activation/release.

## Q-CDF-009 Short close of orders (SHORT-CLOSE-READINGS)
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** activation · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: PROPOSED: apply D-267 as recorded, pinned by `ShortCloseProductionGateTests`, in the registration PR of Q-CDF-007.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: activation · Needed at: M-3.16 · Responsible: Lead. Binding conditions: applied in registration PR Evidence to close: tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later activation gate stays tracked separately.
- Remaining evidence categories: activation/release.

## Q-CDF-010 Recurring documents: may runs auto-approve or auto-post
- Original status: PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-OPS]
- Canonical answer: PROPOSED: B (meets "automatic" without bypassing approvals, satisfies 21.7); C conflicts with D-212 for vouchers.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: M-3.21 · Responsible: PO (scope note) + Lead. Binding conditions: R-2 recorded by the owner before any 3.21 posting design is frozen; drafts default; optional submission into ordinary approval; never bypass required independent approval or posting gates; automatic approval/posting only per R-2 option (i); idempotent runs; failure alerts (a run failing the approval, separation-of-duties or period rules fails and keeps the reason, SRS 21.7) Evidence to close: tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- Remaining evidence categories: evidence.

## Q-CDF-011 Recurring documents: catch-up window and stale-claim policy
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-OPS]
- Canonical answer: PROPOSED: catch-up 0 days default, company-configurable up to 31 days; stale claim 30 min then `claim_expired` with bounded retry; idempotency key mandatory in the document factory. Record as a D-048 decision.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: M-3.21 · Responsible: Lead. Binding conditions: idempotency key mandatory; bounded retry Evidence to close: D-048 record
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-CDF-012 Recurring documents: where the scheduler runs
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-OPS]
- Canonical answer: PROPOSED: A (works identically on Windows and Linux; the lease prevents double runs).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: M-3.21 · Responsible: Lead. Binding conditions: DB lease prevents double runs Evidence to close: tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-CDF-013 Recurring document failure and approval alerts
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-OPS]
- Canonical answer: PROPOSED: a `recurring_run_failed` alert source in the NC inbox, like `cheque_due` (NC S7).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: M-3.21 · Responsible: Lead. Binding conditions: in-app only Evidence to close: tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-CDF-014 Recurring template persistence migration
- Original status: PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-OPS] · **DP:** DP-17
- Canonical answer: PROPOSED: draft after Q-CDF-010; authorize exact bytes after independent review.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: M-3.21 · Responsible: PO (AUTH). Binding conditions: AUTH exact bytes; draft after Q-CDF-010; number per Q-ADM-010 Evidence to close: exact-hash authorization
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- Remaining evidence categories: exact authorization.

## Q-CDF-015 Notification Center external channels
- Original status: APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-OPS]
- Canonical answer: APPROVED: in-app only, 60-second polling, watermark viewed state, no new escalation rules; external channels deferred.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: M-3.13 NC · Responsible: Lead. Binding conditions: n/a Evidence to close: n/a
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-CDF-016 Approval policies for single-user and two-user companies
- Original status: APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: APPROVED: no bypass; independent attestor and approver.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: M-3.2C · Responsible: Lead. Binding conditions: no single-user bypass Evidence to close: n/a
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-CDF-017 Zero-valued receipt lines and independent gifts
- Original status: APPROVED · **Class:** ACCT-RESEARCH · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: APPROVED: refused in Release 1 pending evidence; same-purchase bonus handling preserved. FINDING: the register row should be closed (tracker housekeeping, no owner question).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: M-3.13 S3e · Responsible: Lead. Binding conditions: refused pending evidence; register row housekeeping Evidence to close: row closed
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-CDF-018 Document flow view: 404 versus 403 for uncovered branches
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** activation · **Batch:** BATCH-1 [WS-RPT]
- Canonical answer: PROPOSED: 404 for both reads (does not reveal existence); align `GetAsync` when wiring.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: activation · Needed at: M-LW-M14 · Responsible: Lead. Binding conditions: align GetAsync when wiring Evidence to close: tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later activation gate stays tracked separately.
- Remaining evidence categories: activation/release.

## Q-SAL-001 Phase 3.16 defaults Q-S1 to Q-S10
- Original status: APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** both [WS-POST]
- Canonical answer: APPROVED: the "A" defaults of docs/PHASE-3.16.md section 8 (no quotation expiry or re-pricing, direct invoice and symmetric delivery pair first, cash/mixed refused until D-214 and the linkage exist, overrides refused by default, credit hook inert, representative reference only, invoice-level adjustments refused, returns credit the control account, tracked items refused, no retrospective discounts). Residual items are separate questions below.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: M-3.16 · Responsible: Lead. Binding conditions: Q-S3 depends on D-214; Q-S9 refusal is re-examined only through Q-SAL-004 Evidence to close: n/a
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-SAL-002 Cash and mixed sales: how the cash part produces a receipt
- Original status: PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: PROPOSED: B (one cashier action, voucher keeps its independent approval, no double effect); C violates the separation of the voucher approval.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: M-3.16 B6, M-PA · Responsible: PO (activation) + Lead. Binding conditions: voucher keeps its own independent approval (no combined document, option C refused); no invented receivable/advance; cash/mixed stay refused until D-214 opens Evidence to close: design + tests incl. no double effect
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-SAL-003 Credit-limit enforcement mode and exposure base for Release 1
- Original status: PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: PROPOSED: A with default "require approval"; exposure base as listed; mixed-currency exposures converted at the latest rate for the check only (Indeterminate today, see Q-AR-009).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: activation · Needed at: M-3.17 · Responsible: Lead. Binding conditions: exposure base without double counting; control-only conversion at a documented rate; missing rate = indeterminate, never a silent pass; IFRS 9 ECL / IAS 32 gaps stay retained Evidence to close: tests: partial collection, conversions
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later activation gate stays tracked separately.
- Remaining evidence categories: activation/release.

## Q-SAL-004 Sales of lot-, serial- or expiry-tracked items
- Original status: PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-INV]
- Canonical answer: PROPOSED: A (SRS 9.1 is mandatory); the owner is asked because it reverses an accepted default.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: M-3.16 + 3.8C S2d/S2f · Responsible: PO (scope) + Lead. Binding conditions: explicit owner supersession of the Q-S9 default (not by implication; D-530 explicitly declined option B); explicit valid lot/serial naming (CQ-7, server never picks); expired dispatch refused (CQ-4/5); D-256 CQ-10/11: goods whose required treatment the model cannot represent are identified as unsupported (answers the AR-04 cost-formula-versus-lot-identity concern); D-488 quantity-only acknowledgement stays the activation prerequisite; the reserved-stock part of Q-S9 and the tracked-item refusal in reservations (Q-R3, Q-INV-005) are NOT changed by R-1; no costing-policy change; tracked posting stays behind the per-company gate and unavailable until tested Evidence to close: owner record; new task (Part 5); PG facts
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- Remaining evidence categories: evidence.

## Q-SAL-005 Service lines: revenue without cost of goods sold
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: PROPOSED: A (no inventory exists to measure; matches OD-5 "not applicable, never zero").
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: M-3.16 · Responsible: Lead. Binding conditions: cost "not applicable", never zero Evidence to close: tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-SAL-006 Margin monitoring for services and returns
- Original status: PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: PROPOSED: A (no invented cost).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: M-3.16 · Responsible: Lead. Binding conditions: no invented cost Evidence to close: tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-SAL-007 Returns without an original document
- Original status: APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: APPROVED: no; refuse.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: M-3.16 B4 · Responsible: Lead. Binding conditions: refuse when cost not provable Evidence to close: n/a
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-SAL-008 Return settlement: credit, refund liability or cash refund
- Original status: APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: APPROVED: credit the customer control account; a refund or cash payout is a separate 3.17 action.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: M-3.16 · Responsible: Lead. Binding conditions: refund/cash payout separate 3.17 action Evidence to close: n/a
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-SAL-009 Payment terms and due dates sealed at approval (P-TERMS)
- Original status: APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: APPROVED: sealed at approval. P-TERMS implementation is still open (TECH).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: implementation · Needed at: M-3.16 · Responsible: Lead. Binding conditions: P-TERMS implementation still open Evidence to close: implementation + tests
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-PUR-001 Partial supplier invoice whose net differs from the proportional receipt share (Q-CP4a-1)
- Original status: OPEN · **Class:** ACCT-RESEARCH · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST] · **DP:** DP-06
- Canonical answer: OPEN (no recommendation in the sources; C is the safe interim and stays). Specialist question for RP-03.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: implementation · Needed at: M-3.15 S7+ · Responsible: Spec + PO. Binding conditions: interim C (refuse; code constant `value_differs_from_receipt_valuation` in `Purchasing/SupplierInvoiceClearing.cs:8`, D-313 names it `invoice_value_differs_from_receipt`) stays; no write-off of unexplained difference; variance path only after Spec + Opus review Evidence to close: specialist ruling RP-03; Opus review; GRNI tie-out tests
- **Final resolution (PO 2026-12-14/15, D-637):** Purchase-price differences accounted by their effect on remaining inventory and on sold quantities under the approved costing rules; compositions not supported by those rules fail closed pending accounting verification. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- Remaining evidence categories: evidence, activation/release.
- Supplement execution proposal: Preserve exact-match interim refusal for unsupported variances. Develop isolated cost-allocation examples for stock remaining versus sold, with GRNI tie-out and reversals; do not activate variance recognition without specialist and independent accounting review.

## Q-PUR-002 Receipt recognition date fact and link (Q-CP4a-2, E-5)
- Original status: PROPOSED · **Class:** TECH · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST] · **DP:** DP-06
- Canonical answer: PROPOSED: A (explicit lineage, no inference); UNVERIFIED as owner preference.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: M-3.15 S6 · Responsible: Lead. Binding conditions: sealed link row; exact migration AUTH separate Evidence to close: design in S6 rev 6
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-PUR-003 Who posts the uninvoiced-return journal (Q-CP4a-3, S8-2, V-43)
- Original status: PROPOSED · **Class:** TECH · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST] · **DP:** DP-06
- Canonical answer: PROPOSED: A (one event, one transaction, SRS 19.2); ambiguous lineage stays refused. Lead may reclassify as TECH (Opus) rather than an owner question.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: M-3.15 S8 · Responsible: Lead (Opus). Binding conditions: one event, one transaction (SRS 19.2); explicit original lineage; ambiguity fails closed; Opus review; idempotency/concurrency tests Evidence to close: review record, tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-PUR-004 GRNI reconciliation: net debit equality (Q-CP4a-4, R6-2)
- Original status: PROPOSED · **Class:** TECH · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST] · **DP:** DP-06
- Canonical answer: PROPOSED: accept net debit equality.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: M-3.15 S6 rev 6 · Responsible: Lead (Opus). Binding conditions: net debit equality is accepted only together with verification of declared source components and account identity; netting must not conceal offsetting errors; independent accounting review Evidence to close: review record, adversarial tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- Remaining evidence categories: evidence.

## Q-PUR-005 Late landed cost after goods are sold (Q-CP4a-5, V-45)
- Original status: APPROVED · **Class:** ACCT-RESEARCH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST] · **DP:** DP-06
- Canonical answer: APPROVED: stays refused until the reviewed amendment exists. FINDING: DP-06 item 5 re-asks a question D-258 already answered; only the amendment design (TECH, Opus) is open.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: implementation · Needed at: M-3.15 · Responsible: Lead (Opus). Binding conditions: refused until reviewed amendment of the revaluation mechanism; never silently expensed Evidence to close: amendment design
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-PUR-006 Switch receipt-share arithmetic to the exact derivation (Q-CP4a-7)
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST] · **DP:** DP-06
- Canonical answer: PROPOSED: yes (technical parity, no policy).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: M-3.15 S6 · Responsible: Lead. Binding conditions: parity test on every vector Evidence to close: parity tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-PUR-007 S6 revision 6 design and register SQL authorization
- Original status: PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST] · **DP:** DP-15
- Canonical answer: PROPOSED: design approval now with the DP-15 template; exact SQL after generator, delta review and a real cluster run (77 cases, 9 mutants, C31..C40).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: M-3.15 S6 · Responsible: PO (AUTH) + Lead. Binding conditions: design approval only; exact SQL needs separate AUTH after generator, delta review and real-cluster run; migration number per Q-ADM-010 Evidence to close: exact-hash authorization
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- Remaining evidence categories: exact authorization.
- Supplement execution proposal: DP-15 design-only approval text prepared in prior owner discussion; verify recorded owner instruction before acting. Rev6 logical draft hash 861463f4953688e5358b5e5db265bd9f2cee72627ddfeeaaab88780e58472abf identifies design only. Generate final bytes, independent delta review, isolated real-schema tests (77 cases, 9 mutants, plus C31–C40). No SQL authorization here.

## Q-PUR-008 Expected tax on supplier invoices and recoverable split (Q-CP4a-6, E-2, V-44)
- Original status: OPEN · **Class:** LEGAL-REG-RESEARCH · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-POST] · **DP:** DP-06
- Canonical answer: OPEN: stays FAIL-CLOSED; see Q-TAX-001.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: activation · Needed at: M-3.15, M-3.25 · Responsible: Spec + PO. Binding conditions: fail-closed; no invented rates/rounding; effective-dated source, tax point, recoverable split, sealed evidence Evidence to close: authoritative source, rule design
- **Final resolution (PO 2026-12-14/15, D-637):** Authorized, effective-dated tax rules and invoice evidence; recoverable and non-recoverable amounts separated; no tax treatment is invented; no rule configured means fail closed. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- Remaining evidence categories: evidence, activation/release.

## Q-PUR-009 Composite supplier invoices with non-receipt lines; corrections of approved invoices
- Original status: APPROVED · **Class:** ACCT-RESEARCH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: APPROVED (direction): linked documents with source-invoice linkage; append-only correction/release mechanism with its own design, review and migration authorization. Design work remains (TECH, Opus).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: implementation · Needed at: M-3.15 · Responsible: Lead (Opus). Binding conditions: own design/migration/authorization for append-only correction rows Evidence to close: design
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-PUR-010 Free goods, bonuses and gifts on purchases
- Original status: OPEN · **Class:** PROFESSIONAL-VALIDATION/EXTERNAL-EVIDENCE · **PO approval:** N · **Blocks:** validation · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: OPEN: refusal stays; specialist pointer requested (RP-05).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: validation · Needed at: M-3.13 S3e, M-RC · Responsible: Spec. Binding conditions: refusal stays; same-purchase bonus unchanged; never nil or invented fair value Evidence to close: RP-05 ruling
- **Final resolution (PO 2026-12-14/15, D-637):** Approved same-purchase identical-bonus cost allocation preserved; independent gifts and unsupported zero-value goods fail closed. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- Remaining evidence categories: evidence, activation/release.

## Q-PUR-011 Foreign-currency landed charges after Phase 3.18
- Original status: PROPOSED · **Class:** ACCT-RESEARCH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-FX]
- Canonical answer: PROPOSED: A (IAS 21.21 transaction-date rate; EVIDENCE READ per S-2); settlement differences of the charge go through 3.18.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: M-3.18 · Responsible: Lead. Binding conditions: base currency only until 3.18 implemented, reviewed, activated; settlement differences via 3.18 Evidence to close: 3.18 design
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- Remaining evidence categories: evidence.

## Q-PUR-012 Purchase-order settled defaults (P1..P13, SC-Q1/2, PW)
- Original status: APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: APPROVED.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: M-3.15 · Responsible: Lead. Binding conditions: none new Evidence to close: n/a
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-PUR-013 Purchase price variance and invoice revaluation (FE-1)
- Original status: APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: APPROVED: refused; users correct the receipt (receipt-correction document, P11-2). Interacts with Q-PUR-001 for partial invoices.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: M-3.15 · Responsible: Lead. Binding conditions: exact match; tolerance disabled; correct via receipt-correction Evidence to close: n/a
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-INV-001 Shape of the expiry-disposal account mapping (3.8C OQ-1)
- Original status: PROPOSED · **Class:** ACCT-RESEARCH · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-INV] · **DP:** DP-08
- Canonical answer: PROPOSED: (a) as the plan recommends (reuses the versioned configuration and its review path, fails closed per group); accounting reviewer confirms the debit class (expense vs loss).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: M-3.8C S3c · Responsible: Lead + Spec. Binding conditions: accounting reviewer confirms debit class; refuse disposal posting until mapping and accounting tests exist; fail closed per group; no activation Evidence to close: reviewed mapping design, accounting tests, PG facts
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- Remaining evidence categories: evidence.

## Q-INV-002 Is Phase 3.8C complete without reservations (OQ-4)
- Original status: PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** none · **Batch:** BATCH-1 [WS-INV]
- Canonical answer: PROPOSED: (b); reservations remain Release 1 scope.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: none · Needed at: M-3.8C close · Responsible: Lead. Binding conditions: reservations stay Release 1 scope with own contract Evidence to close: roadmap row split recorded
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later none gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-INV-003 Which 3.13 return slice carries tracking details of commercial returns (OQ-5)
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-INV]
- Canonical answer: PROPOSED: the 3.16 B4 sales-return slice and the 3.15 S8 purchase-return slice each carry tracking details for their direction; lead records it.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: M-3.16 B4, M-3.15 S8 · Responsible: Lead. Binding conditions: tracking lineage per D-203/CQ-13; expired returns never re-enter saleable stock Evidence to close: D-048 record in DECISIONS.md
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-INV-004 Third parent for tracking entries of a stock adjustment (OQ-8)
- Original status: PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-INV]
- Canonical answer: PROPOSED: authorize when the exact migration and allowlist diff are presented with the F9-b verification.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: M-3.8C adjustment tracking · Responsible: PO (AUTH) + Lead. Binding conditions: AUTH exact guard/migration bytes with F9-b verification; independent database-safety review; no advance authorization Evidence to close: exact-hash authorization, PG run
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- Remaining evidence categories: exact authorization.

## Q-INV-005 Reservation defaults (Q-R1 to Q-R6)
- Original status: APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-INV]
- Canonical answer: APPROVED: warehouse-scoped create/release; expiry mandatory, default 24 hours, maximum 30 days; tracked items refused; no automatic consumption; one warehouse per reservation; low-stock alert on physical on-hand with available shown.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: M-3.8C reservations · Responsible: Lead. Binding conditions: Q-R7 excluded (see Q-INV-006) Evidence to close: n/a
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-INV-006 May a stock-reducing posting override a reservation (Q-R7)
- Original status: PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-INV]
- Canonical answer: PROPOSED: B for reversals and corrections of already posted documents only (they restore a prior state and must not be blockable), A for every new issue; C not offered.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: M-3.8C reservations · Responsible: Lead (Opus). Binding conditions: override only for authorized reversal/correction of an already posted document, atomic audited release; new issues never override; never override physical/serial/lot availability or create unauthorized negative stock; if reversal impossible then controlled Pending recovery; separately reviewed design before code Evidence to close: reviewed Q-R7 design, concurrency tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- Remaining evidence categories: evidence.

## Q-INV-007 Valuation method conversion and its guard modification (3.8D Q4)
- Original status: PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-INV] · **DP:** DP-09 (Q4 part)
- Canonical answer: PROPOSED: build and review first, authorize the exact diff; if not ready by RC, the owner decides an explicit scope deferral (SRS 9.2 requires "controls for changing the method").
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: M-3.8D Q4 · Responsible: PO (AUTH) + Lead. Binding conditions: AUTH exact guard diff when presented; build and review first; if not ready by RC the owner records an explicit scope deferral (SRS requires the controls) Evidence to close: exact-hash authorization or recorded deferral
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- Remaining evidence categories: exact authorization.

## Q-INV-008 Inventory revaluation contract RQ-1 to RQ-16
- Original status: APPROVED · **Class:** ACCT-RESEARCH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-INV] · **DP:** DP-09 (RQ part)
- Canonical answer: APPROVED. FINDING: DP-09 and audit OD-10 are stale on this point; only the RQ-9 pre-implementation evidence (independent database-safety review, reader regression) and the Q4 guard diff (Q-INV-007) remain.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: implementation · Needed at: M-3.8D · Responsible: Lead. Binding conditions: RQ-9 pre-implementation evidence (independent database-safety review, reader regression) still required Evidence to close: RQ-9 evidence
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-INV-009 Revaluation write-up (reversal of write-downs) in Release 1
- Original status: APPROVED · **Class:** PROFESSIONAL-VALIDATION/EXTERNAL-EVIDENCE · **PO approval:** N · **Blocks:** validation · **Batch:** BATCH-1 [WS-INV]
- Canonical answer: APPROVED: write-down only; the gap must be in the V-48 professional package and the release notes.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: validation · Needed at: M-RC · Responsible: Spec. Binding conditions: write-down only stays; gap goes in V-48 package and release notes; no claim of IAS 2 reversal compliance; no arbitrary write-ups Evidence to close: V-48 decision
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-INV-010 Back-dated compensation journal writer contract (3.8D CI)
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-INV]
- Canonical answer: PROPOSED: A; escalate only a concrete conflict found while writing it.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: M-3.8D CI · Responsible: Lead (Opus). Binding conditions: escalate only a concrete conflict found while writing; Opus review Evidence to close: engineering contract + review record
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-INV-011 Transfers between branches: one-step or with goods in transit
- Original status: PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-INV]
- Canonical answer: PROPOSED: A unless the owner requires in-transit tracking (B is a new workflow).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: M-3.22 · Responsible: Lead. Binding conditions: option B (in-transit) is a NEW workflow and would need owner decision; Q-ACC-010 clearing interaction Evidence to close: confirm code does one-step; D-048 record
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-INV-012 Consignment stock (goods held for or at third parties)
- Original status: PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** none · **Batch:** BATCH-1 [WS-INV]
- Canonical answer: PROPOSED: out of Release 1 scope (no SRS source); recorded so it is not invented later.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: none · Needed at: M-RC scope · Responsible: Lead. Binding conditions: recorded as out of scope; no invention later Evidence to close: scope list entry
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later none gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-INV-013 Negative stock exception and provisional cost
- Original status: APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-INV]
- Canonical answer: APPROVED: refused by default; limited authorized exception for eligible moving-average items with provisional cost and later settlement; never FIFO, lot or serial.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: M-3.8 · Responsible: Lead. Binding conditions: never FIFO, lot or serial Evidence to close: n/a
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-INV-014 Specific identification costing for serial items
- Original status: APPROVED · **Class:** ACCT-RESEARCH · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-INV]
- Canonical answer: APPROVED: no; companies acknowledge "quantity-only" tracking at activation. Compliance gap goes to V-48.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: validation · Needed at: M-RC · Responsible: Spec. Binding conditions: quantity-only acknowledgement at activation; no claim of suitability for non-interchangeable or project inventory; V-48 Evidence to close: V-48
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-INV-015 Cost-of-sales statement and informational valuation columns
- Original status: APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-RPT]
- Canonical answer: APPROVED: "not applicable" (never zero) until inventory data exists; informational columns labelled with date and basis, never affecting valuation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: M-3.8E · Responsible: Lead. Binding conditions: "not applicable", never zero Evidence to close: n/a
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-INV-016 Opening tracking data at cutover (lots, serials, expiry)
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-MIG]
- Canonical answer: PROPOSED: A.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: M-3.27 · Responsible: Lead. Binding conditions: existing stocked tracked items need explicit reconciliation before activation; tracking entries in same transaction Evidence to close: template + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-AR-001 Phase 3.17 defaults Q-R1 to Q-R8 and R3 answers
- Original status: APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: APPROVED: ledger derived from documents and allocations reconciled to the control account; independent approver for allocations; notes linked and capped; FX on settlement refused until 3.18; ageing by due date with configurable buckets; impairment out of scope as a recorded gap; only the verified control-account portion of a voucher is allocable; minor-unit precision enforced; set-off refused pending evidence.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: per entry · Responsible: Cloud (implementation). Binding conditions: Original implementation/authorization conditions in the entry stay binding Evidence to close: n/a for the decision; implementation evidence per entry
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-AR-002 Allocation permission codes and presets
- Original status: PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-POST] · **DP:** DP-01 (view part)
- Canonical answer: PROPOSED: `company.allocations.view` (ordinary), `.allocate` and `.unallocate.request` (ordinary), `.unallocate.approve` (privileged); placed in the operational presets of Q-ADM-001, none in Company Administrator.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: ACT · Responsible: Cloud (codes), Owner (preset grant). Binding conditions: Codes: lead decision (D-048), catalogue-only, privileged, in no preset; preset placement: D-254 exact-hash authorization (owner); acceptance authorizes no preset grant Evidence to close: Owner exact-hash authorization of the preset migration only
- **Final resolution (PO 2026-12-14/15, D-637):** Final PO classification: view ordinary read-only; allocate ordinary (prepares/requests an allocation; never bypasses the existing independent financial approval); unallocate.request ordinary; unallocate.approve PRIVILEGED. Company/branch scope, segregation of duties, independent approval, audit and Q-AR-001 controls kept; no self-approval; Company Administrator NOT widened; placement only in the dedicated operational presets of Q-ADM-001/D-254/D-528. Contradiction resolved: the original Answer (view ordinary, allocate/request ordinary, approve privileged) is ADOPTED; the 2026-12-14 Reconciled line ('privileged, in no preset' for all codes) is superseded for the CLASSIFICATION only (its 'no preset grant without exact-hash authorization' limit stays); the ChatGPT line merely repeated the Answer. A permission-classification decision, not a preset/migration authorization and not financial activation. Outstanding: Exact-hash preset/migration authorization for the preset grants (D-254, Sitting-A-equivalent).
- Remaining evidence categories: exact authorization, activation/release.
- Supplement execution proposal: D-637 supersedes older classifications: view/allocate/request ordinary, unallocate.approve privileged. Allocate prepares/requests, never bypasses independent financial approval. No self-approval. Missing approved authorization mechanism means fail closed.

## Q-AR-003 Customer advances and supplier prepayments
- Original status: PROPOSED · **Class:** ACCT-RESEARCH · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: PROPOSED: A (separates contract liabilities from receivables, IFRS 15.105-106 presentation); B is simpler but nets liabilities into receivables.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: IMPL · Responsible: Cloud, Specialist. Binding conditions: Mapped accounts, settlement linkage, open-item/GL reconciliation; tax/local applicability pending Evidence to close: Reconciliation tests + review
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- Remaining evidence categories: evidence.

## Q-AR-004 Unallocated receipts and overpayments
- Original status: PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: PROPOSED: A.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: IMPL · Responsible: Cloud (lead, D-048). Binding conditions: Lead confirms compatibility with current code before implementation Evidence to close: Tests and review record at implementation
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-AR-005 Ageing bucket storage and the "invoice date" of purchase due dates
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: PROPOSED: (1) report parameter with a company default; (2) supplier invoice date when present, document date otherwise, sealed at approval (terms usually run from the supplier's invoice).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: IMPL · Responsible: Cloud (lead, D-048). Binding conditions: Lead confirms compatibility with current code before implementation Evidence to close: Tests and review record at implementation
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-AR-006 Statement sign convention and base-currency totals (Q-PT-4)
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** activation · **Batch:** BATCH-1 [WS-RPT]
- Canonical answer: PROPOSED: sign and side declared by each type registration (3.15/3.16), base totals at the sealed document rate; register the sources in the type activation PRs.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: activation · Needed at: IMPL · Responsible: Cloud (lead, D-048). Binding conditions: Lead confirms compatibility with current code before implementation Evidence to close: Tests and review record at implementation
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later activation gate stays tracked separately.
- Remaining evidence categories: activation/release.

## Q-AR-007 Set-off between receivable and payable of the same party
- Original status: OPEN · **Class:** LEGAL-REG-RESEARCH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: OPEN: research Syrian Civil Code set-off (المقاصة) articles; refusal stays.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: implementation · Needed at: IMPL (only if R1 includes set-off) · Responsible: Owner (obtain texts), Specialist. Binding conditions: Refusal stays; no automatic netting; set-off only via specialist-validated, separately reviewed, explicitly authorized workflow Evidence to close: Official Civil Code text + specialist view
- **Final resolution (PO 2026-12-14/15, D-637):** No automatic receivable/payable set-off without a documented legal and accounting basis; any set-off stays an explicit, approved, audited allocation. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- Remaining evidence categories: evidence, activation/release.

## Q-AR-008 Bad debts and write-offs in Release 1
- Original status: PROPOSED · **Class:** ACCT-RESEARCH · **PO approval:** Y · **Blocks:** validation · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: PROPOSED: A (closes the open item and keeps GL and subledger reconciled); ECL stays a disclosed gap.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: validation · Needed at: REL · Responsible: Specialist, Cloud. Binding conditions: Disclosed ECL gap; specialist review before any compliance claim Evidence to close: Specialist view; documented gap in release notes
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the validation gate (table E) is outstanding.
- Remaining evidence categories: evidence, activation/release.

## Q-AR-009 Credit-limit exposure in mixed currencies
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** activation · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: PROPOSED: A.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: activation · Needed at: IMPL · Responsible: Cloud. Binding conditions: Base-currency exposure at dated approved rate for the credit check only; missing/ambiguous rate = indeterminate; no journal Evidence to close: Tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later activation gate stays tracked separately.
- Remaining evidence categories: activation/release.

## Q-CASH-001 Pre-activation owner items PA-1 to PA-8
- Original status: APPROVED · **Class:** OWNER-AUTHORIZATION · **PO approval:** N · **Blocks:** activation · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: APPROVED as directions; remaining owner acts are the exact SQL of the PA-3 guard and PA-4 replacement when presented, and the D-214 activation (Q-ACC-001).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: activation · Needed at: M-PA · Responsible: Lead. Binding conditions: exact SQL AUTH of PA-3/PA-4 remains Evidence to close: n/a
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-CASH-002 Exact SQL of the PA-3 reversal-dimension guard and the PA-4 rejection replacement
- Original status: PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: PROPOSED: authorize after independent database-safety review.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: M-PA · Responsible: PO (AUTH). Binding conditions: AUTH after independent database-safety review; privileged-DBA residual risk documented Evidence to close: exact-hash authorization
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- Remaining evidence categories: exact authorization, activation/release.

## Q-CASH-003 Negative cashbox and bank overdraft
- Original status: APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: APPROVED: physical cashbox never; bank only within an authorized, configured overdraft facility and limit.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: M-3.14 · Responsible: Lead. Binding conditions: n/a Evidence to close: n/a
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-CASH-004 Cheque identity (Q-CHQ-1)
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: PROPOSED: A for new rows if 0071 allows without schema change; otherwise B with a uniqueness check in the service (UNVERIFIED which columns 0071 has).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: M-3.19 · Responsible: Lead + PO (AUTH). Binding conditions: a different identity (drawer/own account, a bank master or a normalized bank key) needs a forward-fix migration with AUTH; until then the current UNIQUE key stays and spelling variants evade it; no silent duplicates Evidence to close: design + exact-hash authorization
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- Remaining evidence categories: evidence.

## Q-CASH-005 Re-presentation of a returned incoming cheque (Q-CHQ-2)
- Original status: PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: PROPOSED: A, configurable per company (default off) until the specialist confirms practice (RP-04).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: M-3.19 · Responsible: PO + Lead. Binding conditions: configurable, default OFF until legal/practice validation (RP-04, PO approval); no duplicate recognition; forward-fix migration with exact-hash AUTH (Part 2 C4: the log CHECK allows no transition into Portfolio and the log is UNIQUE per (cheque, from state)) Evidence to close: design, AUTH
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- Remaining evidence categories: evidence.

## Q-CASH-006 Outgoing cheques: returned and stop-payment states (Q-CHQ-3)
- Original status: PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: PROPOSED: add Returned (bank refused, liability restored) and Stopped (reversal before presentation), each audited with reason.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: M-3.19 · Responsible: PO + Spec. Binding conditions: outgoing Returned, a distinct Stopped state and re-presentation (Returned to Portfolio) each need a forward-fix migration changing the rule function, the transition-log CHECK and the forward-only consistency trigger (AUTH); a stop before presentation could map onto the existing outgoing 0 to 5 (Cancelled) without a migration, if the owner and the specialist accept those semantics; accounting effect derived from prior recognized state; no automatic extinguishment of debt; stop-payment legality PROF Evidence to close: design, AUTH
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- Remaining evidence categories: evidence.

## Q-CASH-007 Cheque permission codes and policy maker-checker (Q-CHQ-4, Q-CHQ-5)
- Original status: PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: PROPOSED: `company.cheques.view|register|transition` (branch scope) and `company.chequepolicy.configure|approve` (privileged); policy versions maker-checker like the other mappings.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: M-3.19 · Responsible: PO + Lead. Binding conditions: permission codes = AUTH/catalog change (protected); policy maker-checker; presets Q-ADM-001 Evidence to close: catalog PR, authorization
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- Remaining evidence categories: exact authorization, activation/release.

## Q-CASH-008 Cheque endorsement (مظهّر)
- Original status: OPEN · **Class:** LEGAL-REG-RESEARCH · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: OPEN: research Syrian Commercial Law cheque endorsement articles (RP-04); refusal stays.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: implementation · Needed at: M-3.19 · Responsible: Spec + PO. Binding conditions: refusal stays; never assume endorsement extinguishes liability; Spec verification of current law, recourse, contingent liability Evidence to close: specialist ruling
- **Final resolution (PO 2026-12-14/15, D-637):** Cheque endorsement retained in the approved functional scope; only supported safe foundations (data, state, audit) are implemented; no unsupported posting and no activation. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- Remaining evidence categories: evidence, activation/release.

## Q-CASH-009 Cheque intermediate accounts and entries per state
- Original status: APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: APPROVED: per-company policy validated against the chart; the default set reuses the chart-template cheque accounts.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: M-3.19 · Responsible: Lead. Binding conditions: n/a Evidence to close: n/a
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-CASH-010 Bank reconciliation closing rule (N-320-3)
- Original status: PROPOSED · **Class:** ACCT-RESEARCH · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-2 [WS-OPS]
- Canonical answer: PROPOSED: A (standard reconciliation; C contradicts zero tolerance).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: M-3.20 · Responsible: Lead + Spec. Binding conditions: zero unexplained difference; outstanding items independently reviewed; no auto posting/write-off; Spec confirms Evidence to close: design, tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- Remaining evidence categories: evidence.

## Q-CASH-011 Statement source store for imported bank files (N-320-4) and MT940/CAMT raw records (N-320-2)
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-OPS]
- Canonical answer: PROPOSED: A; MT940/CAMT parsers keep the raw record text (no fabricated evidence) when those adapters are built later.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: M-3.20 · Responsible: Lead. Binding conditions: retain hash + original bytes; encrypted storage per D-221 Evidence to close: tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-CASH-012 Correction of a reviewed reconciliation (V-37)
- Original status: PROPOSED · **Class:** TECH · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-OPS]
- Canonical answer: PROPOSED: A, separately designed and reviewed, plus any migration authorization; scenario disabled until then.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: activation · Needed at: M-3.20 · Responsible: Lead (Opus). Binding conditions: own design + migration AUTH; scenario disabled until then Evidence to close: design
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later activation gate stays tracked separately.
- Remaining evidence categories: activation/release.

## Q-CASH-013 Bank charges and new FX differences found during reconciliation
- Original status: PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-OPS]
- Canonical answer: PROPOSED: A (voucher approval path and cash rules apply; the match then links the approved voucher).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: M-3.20 · Responsible: Lead. Binding conditions: SPLIT: (a) bank charges: ACCEPTED-RECOMMENDED, voucher approval path; (b) FX differences: OPEN, pending 3.18 (Q-FX); the FX-difference half of SRS 11 bullet 4 (`SRS.md:102`) is unresolved Evidence to close: design
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- Remaining evidence categories: evidence.

## Q-CASH-014 Reconciliation activation (0074) and LW-M12 reconciliation permissions
- Original status: PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-OPS] · **DP:** DP-02
- Canonical answer: PROPOSED: dedicated presets (DP-02 A), review/acknowledge privileged; activation only after V-57 is fixed.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R2`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: M-3.20 · Responsible: PO + Lead. Binding conditions: dedicated presets, review/acknowledge privileged; activation only after V-57 fixed; 0074 activation by owner instruction Evidence to close: V-57 fix, activation instruction
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- Remaining evidence categories: exact authorization, activation/release.

## Q-FX-001 Clearing of FX rounding residuals (Q-FX-1)
- Original status: APPROVED · **Class:** ACCT-RESEARCH · **PO approval:** N · **Blocks:** activation · **Batch:** BATCH-1 [WS-FX]
- Canonical answer: APPROVED (direction). Open owner acts: exact authorization of the year-end guard replacement (Q-FX-011); tax effect PENDING-EVIDENCE.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: activation · Needed at: ACT · Responsible: Cloud (implementation). Binding conditions: Original implementation/authorization conditions in the entry stay binding Evidence to close: n/a for the decision; implementation evidence per entry
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-FX-002 Exchange-rate sources and rate types (Q-FX-2)
- Original status: APPROVED · **Class:** LEGAL-REG-RESEARCH · **PO approval:** N · **Blocks:** validation · **Batch:** BATCH-1 [WS-FX]
- Canonical answer: APPROVED (configurable rate types); the legally required source for Syrian entities remains PENDING-EVIDENCE (RP-06).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: validation · Needed at: REL (rate source evidence) · Responsible: Cloud (implementation). Binding conditions: Original implementation/authorization conditions in the entry stay binding Evidence to close: n/a for the decision; implementation evidence per entry
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-FX-003 Hyperinflation (IAS 29) and the Syrian pound
- Original status: OPEN · **Class:** PROFESSIONAL-VALIDATION/EXTERNAL-EVIDENCE · **PO approval:** Y · **Blocks:** release · **Batch:** BATCH-1 [WS-FX]
- Canonical answer: OPEN: research and specialist view (RP-07); interim: unsupported, fail closed, disclosed.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: release · Needed at: REL · Responsible: Specialist (RP-07), Owner (scope), Cloud (assessment note). Binding conditions: Release-1 applicability assessment mandatory; unsupported status disclosed and fail closed; NO IFRS-compliant-statement claim for affected entities; specialist decides applicability and index source; owner decides full restatement scope vs market restriction Evidence to close: Specialist applicability determination + owner scope decision
- **Final resolution (PO 2026-12-14/15, D-637):** Approved D2 policy preserved (Release 1 continues with the documented IAS 29 limitations); no hyperinflation restatement is implemented or claimed. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- Remaining evidence categories: evidence, activation/release.

## Q-FX-004 Remeasurement basis: reversal on the next day versus cumulative delta
- Original status: PROPOSED · **Class:** ACCT-RESEARCH · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-FX]
- Canonical answer: PROPOSED: A (realized differences at settlement use the tracked carrying value, matching the F4 worked example of docs/PHASE-3.18.md); B doubles entries and complicates settlement.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: ACT · Responsible: Cloud, Owner (if SQL). Binding conditions: Exact authorization of any migration; independent accounting review Evidence to close: Review record
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- Remaining evidence categories: evidence.

## Q-FX-005 Monetary versus non-monetary classification source
- Original status: PROPOSED · **Class:** ACCT-RESEARCH · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-FX]
- Canonical answer: PROPOSED: A.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: IMPL · Responsible: Cloud. Binding conditions: Classification source reviewed independently before activation Evidence to close: Review record
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- Remaining evidence categories: evidence.

## Q-FX-006 Lack of exchangeability and multiple official rates
- Original status: OPEN · **Class:** ACCT-RESEARCH · **PO approval:** Y · **Blocks:** validation · **Batch:** BATCH-1 [WS-FX]
- Canonical answer: OPEN: the configurable rate type and evidence fields of Q-FX-002 hold the user's choice; the estimation rule is a specialist question (RP-06).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: validation · Needed at: REL · Responsible: Specialist (RP-06), Owner. Binding conditions: Configurable documented rate type + exchangeability assessment; estimated spot rate only where IAS 21 requires and approved; no invented/automatic rate; fail closed on insufficient evidence Evidence to close: Specialist estimation rule + legal rate-source evidence
- **Final resolution (PO 2026-12-14/15, D-637):** Documented, effective-dated, approved exchange-rate sources; where exchangeability is lacking the operation fails closed until a methodology is verified. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- Remaining evidence categories: evidence, activation/release.
- Supplement execution proposal: Keep approved source, effective dates, purpose, rate type and documented exchangeability assessment; estimated rates not silently accepted as closing rates. Unsupported exchangeability methodology fails closed.

## Q-FX-007 Realized differences on partial settlements
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-FX]
- Canonical answer: PROPOSED: as the plan (proportional release half away from zero, exact final residual, residual at an unchanged rate is a rounding residual per Q-FX-001).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: IMPL · Responsible: Cloud (lead, D-048). Binding conditions: Lead confirms compatibility with current code before implementation Evidence to close: Tests and review record at implementation
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-FX-008 Mixed-currency aggregation and presentation currency (3.24)
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** both [WS-FX]
- Canonical answer: PROPOSED: A as F13 states.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: IMPL · Responsible: Cloud (lead, D-048). Binding conditions: Lead confirms compatibility with current code before implementation Evidence to close: Tests and review record at implementation
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-FX-009 Manual rate override and rate validation
- Original status: APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-FX]
- Canonical answer: APPROVED: with permission, reason and audit; central validator live.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: per entry · Responsible: Cloud (implementation). Binding conditions: Original implementation/authorization conditions in the entry stay binding Evidence to close: n/a for the decision; implementation evidence per entry
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-FX-010 Base currency change after data exists
- Original status: APPROVED · **Class:** TECH · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-FX]
- Canonical answer: APPROVED: refused.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: per entry · Responsible: Cloud (implementation). Binding conditions: Original implementation/authorization conditions in the entry stay binding Evidence to close: n/a for the decision; implementation evidence per entry
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-FX-011 Replacement of the year-end foreign-balance guard (3.18 f)
- Original status: PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-FX]
- Canonical answer: PROPOSED: authorize after Opus review and database-safety review of the exact diff.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: ACT · Responsible: Owner, Cloud. Binding conditions: Exact-diff authorization after Opus accounting and database-safety review; none granted Evidence to close: Owner exact-hash instruction
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- Remaining evidence categories: exact authorization, activation/release.

## Q-TAX-001 Syrian indirect-tax regime applicable to sales and purchases (R-04)
- Original status: OPEN · **Class:** LEGAL-REG-RESEARCH · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: OPEN: research R-04 (RP-02). Note: the engine is rule-configurable (SRS 6.1); HASM must not ship invented rates (V-44).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: activation · Needed at: ACT · Responsible: Owner (obtain texts), Specialist. Binding conditions: Tax activation blocked until operative instruments verified; no default rates; no invented citation Evidence to close: Operative instruments (rates, tax point, base, exemptions, e-invoicing applicability, effective dates) + specialist view
- **Final resolution (PO 2026-12-14/15, D-637):** Configurable, effective-dated tax rules; no statutory rate or legal claim is invented or shipped as fact. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- Remaining evidence categories: evidence, activation/release.

## Q-TAX-002 Tax rounding rule (per line or per document, increment)
- Original status: OPEN · **Class:** LEGAL-REG-RESEARCH · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: OPEN: keep configurable modes with no claimed legal default; research R-04.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: activation · Needed at: ACT · Responsible: Owner, Specialist. Binding conditions: Configurable, effective-dated, sealed per transaction; no claimed legal default Evidence to close: Operative rule + exact tests
- **Final resolution (PO 2026-12-14/15, D-637):** Deterministic configurable rounding under the approved tax policy (per line or per document, configurable increment); statutory confirmation where required. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- Remaining evidence categories: evidence, activation/release.

## Q-TAX-003 Tax-inclusive prices: back-calculation and discount interaction
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: PROPOSED: A (the customer-facing gross never changes); keep the early refusal for unrepresentable cases.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: IMPL · Responsible: Cloud (lead, D-048). Binding conditions: Lead confirms compatibility with current code before implementation Evidence to close: Tests and review record at implementation
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-TAX-004 Withholding tax on payments
- Original status: PROPOSED · **Class:** LEGAL-REG-RESEARCH · **PO approval:** Y · **Blocks:** none · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: PROPOSED: out of Release 1 (localization module later); research R-05 to know what is excluded.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: none · Needed at: REL · Responsible: Owner (scope statement), Specialist. Binding conditions: Explicit scope limitation only; do not imply absence of withholding; no incorrect postings; confirm obligations before market release Evidence to close: Research R-05 result or documented exclusion in release notes
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the none gate (table E) is outstanding.
- Remaining evidence categories: evidence.

## Q-TAX-005 Explicit tax categories and the CHECK replacement of company 0022
- Original status: PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: PROPOSED: authorize after review.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: IMPL · Responsible: Owner, Cloud. Binding conditions: Exact-hash authorization after review; none given Evidence to close: Owner exact-hash instruction
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- Remaining evidence categories: exact authorization.

## Q-TAX-006 Separate tax migration and second guard replacement for S4d-7
- Original status: PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: PROPOSED: authorize after 5k (Q-CDF-006) and after the tax evidence of Q-TAX-001.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: ACT · Responsible: Owner, Cloud. Binding conditions: Authorize only after 5k (Q-CDF-006) and Q-TAX-001 evidence Evidence to close: Owner exact-hash instruction
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- Remaining evidence categories: exact authorization, activation/release.

## Q-TAX-007 Tax report: statutory or analytical
- Original status: APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-RPT]
- Canonical answer: APPROVED.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: per entry · Responsible: Cloud (implementation). Binding conditions: Original implementation/authorization conditions in the entry stay binding Evidence to close: n/a for the decision; implementation evidence per entry
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-TAX-008 Missing tax rule, snapshot immutability and e-invoicing
- Original status: APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: APPROVED: refuse; immutable snapshot; e-invoicing excluded.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: per entry · Responsible: Cloud (implementation). Binding conditions: Original implementation/authorization conditions in the entry stay binding Evidence to close: n/a for the decision; implementation evidence per entry
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-RPT-001 Mandatory Release 1 report list
- Original status: APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** both [WS-RPT]
- Canonical answer: APPROVED: the twelve requirement groups of REPORTING-REQUIREMENTS plus the SRS 13.1 families (tax, banks, cheques, branches, cost centres). Traceability refresh (audit B-43) is TECH.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: per entry · Responsible: Cloud (implementation). Binding conditions: Original implementation/authorization conditions in the entry stay binding Evidence to close: n/a for the decision; implementation evidence per entry
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-RPT-002 Net-profit report with expense allocation
- Original status: PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** none · **Batch:** BATCH-1 [WS-RPT]
- Canonical answer: PROPOSED: not in Release 1; report 7 shows gross profitability only; the P&L by cost centre covers net results where costs are posted to cost centres.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: none · Needed at: IMPL · Responsible: Owner (confirmation) + Cloud. Binding conditions: Lead confirms compatibility with current code before implementation Evidence to close: Tests and review record at implementation
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later none gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-RPT-003 LW-M14 export and view permission codes
- Original status: PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-RPT] · **DP:** DP-01
- Canonical answer: PROPOSED: dedicated codes in no existing preset, `stocktracking.export` privileged, per-family print codes not created now; placed in the operational presets of Q-ADM-001.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: ACT · Responsible: Cloud (codes), Owner (preset grant). Binding conditions: Codes: lead (D-048), catalogue-only, privileged (stocktracking.export), in no existing preset; preset placement: D-254 exact-hash authorization (owner) Evidence to close: Owner exact-hash authorization of the preset placement only
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- Remaining evidence categories: exact authorization, activation/release.

## Q-RPT-004 LW-M12 presets (print templates, reconciliation, recurring)
- Original status: PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-RPT] · **DP:** DP-02
- Canonical answer: PROPOSED: A; recurring, publish/retire and reconciliation review privileged; the preset migration is its own exact-hash request.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: ACT · Responsible: Cloud, Owner. Binding conditions: Preset migration is its own exact-hash request Evidence to close: Owner exact-hash instruction
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- Remaining evidence categories: exact authorization, activation/release.

## Q-RPT-005 Report designer permission codes
- Original status: PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-RPT] · **DP:** DP-03
- Canonical answer: PROPOSED: as requested; running also requires the base report's own permission (enforced by producers).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: ACT · Responsible: Cloud (codes), Owner (preset grant). Binding conditions: Codes: lead (D-048), catalogue-only, privileged, in no preset; preset placement: D-254 exact-hash authorization (owner); running a designed report also needs the base report permission Evidence to close: Owner exact-hash authorization of the preset placement only
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- Remaining evidence categories: exact authorization, activation/release.

## Q-RPT-006 Report designer persistence migration
- Original status: PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-RPT] · **DP:** DP-17
- Canonical answer: PROPOSED: if classified Class A, it proceeds with independent review under ODP-01 without an individual hash; if any permission or audit function is touched it is Class B and needs the hash. Lead classifies.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: IMPL · Responsible: Cloud (lead). Binding conditions: Lead classifies A/B; any permission/audit function touched = Class B needs the hash Evidence to close: Classification record
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- Remaining evidence categories: exact authorization.

## Q-RPT-007 Minimum scope of the "advanced visual report designer"
- Original status: PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** both [WS-UI]
- Canonical answer: PROPOSED: A for Release 1.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: IMPL · Responsible: Owner (confirmation) + Cloud. Binding conditions: Lead confirms compatibility with current code before implementation Evidence to close: Tests and review record at implementation
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-RPT-008 Large report reads and export admission
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** activation · **Batch:** BATCH-1 [WS-RPT]
- Canonical answer: PROPOSED: SQL paging of the verified result with the export admission gate for exports.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: activation · Needed at: IMPL · Responsible: Cloud (lead, D-048). Binding conditions: Lead confirms compatibility with current code before implementation Evidence to close: Tests and review record at implementation
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later activation gate stays tracked separately.
- Remaining evidence categories: activation/release.

## Q-RPT-009 Aggregation cap and unavailable company databases
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-FX]
- Canonical answer: PROPOSED: cap after filter; partial results never silently, explicit per-company "unavailable" marker or 503.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: none · Needed at: IMPL · Responsible: Cloud (lead, D-048). Binding conditions: Lead confirms compatibility with current code before implementation Evidence to close: Tests and review record at implementation
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later none gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-RPT-010 Numerals and language of exported files
- Original status: APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-UI]
- Canonical answer: APPROVED per docs/NUMBER-FORMATTING-POLICY.md; print engine to be checked against it (TECH).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: per entry · Responsible: Cloud (implementation). Binding conditions: Original implementation/authorization conditions in the entry stay binding Evidence to close: n/a for the decision; implementation evidence per entry
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-PRT-001 Which document types ship standard print templates in Release 1
- Original status: PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-RPT]
- Canonical answer: PROPOSED: A4 for quotation, sales order, sales invoice, delivery note, sales return, purchase order, goods receipt, supplier invoice, purchase return, receipt/payment voucher, cash transfer, stock documents, stocktake sheet, cheque, customer/supplier statement, journal entry; thermal 80 mm for sales invoice and receipt voucher; A5 for vouchers.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: IMPL · Responsible: Owner (confirmation) + Cloud. Binding conditions: Lead confirms compatibility with current code before implementation Evidence to close: Tests and review record at implementation
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-PRT-002 Printing of drafts and pro-forma documents
- Original status: PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-RPT]
- Canonical answer: PROPOSED: B for quotations and orders, A for invoices, vouchers and stock documents.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: IMPL · Responsible: Owner (confirmation) + Cloud. Binding conditions: Lead confirms compatibility with current code before implementation Evidence to close: Tests and review record at implementation
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-PRT-003 Reprints: copy marking and audit
- Original status: PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-RPT]
- Canonical answer: PROPOSED: first print "ORIGINAL", later prints "COPY n", each audited.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: IMPL · Responsible: Cloud. Binding conditions: Failed print must not consume an original; reprints from sealed data/template; audit each Evidence to close: Tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-PRT-004 Barcode symbologies and QR codes
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-RPT]
- Canonical answer: PROPOSED: Code 128 and EAN-13 in Release 1 (item labels and documents); QR only if a localization module requires it later.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: none · Needed at: IMPL · Responsible: Cloud (lead, D-048). Binding conditions: Lead confirms compatibility with current code before implementation Evidence to close: Tests and review record at implementation
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later none gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-PRT-005 Account labels on printed lines (N-326-10)
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** activation · **Batch:** BATCH-1 [WS-RPT]
- Canonical answer: PROPOSED: official documents print account and party names regardless of the printer's master-data permission when the printer may print the document (the document itself is authorized); internal reports keep the permission-aware rule. Security review decides.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: ACT · Responsible: Cloud security review (Opus). Binding conditions: Security review decides; no leak of cost/confidential fields or cross-branch/company data through templates; ACCEPTED only as direction pending that review Evidence to close: Security review record on exact head
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- Remaining evidence categories: evidence, activation/release.

## Q-PRT-006 Thermal paper widths and Arabic rendering in PDF
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-1 [WS-RPT]
- Canonical answer: PROPOSED: 80 mm and 58 mm; bundle one Arabic/Latin font family with complete punctuation; visual check in both locales.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: IMPL · Responsible: Cloud (lead, D-048). Binding conditions: Lead confirms compatibility with current code before implementation Evidence to close: Tests and review record at implementation
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-PRT-007 Legally required invoice particulars
- Original status: OPEN · **Class:** LEGAL-REG-RESEARCH · **PO approval:** N · **Blocks:** validation · **Batch:** BATCH-1 [WS-RPT]
- Canonical answer: OPEN: research R-04; templates editable by the company meanwhile.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: validation · Needed at: REL · Responsible: Owner (texts), Specialist. Binding conditions: Templates editable by company; baseline field set is not statutory certification Evidence to close: Operative particulars list + specialist view
- **Final resolution (PO 2026-12-14/15, D-637):** Configurable invoice templates that support legal particulars; mandatory Syrian particulars validated before any commercial release. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- Remaining evidence categories: evidence, activation/release.

## Q-PRT-008 Company logo and HASM logo on printouts
- Original status: PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-RPT]
- Canonical answer: PROPOSED: company logo as a company image asset (validated, size-limited); the HASM logo never altered and not printed on customer documents by default.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: none · Needed at: IMPL · Responsible: Cloud (lead, D-048). Binding conditions: Lead confirms compatibility with current code before implementation Evidence to close: Tests and review record at implementation
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later none gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-MIG-001 Control account named by an opening receivable line (M2b OQ-1)
- Original status: PROPOSED · **Class:** ACCT-RESEARCH · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-MIG] · **DP:** DP-04 (audit OD-3)
- Canonical answer: PROPOSED: C (strictest, fails closed; companies align the two settings before importing receivable opening lines).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: ACT · Responsible: Cloud. Binding conditions: Fail closed on mismatch; companies align settings before import Evidence to close: Tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- Remaining evidence categories: evidence, activation/release.

## Q-MIG-002 Preset of `company.migration.analyze` (M2b OQ-2)
- Original status: PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-MIG] · **DP:** DP-05
- Canonical answer: PROPOSED: (a).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: ACT · Responsible: Owner, Cloud. Binding conditions: Preset change via exact-hash route Evidence to close: Owner authorization
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- Remaining evidence categories: exact authorization, activation/release.

## Q-MIG-003 System migration 0049 (M2b permission seed) exact hash
- Original status: PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-MIG] · **DP:** DP-14
- Canonical answer: PROPOSED: generator first, then authorize the re-issued hash.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: ACT · Responsible: Owner, Cloud. Binding conditions: Generator first, then exact re-issued hash; none authorized Evidence to close: Owner exact-hash instruction
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- Remaining evidence categories: exact authorization, activation/release.

## Q-MIG-004 The twelve data-migration topics (ODP-22, P1-15)
- Original status: APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-MIG]
- Canonical answer: APPROVED: canonical XLSX/CSV first; one cutover at the first day of an open period; opening-only first; one GL control balance with traceable opening open items and migration inventory movements; preserve FC amounts and base carrying values; informational historical tax; preserve source references; opening imports do not consume Trial; separate duties (two- or four-person profile); retain encrypted originals; verified backup before applying; post-cutover corrections only through accounting documents. Professional validation still required (P1-15, V-13).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: per entry · Responsible: Cloud (implementation). Binding conditions: Original implementation/authorization conditions in the entry stay binding Evidence to close: n/a for the decision; implementation evidence per entry
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-MIG-005 Which legacy products need export profiles in Release 1
- Original status: PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** none · **Batch:** BATCH-1 [WS-MIG]
- Canonical answer: PROPOSED: canonical templates only in Release 1; the owner names any product for a later versioned profile.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: none · Needed at: IMPL · Responsible: Owner (confirmation) + Cloud. Binding conditions: Lead confirms compatibility with current code before implementation Evidence to close: Tests and review record at implementation
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later none gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-MIG-006 Opening inventory layers: one layer or dated legacy layers
- Original status: PROPOSED · **Class:** ACCT-RESEARCH · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-MIG]
- Canonical answer: PROPOSED: B with A as default; M6 costing review confirms.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: IMPL · Responsible: Cloud, Specialist (costing review). Binding conditions: B only with trustworthy dated layers, A only under an approved opening valuation policy; reject unsupported/negative/ambiguous tracking; exact quantity+value reconciliation; M6 costing review confirms Evidence to close: M6 costing review record
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- Remaining evidence categories: evidence.

## Q-MIG-007 Post-dated cheques at cutover
- Original status: PROPOSED · **Class:** ACCT-RESEARCH · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-MIG]
- Canonical answer: PROPOSED: A.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: IMPL · Responsible: Cloud. Binding conditions: Preserve exact cheque state at cutover; professional validation P1-15/V-13 Evidence to close: Review
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- Remaining evidence categories: evidence.

## Q-MIG-008 Open orders and other open documents at cutover
- Original status: PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** none · **Batch:** BATCH-1 [WS-MIG]
- Canonical answer: PROPOSED: re-entered by users in Release 1 (no financial effect; avoids a new import adapter).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: none · Needed at: IMPL · Responsible: Owner (confirmation) + Cloud. Binding conditions: Lead confirms compatibility with current code before implementation Evidence to close: Tests and review record at implementation
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later none gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-MIG-009 Exact SQL for financial-writing migration slices M4b to M11
- Original status: PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-MIG]
- Canonical answer: PROPOSED: present per slice after independent accounting review.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: IMPL · Responsible: Owner, Cloud. Binding conditions: Present exact SQL per slice after independent accounting review; none authorized Evidence to close: Owner exact-hash per slice
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- Remaining evidence categories: exact authorization.

## Q-MIG-010 Permission for the migration-template download
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-MIG]
- Canonical answer: PROPOSED: keep until M4, then replace with the migration view code.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R1`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: none · Needed at: IMPL · Responsible: Cloud (lead, D-048). Binding conditions: Lead confirms compatibility with current code before implementation Evidence to close: Tests and review record at implementation
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later none gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-ADM-001 Operational preset roles shipped with Release 1
- Original status: PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: PROPOSED: A; Cloud drafts the matrix (code by preset) as one owner sitting, then one preset migration per release batch.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: Sitting A (first) · Responsible: Owner (matrix approval); Cloud (draft, SQL). Binding conditions: Least-privilege matrix drafted by Cloud, SoD check before grants, no auto-grant to existing users, preset does not activate a feature (D-254); one preset migration needs exact-hash authorization Evidence to close: Owner-approved matrix + exact-hash migration authorization + SoD tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- Remaining evidence categories: evidence, activation/release.
- Supplement execution proposal: Proposal for matrix preparation: accountant prepares journals and reconciliation; cashier prepares cash documents; sales/purchase clerks prepare own documents; storekeeper handles inventory; separately scoped approvers approve; read-only auditor reads approved scope; privileged report designer and migration analyst use dedicated MFA roles. No implicit grants, no Company Administrator widening; exact code-by-role matrix and SoD tests required.

## Q-ADM-002 Cost and price visibility permissions
- Original status: PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: PROPOSED: A (server-side masking, never client-only).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: Sitting A · Responsible: Cloud (code matrix, lead D-048). Binding conditions: Server-side only; covers reads, search, export, print, reports, derived values; inference tests; codes are catalogue-only lead decisions (D-048, D-554/D-630/D-631 precedent), privileged, in no preset; preset grants go through Q-ADM-001 (D-254 exact-hash) Evidence to close: Approved code matrix; negative tests for leakage
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-ADM-003 Default approval policies for new companies
- Original status: PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: PROPOSED: A.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: Sitting A/B · Responsible: Owner; Cloud. Binding conditions: Mandatory D-212 voucher approval never bypassed incl. small companies; seeded matrix validated before activation; D-141 digit-in-document-type limit still owner-open; the seeded matrix is data delivered by a migration: exact-hash authorization before activation Evidence to close: Approved seed matrix; tests per document type
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- Remaining evidence categories: evidence, activation/release.
- Supplement execution proposal: Proposal for seed preparation: independent approval for financial posting, reversals, adjustments and valuation changes by default; preserve mandatory D-212 and all stronger controls. Explicit per-type company policy, no accidental empty plan for mandatory workflows, no self-approval. Exact matrix and migration approval required.

## Q-ADM-004 Chart-of-accounts templates
- Original status: APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-POST]
- Canonical answer: APPROVED. Later modules must check that the templates contain the accounts they need (advances, cheques, rounding, bad debt) (TECH).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: none · Responsible: Lead (D-048). Binding conditions: Original implementation/authorization conditions stay Evidence to close: none (approved)
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-ADM-005 Audit event code ranges and migration number allocation
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-2 [WS-GOV]
- Canonical answer: PROPOSED: one range table in docs/INTEGRATION-STATUS.md maintained by the lead.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: before first new audit code · Responsible: Lead. Binding conditions: Lead-maintained table Evidence to close: Range table in INTEGRATION-STATUS.md
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-ADM-006 Support access and support-bundle recipient
- Original status: APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-PLAT]
- Canonical answer: APPROVED.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: none · Responsible: Lead (D-048). Binding conditions: Original implementation/authorization conditions stay Evidence to close: none (approved)
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-ADM-007 Support bundle reading the system database (TR-4.6-BUNDLE-AUDIT-APPROVAL)
- Original status: PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-PLAT] · **DP:** DP-02
- Canonical answer: PROPOSED: yes, read-only schema-level metadata only, redacted, audited.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: activation · Needed at: before activation · Responsible: Lead (D-048). Binding conditions: Lead confirms against code before implementation Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later activation gate stays tracked separately.
- Remaining evidence categories: activation/release.

## Q-ADM-008 Named security operator per customer installation
- Original status: PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** release · **Batch:** BATCH-2 [WS-PLAT]
- Canonical answer: PROPOSED: a mandatory step of the E6 wizard (and a CLI equivalent for Linux).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: release · Needed at: RC · Responsible: Lead (D-048). Binding conditions: Lead confirms against code before implementation Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later release gate stays tracked separately.
- Remaining evidence categories: activation/release.

## Q-ADM-009 Trial and module restrictions for "basic modules only"
- Original status: PROPOSED · **Class:** COMMERCIAL · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-2 [WS-LIC]
- Canonical answer: PROPOSED: Trial includes everything except the four listed exclusions plus bank reconciliation imports (bank-file feature) and recurring auto-submission; lots/serials, approvals and migration (opening-only) allowed.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: Sitting B/licence · Responsible: Lead (D-048). Binding conditions: Accepted register allow-list recorded (SRS 15 interpretation of "basic" noted); the four SRS exclusions stay (designers, multi-currency, cheques, aggregation); read/export never blocked after limit Evidence to close: Recorded decision + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-ADM-010 Allocation of system and company migration numbers for pending SQL
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-2 [WS-GOV]
- Canonical answer: PROPOSED: the DP section 5 order (0049 M2b, 0050 L4a, 0051 4.1 S5, 0052 backup R1; company 0076 Trial counter, 0077 S6, 0078 recurring, 0079 designer), recorded by the lead.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: before any hash is presented · Responsible: Lead (allocation), Owner (per-hash authorization). Binding conditions: Allocate from actual main at time of request; numbers never reused; renumbering voids a hash; exact bytes and authorization class per migration Evidence to close: Final allocation row in INTEGRATION-STATUS.md
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-ADM-011 Owner Windows/WSL validation run of the Local-environment tooling branches
- Original status: OPEN · **Class:** PROFESSIONAL-VALIDATION/EXTERNAL-EVIDENCE · **PO approval:** Y · **Blocks:** validation · **Batch:** BATCH-1 [WS-GOV]
- Canonical answer: OPEN: owner act; nothing proposed beyond A or B. Until answered the branches stay unmerged and no product task depends on them.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: validation · Needed at: none · Responsible: Owner. Binding conditions: No Windows/WSL run claimed; not a release blocker without demonstrated dependency Evidence to close: Owner choice A/B/C recorded
- **Final resolution (PO 2026-12-14/15, D-637):** Validate only tooling genuinely required by the current approved process; abandoned tooling is not a product dependency and is not validated. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- Remaining evidence categories: evidence, activation/release.

## Q-IDN-001 Session-revoke reason for MFA recovery (4.1 S5)
- Original status: PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-2 [WS-SEC] · **DP:** DP-12 (audit OD-16)
- Canonical answer: PROPOSED: A, after independent review of the real generated draft; guard change with V-14 L-1/L-2 hardening (C-5) in the same protected diff.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: before slice starts · Responsible: Owner. Binding conditions: Answer A, after independent review of the real generated draft; guard change with V-14 L-1/L-2 hardening (C-5) in the same protected diff; exact-hash owner authorization; no authorization asserted Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- Remaining evidence categories: exact authorization.

## Q-IDN-002 Least-privilege mechanism for security-notice mark-read (D-597)
- Original status: OPEN · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-2 [WS-SEC]
- Canonical answer: OPEN: Cloud drafts the mechanism; then exact authorization.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: activation · Needed at: before activation · Responsible: Owner. Binding conditions: Remains open; acceptance closes nothing Evidence to close: Recorded decision/answer + tests
- **Final resolution (PO 2026-12-14/15, D-637):** Narrowest authorized mechanism for user-bound read receipts; no broader table write is granted; exact protected/SQL artifacts are prepared if the mechanism needs them. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- Remaining evidence categories: exact authorization, activation/release.
- Supplement execution proposal: Proposal: user-bound idempotent mark-read operation; derive caller from trusted authenticated context, verify notice visibility and company/branch scope server-side, write only the caller's receipt. No arbitrary user ID or broad UPDATE/INSERT grant. Review exact runtime privilege boundary; negative identity/scope and concurrent-repeat tests. SQL and protected diffs separately authorized.

## Q-IDN-003 Active Directory / Kerberos sign-in
- Original status: APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-2 [WS-SEC]
- Canonical answer: APPROVED: deferred beyond Release 1. FINDING: the audit backlog items that include AD sign-in contradict D-080 (7) and should be corrected.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: none · Responsible: Lead. Binding conditions: Audit backlog entries listing AD sign-in to be corrected Evidence to close: Backlog correction
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-IDN-004 Password policy
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-2 [WS-SEC]
- Canonical answer: PROPOSED: keep length-based policy without forced periodic expiry (current guidance), add an optional company/installation minimum above the default; record as D-048.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: none · Needed at: none · Responsible: Lead (D-048). Binding conditions: Lead confirms against code before implementation Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later none gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-IDN-005 Emergency account, DR custodians and second-administrator bootstrap
- Original status: APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-2 [WS-SEC]
- Canonical answer: APPROVED; only exact SQL authorizations remain where a slice needs one.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: implementation · Needed at: before slice starts · Responsible: Lead (D-048). Binding conditions: Original implementation/authorization conditions stay Evidence to close: none (approved)
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-IDN-006 Session idle/absolute timeouts and concurrent-seat lease
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-2 [WS-LIC]
- Canonical answer: PROPOSED: heartbeat 60 s, lease 5 min, idle 30 min, absolute 12 h; all configurable, recorded as D-048 defaults and measured in 5.1.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: before slice starts · Responsible: Lead (D-048). Binding conditions: Lead confirms against code before implementation Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-SEC-001 Independent approver identity and workflow-file protection (V-10, V-11)
- Original status: OPEN · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** release · **Batch:** BATCH-2 [WS-GOV] · **DP:** DP-25
- Canonical answer: OPEN: Cloud prepares the V-50 proposal; owner decides once before RC.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: release · Needed at: before RC · Responsible: Owner; Cloud prepares V-50. Binding conditions: No independence asserted until mechanism verified; protected-file rules unchanged Evidence to close: Owner decision + verified identity separation
- **Final resolution (PO 2026-12-14/15, D-637):** Independent approval and workflow-file protection are kept; a concrete compliant identity mechanism is prepared before release; gates are never bypassed. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- Remaining evidence categories: evidence, exact authorization, activation/release.
- Supplement execution proposal: Proposal: retain owner-only protected-change approval; arrange a genuinely separate human reviewer with independent credentials and verifiable approval before RC. Do not equate another agent with independent human identity. If the current repository/account constraints cannot enforce separation, report a release blocker; do not relax controls.

## Q-SEC-002 Consolidated protected diffs (C-1, C-3 SA-04/SA-05, C-5, C-6, stage-3 tests)
- Original status: PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-2 [WS-GOV] · **DP:** DP-20 (audit OD-11)
- Canonical answer: PROPOSED: one sitting with every exact diff and hash.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: before activation · Responsible: Owner. Binding conditions: One sitting with every exact diff and hash (D-588, D-590, D-592, D-593 in principle; V-38); the DF-03 pin was already authorized and merged in #808 and is not asked again; exact-hash authorization per artifact; no authorization asserted Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- Remaining evidence categories: exact authorization, activation/release.

## Q-SEC-003 Legal retention basis for records, attachments and audit (D-600)
- Original status: OPEN · **Class:** LEGAL-REG-RESEARCH · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-1 [WS-SEC]
- Canonical answer: OPEN: research R-06 and Commercial Law book-retention articles (RP-08); indefinite preservation is safe meanwhile.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: none · Needed at: before any retention/purge feature · Responsible: Owner/legal adviser (RP-08). Binding conditions: No automatic purge; no legal citation used as a requirement until verified; legal review Evidence to close: Verified legal text + legal review
- **Final resolution (PO 2026-12-14/15, D-637):** Configurable retention and legal hold; no destructive expiry without an approved legal basis. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- Remaining evidence categories: evidence, activation/release.

## Q-SEC-004 Audit retention and deletion
- Original status: APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-2 [WS-SEC]
- Canonical answer: APPROVED: no deletion.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: none · Responsible: Lead (D-048). Binding conditions: Original implementation/authorization conditions stay Evidence to close: none (approved)
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-SEC-005 Server TLS certificate for LAN installations
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-2 [WS-PLAT]
- Canonical answer: PROPOSED: A (works offline), with renewal reminders through the operations alerts.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: before slice starts · Responsible: Lead (D-048); owner (D-279 (4) confirmation, R3-7). Binding conditions: Option A supersedes the D-279 (4) proposal only once recorded in docs/DECISIONS.md with the CRL/revocation handling; lead confirms against code before implementation Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-SEC-006 TLS between backend and PostgreSQL on a single machine
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-2 [WS-PLAT]
- Canonical answer: PROPOSED: always (one rule, no exception path to review).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: before slice starts · Responsible: Lead (D-048). Binding conditions: Lead confirms against code before implementation Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-SEC-007 Installation key custody (E5): attachment KEK, audit keys, TOTP ring, licence installation key
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-2 [WS-PLAT]
- Canonical answer: PROPOSED: Windows DPAPI-machine wrapped key files under the protected secrets directory (TPM-backed where available), Linux root-owned 0600 files, both exported only encrypted to the offline recovery key; Opus security review.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: before slice starts · Responsible: Lead (D-048). Binding conditions: Lead confirms against code before implementation Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-SEC-008 Malware scanner integration
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** activation · **Batch:** BATCH-2 [WS-SEC]
- Canonical answer: PROPOSED: Defender command-line scan on Windows, ClamAV daemon on Linux, both behind the existing scanner port; unavailable scanner keeps the approved policy.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: before 0072 activation · Responsible: Owner (scope), Cloud. Binding conditions: Accepted part: customer-operated scanner behind the existing scanner port, D-627 behaviour unchanged (scan off = served as not scanned, never labelled clean; scan on + scanner failure never clean; infected stays blocked). The Defender adapter part of the accepted line is NOT accepted: D-627 ("develops no other AV provider") governs; it is reported to the owner once, only if the owner wants a scope change (R3-2) Evidence to close: Owner decision on Defender adapter; V-54/V-55/V-58 closed
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- Remaining evidence categories: evidence, activation/release.
- Supplement execution proposal: D5/D-634 customer-managed antivirus direction: adapter contract and documented fail-closed policy; no bundled AV or unverified scan success. Defender integration decision only if needed; no protected grant without exact review.

## Q-SEC-009 Activation of attachment quotas and scanning (0072)
- Original status: PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-1 [WS-SEC]
- Canonical answer: PROPOSED: activate once the open Lows are fixed and evidenced.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: before attachment activation · Responsible: Owner (activation), Cloud. Binding conditions: V-35/V-54/V-55 closed, scanner policy verified, exact-head authorization; no activation by acceptance Evidence to close: Closed V-items + exact-head review + authorization
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- Remaining evidence categories: exact authorization, activation/release.

## Q-LIC-001 D-569 activation blocker: remediation and independent exact-head re-review
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** activation · **Batch:** BATCH-2 [WS-LIC]
- Canonical answer: PROPOSED: Opus re-review after B3 SQL drafts exist, with review records folded onto main (B2).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: activation · Needed at: before any licence activation · Responsible: Cloud (remediation), independent reviewer. Binding conditions: STAYS A BLOCKER: all High and Medium fixed, independent exact-head re-review of integrated licensing code, Opus; acceptance does not lift it Evidence to close: Re-review record bound to exact head
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later activation gate stays tracked separately.
- Remaining evidence categories: activation/release.

## Q-LIC-002 Hosting of the central licensing service and key custody
- Original status: PROPOSED · **Class:** COMMERCIAL · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-2 [WS-LIC] · **DP:** DP-21 (audit OD-7)
- Canonical answer: PROPOSED: adopt the section 8 recommendation; key generation in Key Vault (non-exportable), issuance by HASM support only.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: before hosting · Responsible: Owner. Binding conditions: Design direction only (accepted review line): no provisioning, spend or key generation (D-569); owner custodian; owner authorizes any spend, hosting provider, cost and region before provisioning Evidence to close: Owner provider/cost/region decision
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- Remaining evidence categories: evidence, activation/release.

## Q-LIC-003 Licensing migrations (L4a status token, Trial counter, L4b selection tables, service schema)
- Original status: PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-2 [WS-LIC] · **DP:** DP-13 (audit OD-17)
- Canonical answer: PROPOSED: agree the sequence now; widen the serial to 64-bit in the same request.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: before activation · Responsible: Owner. Binding conditions: Agree the sequence now; widen the serial to 64-bit in the SAME request (D-569 (3)); exact-hash authorization; D-569 activation blocker unchanged; no authorization asserted Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- Remaining evidence categories: exact authorization, activation/release.

## Q-LIC-004 Licensing service tests in hosted CI
- Original status: PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-2 [WS-GOV] · **DP:** DP-19
- Canonical answer: PROPOSED: authorize in sequence; hashes computed by the lead on the exact head.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: before activation · Responsible: Owner. Binding conditions: Authorize in sequence; hashes computed by the lead on the exact head (D-591 C-4 approved in principle); exact-hash authorization; no authorization asserted Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- Remaining evidence categories: exact authorization, activation/release.

## Q-LIC-005 Over-limit selection before any company is chosen; scope of writes (B8, W-2 to W-4)
- Original status: PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-2 [WS-LIC] · **DP:** DP-10
- Canonical answer: PROPOSED: fail closed until a selection exists, with a guided selection screen; re-selection allowed once per 30 days with audit (prevents rotating writable companies); W-2 company-scoped; W-3 system-level users counted against seats, company memberships against selection; W-4 restore of own backup allowed (D-595 "backupable", no hostage data).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: before L4a wiring · Responsible: Lead (D-048). Binding conditions: No deletion/hostage data; read/report/export/backup kept Evidence to close: Recorded rule + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-LIC-006 Price values and upgrade pricing
- Original status: OPEN · **Class:** COMMERCIAL · **PO approval:** Y · **Blocks:** release · **Batch:** BATCH-2 [WS-LIC]
- Canonical answer: OPEN.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: release · Needed at: before sales · Responsible: Owner. Binding conditions: No invented prices/currency; test fixtures marked Evidence to close: Owner price/upgrade decision
- **Final resolution (PO 2026-12-14/15, D-637):** Commercial prices are configurable and outside hard-coded logic; actual pricing is a release/business decision, not an implementation blocker. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- Remaining evidence categories: activation/release.

## Q-LIC-007 Trial counting along a commercial chain and opening-data criteria
- Original status: PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-1 [WS-LIC]
- Canonical answer: PROPOSED: A for documents with their own financial or stock effect, but the reconciliation of an invoice against an already-counted delivery (no new revenue, separate mode) does not count again; opening data = imports through the 3.27 opening workflow with the opening flag before the first ordinary posting.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: Sitting B · Responsible: Lead (D-048); Cloud. Binding conditions: Exact rule documented before activation; retry/reversal/partial tests Evidence to close: Documented rule + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-LIC-008 Licence plan defaults, grace periods, transfers and record retention
- Original status: APPROVED · **Class:** COMMERCIAL · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-2 [WS-LIC]
- Canonical answer: APPROVED: one installation per entitlement, 12 months initial maintenance as catalogue default; subscription 30/60/30/30 days; 2 free transfers per 12 months then manual review; CLS retention per reviewed legal evidence (open, Q-SEC-003).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: none · Responsible: Lead (D-048). Binding conditions: Original implementation/authorization conditions stay Evidence to close: none (approved)
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-LIC-009 Numeric Trial attachment quota
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-2 [WS-LIC]
- Canonical answer: PROPOSED: 500 MB per Trial installation, configurable in the licence policy; documented and tested.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: before slice starts · Responsible: Lead (D-048). Binding conditions: Lead confirms against code before implementation Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-LIC-010 Edition identifiers
- Original status: APPROVED · **Class:** COMMERCIAL · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-2 [WS-LIC]
- Canonical answer: APPROVED.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: none · Responsible: Lead (D-048). Binding conditions: Original implementation/authorization conditions stay Evidence to close: none (approved)
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-LIC-011 Two-person approvers of licence operations (L3a) as verified principals
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** activation · **Batch:** BATCH-2 [WS-LIC]
- Canonical answer: PROPOSED: bind to Entra-authenticated portal identities with distinct-person check.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: activation · Needed at: before activation · Responsible: Lead (D-048). Binding conditions: Lead confirms against code before implementation; presupposes the undecided hosting choice (Q-LIC-002) Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later activation gate stays tracked separately.
- Remaining evidence categories: activation/release.

## Q-BKP-001 Restore cutover persistence migration (R1)
- Original status: PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-2 [WS-PLAT] · **DP:** DP-16
- Canonical answer: PROPOSED: authorize exact bytes after generation and database-safety review.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: before slice starts · Responsible: Owner. Binding conditions: Authorize exact bytes only after generation and database-safety review (D-081, D-143..D-153, D-229); exact-head independent review; no authorization asserted Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- Remaining evidence categories: exact authorization.

## Q-BKP-002 Approval operations for destination retirement and attestation (R2)
- Original status: PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-2 [WS-PLAT] · **DP:** DP-16
- Canonical answer: PROPOSED: authorize after a number is allocated (if a data row is needed).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: before slice starts · Responsible: Owner. Binding conditions: Authorize only after a number is allocated, and only if a data row is needed (D-264, D-265, D-096); allocation from actual main (Q-ADM-010); exact-hash authorization Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- Remaining evidence categories: exact authorization.

## Q-BKP-003 Lost-tail events at cutover: accounting review (R3)
- Original status: PROPOSED · **Class:** ACCT-RESEARCH · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-2 [WS-PLAT]
- Canonical answer: PROPOSED: A (no silent loss of posted accounting events; SRS 19.3).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: before activation · Responsible: Owner. Binding conditions: Answer A: no silent loss of posted accounting events (SRS 19.3); ACCT-RESEARCH item: independent accounting review required, owner approval (Y) outstanding, professional validation outstanding; no authorization asserted Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining external evidence/verification is listed in table C of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- Remaining evidence categories: evidence, activation/release.

## Q-BKP-004 Activation instructions 4.3-ACT, CUTOVER-ACT and REL-ACC
- Original status: PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** activation · **Batch:** BATCH-2 [WS-PLAT] · **DP:** DP-25 (audit OD-12)
- Canonical answer: PROPOSED: defer to Beta preparation; deletion only with an approved retention policy per installation.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: activation · Needed at: Beta preparation · Responsible: Owner. Binding conditions: Deletion only with approved retention; legal evidence (Q-SEC-003) Evidence to close: Activation instruction with exact-head evidence
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the activation gate (table E) is outstanding.
- Remaining evidence categories: exact authorization, activation/release.

## Q-BKP-005 How scheduled backups are triggered
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-2 [WS-PLAT]
- Canonical answer: PROPOSED: installer registers a daily default schedule; status visible to administrators; changing the schedule through an admin command.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: before slice starts · Responsible: Lead (D-048). Binding conditions: Lead confirms against code before implementation Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-BKP-006 Offline recovery key generation and custody at installation
- Original status: PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-2 [WS-PLAT]
- Canonical answer: PROPOSED: mandatory wizard step with export to removable media and an acknowledgement recorded in audit.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: before slice starts · Responsible: Lead (D-048). Binding conditions: Lead confirms against code before implementation Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-BKP-007 RPO/RTO and retention defaults
- Original status: APPROVED · **Class:** TECH · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-2 [WS-PLAT]
- Canonical answer: APPROVED.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: none · Responsible: Lead (D-048). Binding conditions: Original implementation/authorization conditions stay Evidence to close: none (approved)
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-UPD-001 Update-signing key generation ceremony and custodian
- Original status: OPEN · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** release · **Batch:** BATCH-2 [WS-PLAT]
- Canonical answer: OPEN: owner names the custodian; Cloud provides the ceremony runbook.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: release · Needed at: before RC · Responsible: Owner. Binding conditions: No key generated or custody claimed Evidence to close: Named custodian + ceremony record
- **Final resolution (PO 2026-12-14/15, D-637):** Dedicated publisher signing key under owner-controlled offline custody; the procedure is prepared; no production key is generated or exposed by agents. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- Remaining evidence categories: evidence, exact authorization, activation/release.

## Q-UPD-002 Code-signing certificate for installers and the desktop app
- Original status: OPEN · **Class:** COMMERCIAL · **PO approval:** Y · **Blocks:** release · **Batch:** BATCH-2 [WS-PLAT] · **DP:** DP-21
- Canonical answer: OPEN (commercial); recommendation to consider a cloud HSM-backed signing service so no private key sits on a build machine.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: release · Needed at: before RC · Responsible: Owner. Binding conditions: No procurement; separate update and Authenticode keys Evidence to close: Provider selection + signing run
- **Final resolution (PO 2026-12-14/15, D-637):** Implement the supported Windows signing procedure; certificate procurement is a release-stage owner action. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- Remaining evidence categories: evidence, exact authorization, activation/release.
- Supplement execution proposal: Implement signing provider abstraction and verification using disposable test credentials; no procurement or real signing claim. Separate update and Authenticode key custody. Real certificate decision stays owner-only.

## Q-UPD-003 Distribution channel for update packages
- Original status: PROPOSED · **Class:** COMMERCIAL · **PO approval:** Y · **Blocks:** release · **Batch:** BATCH-2 [WS-PLAT]
- Canonical answer: PROPOSED: authenticated download area of the licensing portal, plus offline media through support.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: release · Needed at: RC · Responsible: Lead (D-048). Binding conditions: Lead confirms against code before implementation; portal download presupposes the undecided hosting choice (Q-LIC-002) Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later release gate stays tracked separately.
- Remaining evidence categories: activation/release.

## Q-UPD-004 Who applies updates; entitlement; rollback
- Original status: APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-2 [WS-PLAT]
- Canonical answer: APPROVED.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: none · Responsible: Lead (D-048). Binding conditions: Original implementation/authorization conditions stay Evidence to close: none (approved)
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-WIN-001 Installer exemption patch exact hash
- Original status: PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-2 [WS-PLAT] · **DP:** DP-18 (audit OD-5)
- Canonical answer: PROPOSED: authorize.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: before slice starts · Responsible: Owner. Binding conditions: Authorize as proposed; target-platform validation (pre-merge rule): real-Windows evidence bound to the exact head before merge; a platform not available is NOT VERIFIED, never validated; independent review Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- Remaining evidence categories: exact authorization.

## Q-WIN-002 Installer layout questions Q1-Q12: acceptance of the concrete S1b solutions
- Original status: PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-2 [WS-PLAT] · **DP:** DP-23
- Canonical answer: PROPOSED: accept, real-Windows verification still required. FINDING: DP-23 understates D-544.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: implementation · Needed at: before slice starts · Responsible: Owner. Binding conditions: Accept; real-Windows verification still required; D-544: Q4, Q6, Q9 and Q11 are NOT final until a concrete tested solution is presented; finding: DP-23 understates D-544 Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding.
- Remaining evidence categories: exact authorization.

## Q-WIN-003 Scope of the installation wizard (E6)
- Original status: PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-2 [WS-PLAT]
- Canonical answer: PROPOSED: all listed steps, with Trial as the default licence path and a resumable, audited setup journal.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: before slice starts · Responsible: Lead (D-048). Binding conditions: Lead confirms against code before implementation Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-WIN-004 Bundling PostgreSQL in the installer (E7)
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-2 [WS-PLAT]
- Canonical answer: PROPOSED: bundle the official PostgreSQL Windows binaries of one pinned major version (PostgreSQL License permits redistribution; licence review recorded), existing installations supported through E3.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: before slice starts · Responsible: Lead (D-048). Binding conditions: Lead confirms against code before implementation Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-WIN-005 Windows support matrix and validation environment
- Original status: PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** validation · **Batch:** BATCH-2 [WS-PLAT]
- Canonical answer: PROPOSED: Windows 11 and Server 2022 as tested targets, Windows 10 and Server 2019 best effort; owner VM for V-2 plus an instructed hosted Windows job for installer smoke tests.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: validation · Needed at: before installer validation · Responsible: Lead (D-048). Binding conditions: Each OS validated before any support claim; target-platform validation rule (D-626, pre-merge); native acceptance at RC1 (D-626) Evidence to close: Real-Windows runs per OS; matrix recorded
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later validation gate stays tracked separately.
- Remaining evidence categories: activation/release.

## Q-WIN-006 Service account and data preservation on uninstall
- Original status: APPROVED · **Class:** TECH · **PO approval:** N · **Blocks:** none · **Batch:** BATCH-2 [WS-PLAT]
- Canonical answer: APPROVED.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: none · Needed at: none · Responsible: Lead (D-048). Binding conditions: Original implementation/authorization conditions stay Evidence to close: none (approved)
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-LNX-001 Linux server in Release 1 scope
- Original status: PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-2 [WS-PLAT] · **DP:** DP-24 (audit OD-14)
- Canonical answer: PROPOSED: A, since the approved documents name Linux for the backend; scope kept minimal (Q-LNX-002).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: Sitting C/Batch-2 start · Responsible: Lead (D-048). Binding conditions: Accepted direction recorded: Linux backend + PostgreSQL minimal server (no Linux desktop); real-Linux validation (T-LNX-006) required before any support claim (pre-merge target validation, D-626) Evidence to close: Real-Linux run (T-LNX-006)
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-LNX-002 Linux distributions and packaging format
- Original status: PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-2 [WS-PLAT]
- Canonical answer: PROPOSED: self-contained tarball plus a systemd unit and setup command, tested on Ubuntu 24.04 LTS and one RHEL-compatible release.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: before T-LNX-001 · Responsible: Lead (D-048). Binding conditions: RHEL-compatible only after actual validation Evidence to close: Real-distro validation
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-LNX-003 Setup equivalence on Linux (no graphical wizard)
- Original status: PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-2 [WS-PLAT]
- Canonical answer: PROPOSED: CLI setup reusing `Hasm.Admin` commands, same mandatory steps as Q-WIN-003.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: before slice starts · Responsible: Lead (D-048). Binding conditions: Lead confirms against code before implementation Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-LNX-004 Key protection and licence installation binding on Linux
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-2 [WS-LIC]
- Canonical answer: PROPOSED: root-owned key file 0600 (TPM2 sealing if available), binding by installation key pair (not hardware fingerprint), transfers via support (D-035).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: before slice starts · Responsible: Lead (D-048). Binding conditions: Lead confirms against code before implementation Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-DSK-001 Offline drafts (4.7) and their migration
- Original status: APPROVED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-2 [WS-DSK]
- Canonical answer: APPROVED; the migration needs a later exact authorization.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: implementation · Needed at: before slice starts · Responsible: Lead (D-048). Binding conditions: Original implementation/authorization conditions stay Evidence to close: none (approved)
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-DSK-002 First-run backend address and the desktop CSP (E10)
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-2 [WS-DSK]
- Canonical answer: PROPOSED: A with B as the managed-deployment option; security review.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: before slice starts · Responsible: Lead (D-048). Binding conditions: Lead confirms against code before implementation Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-DSK-003 Printing from the desktop client
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** implementation · **Batch:** BATCH-2 [WS-DSK]
- Canonical answer: PROPOSED: PDF in Release 1 for every paper size; direct thermal printing as a later platform adapter.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: implementation · Needed at: before slice starts · Responsible: Lead (D-048). Binding conditions: Lead confirms against code before implementation Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later implementation gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-DSK-004 Native acceptance timing
- Original status: APPROVED · **Class:** PROFESSIONAL-VALIDATION/EXTERNAL-EVIDENCE · **PO approval:** N · **Blocks:** validation · **Batch:** BATCH-2 [WS-DSK]
- Canonical answer: APPROVED.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: validation · Needed at: RC1 validation · Responsible: Lead (D-048). Binding conditions: Original implementation/authorization conditions stay Evidence to close: none (approved)
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-UI-001 Human Arabic terminology and content sign-off (V-5, V-6)
- Original status: OPEN · **Class:** PROFESSIONAL-VALIDATION/EXTERNAL-EVIDENCE · **PO approval:** Y · **Blocks:** release · **Batch:** BATCH-2 [WS-UI]
- Canonical answer: OPEN: recommended to combine with the accounting specialist engagement; terms needing a decision include specific identification (V-15).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: release · Needed at: RC · Responsible: Owner. Binding conditions: No human sign-off claimed Evidence to close: Signed review
- **Final resolution (PO 2026-12-14/15, D-637):** Prepare complete Arabic content and terminology; qualified human review is mandatory before commercial release. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- Remaining evidence categories: evidence, activation/release.

## Q-UI-002 Authoritative Arabic IFRS terminology source (R-07)
- Original status: OPEN · **Class:** LEGAL-REG-RESEARCH · **PO approval:** N · **Blocks:** validation · **Batch:** BATCH-2 [WS-UI]
- Canonical answer: OPEN: owner or ChatGPT supplies R-07 (RP-09).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: validation · Needed at: before V-5/V-6 · Responsible: Owner/specialist. Binding conditions: Keep approved terminology until human-reviewed Arabic text recorded Evidence to close: Recorded Arabic standard text + review
- **Final resolution (PO 2026-12-14/15, D-637):** Authoritative Arabic accounting terminology where verified; one consistent glossary; no claim of an official translation without evidence. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- Remaining evidence categories: evidence, activation/release.

## Q-UI-003 German interface in Release 1
- Original status: PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** none · **Batch:** BATCH-2 [WS-UI]
- Canonical answer: PROPOSED: AR and EN only for Release 1; German stays prepared and unbundled.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: none · Needed at: none · Responsible: Lead (D-048). Binding conditions: Lead confirms against code before implementation Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later none gate stays tracked separately.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-UI-004 Codex repository access and activation (V-52)
- Original status: OPEN · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** implementation · **Batch:** BATCH-2 [WS-UI]
- Canonical answer: OPEN.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: implementation · Needed at: before slice starts · Responsible: Owner. Binding conditions: Remains open; acceptance closes nothing Evidence to close: Recorded decision/answer + tests
- **Final resolution (PO 2026-12-14/15, D-637):** Codex is optional and not a dependency of any slice. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-UI-005 Baseline of the cash-voucher reference (CV-REF) for UI fidelity closure
- Original status: OPEN · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** validation · **Batch:** BATCH-2 [WS-UI]
- Canonical answer: OPEN: owner choice between A and B; no proposal beyond the two options.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: validation · Needed at: RC1 validation · Responsible: Owner. Binding conditions: Remains open; acceptance closes nothing Evidence to close: Recorded decision/answer + tests
- **Final resolution (PO 2026-12-14/15, D-637):** Option B. Codex Revision 5 design system and the F-4 voucher pattern are the authoritative design baseline for cash receipt/payment vouchers; no standalone artwork per voucher screen; production screenshots independently compared with the shared baseline are accepted design-validation evidence (AR RTL/EN LTR, responsive, keyboard, scrollbars, calculator, geometry at 1920x1080, 1366x768, 960x600); real defects fixed; pixel-exact fidelity against nonexistent artwork is never claimed; Codex availability is not a blocker. Design-choice question CLOSED. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- Remaining evidence categories: evidence, activation/release.
- Supplement execution proposal: Use approved R5 shared design baseline and documented fallback, verify AR/EN screenshots at target sizes; no pixel-perfect claim without the reference asset and independent comparison.

## Q-QA-001 Reference environment and data for performance validation (5.1)
- Original status: PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** validation · **Batch:** BATCH-2 [WS-REL] · **DP:** DP-24
- Canonical answer: PROPOSED: a rented cloud VM matching the spec is acceptable for the reference run if the owner agrees; by RC.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: validation · Needed at: RC · Responsible: Owner. Binding conditions: Owner authorizes cost; no performance claim without run Evidence to close: Executed run report
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the validation gate (table E) is outstanding.
- Remaining evidence categories: exact authorization, activation/release.
- Supplement execution proposal: Prepare parameterized reproducible load scenarios, 50 concurrent sessions, representative synthetic data, correctness and latency/error/resource observations; record exact environment and actual counts. Owner environment selection and real run remain separate.

## Q-QA-002 Performance thresholds of the load harness (OD-PERF)
- Original status: APPROVED · **Class:** TECH · **PO approval:** N · **Blocks:** validation · **Batch:** BATCH-2 [WS-REL]
- Canonical answer: APPROVED: the SRS values; harness thresholds must equal them.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-APPROVED · Blocks: validation · Needed at: RC1 validation · Responsible: Lead (D-048). Binding conditions: Original implementation/authorization conditions stay Evidence to close: none (approved)
- Final resolution: retain previously approved answer; check later decisions.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-QA-003 Milestone definitions and the acceptance signatory
- Original status: PROPOSED · **Class:** OWNER-AUTHORIZATION · **PO approval:** Y · **Blocks:** release · **Batch:** BATCH-2 [WS-REL]
- Canonical answer: PROPOSED: confirm as written; the owner is the only signatory.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-CONDITIONAL · Blocks: release · Needed at: RC · Responsible: Owner. Binding conditions: Confirm as written: the owner is the only signatory of final acceptance (owner-reserved); no agent, reviewer or CI result substitutes for it Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; unsupported operations stay fail-closed. The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the release gate (table E) is outstanding.
- Remaining evidence categories: exact authorization, activation/release.

## Q-QA-004 Mapping of SRS scenarios 21.1-21.10 to automated tests
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** release · **Batch:** both [WS-REL]
- Canonical answer: PROPOSED: a traceability table in docs/RELEASE1-ACCEPTANCE.md maintained by Cloud.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: release · Needed at: RC · Responsible: Lead (D-048). Binding conditions: Lead confirms against code before implementation Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later release gate stays tracked separately.
- Remaining evidence categories: activation/release.

## Q-QA-005 User and administrator documentation
- Original status: PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** release · **Batch:** BATCH-2 [WS-REL]
- Canonical answer: PROPOSED: Arabic and English PDF guides plus the existing in-app assistance; human sign-off per Q-UI-001.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: release · Needed at: RC · Responsible: Lead (D-048). Binding conditions: Lead confirms against code before implementation Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later release gate stays tracked separately.
- Remaining evidence categories: activation/release.

## Q-QA-006 Beta customers and real data
- Original status: OPEN · **Class:** COMMERCIAL · **PO approval:** Y · **Blocks:** release · **Batch:** BATCH-2 [WS-REL]
- Canonical answer: OPEN.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: release · Needed at: Beta · Responsible: Owner. Binding conditions: No pilot contacted; production customer data not authorized Evidence to close: Owner decision
- **Final resolution (PO 2026-12-14/15, D-637):** Synthetic test data only; no Beta customer or real data is required. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- Remaining evidence categories: no separate row in residual tables C–E; verify current code/dependencies.

## Q-QA-007 Upgrade path from preview installations
- Original status: PROPOSED · **Class:** PRODUCT-BEHAVIOUR · **PO approval:** Y · **Blocks:** validation · **Batch:** BATCH-2 [WS-PLAT]
- Canonical answer: PROPOSED: previews are reinstalled; upgrade tests run from the first released version onward plus one rehearsal from the last preview.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: validation · Needed at: RC1 validation · Responsible: Lead (D-048). Binding conditions: Lead confirms against code before implementation Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later validation gate stays tracked separately.
- Remaining evidence categories: activation/release.

## Q-QA-008 Screen-reader evidence (V-3)
- Original status: OPEN · **Class:** PROFESSIONAL-VALIDATION/EXTERNAL-EVIDENCE · **PO approval:** Y · **Blocks:** release · **Batch:** BATCH-2 [WS-UI]
- Canonical answer: OPEN (owner arranges; Cloud provides the script of screens).
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** OPEN · Blocks: release · Needed at: RC · Responsible: Owner. Binding conditions: Remains open; acceptance closes nothing Evidence to close: Recorded decision/answer + tests
- **Final resolution (PO 2026-12-14/15, D-637):** Real Windows screen-reader validation (web and desktop) is part of the final acceptance plan. Outstanding evidence/authorization is tracked separately in `RESIDUAL-QUESTIONS-RESOLUTION.md` tables C-E; the implementation answer is not held back by it.
- Remaining evidence categories: evidence, activation/release.

## Q-QA-009 Security review closure for release (5.2)
- Original status: PROPOSED · **Class:** TECH · **PO approval:** N · **Blocks:** release · **Batch:** BATCH-2 [WS-SEC]
- Canonical answer: PROPOSED: on the RC head after SA-04/SA-05 and licensing re-review; Opus.
- **Reconciled (Cloud, 2026-12-14, `reconciliation/R3`; independent review recorded in `reconciliation/REVIEW-*.md`):** ACCEPTED-RECOMMENDED · Blocks: release · Needed at: RC · Responsible: Lead (D-048). Binding conditions: Lead confirms against code before implementation Evidence to close: Recorded decision/answer + tests
- **Final resolution (D-637, D-048):** the Answer above is the concrete implementation answer; routine technical/product direction, nothing reopened. The later release gate stays tracked separately.
- Remaining evidence categories: activation/release.
