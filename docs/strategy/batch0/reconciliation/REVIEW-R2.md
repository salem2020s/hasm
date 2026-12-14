# Independent adversarial review of R2 (INV, SAL, PUR, CDF, CASH)

Status: documentation only, 2026-12-14. Branch `docs/batch0-review2` from `origin/docs/batch0-recon2` head `72e9bc8c8`. Reviewer: separate agent (Claude Opus 5.5) with no part in writing R2; the author was a Sonnet agent. Reviewed file: `docs/strategy/batch0/reconciliation/R2-inv-sal-pur-cdf-cash.md` (R2). Checked against `QUESTION-REGISTER.md` (owner acceptance section and ChatGPT review lines), `docs/SRS.md`, `docs/DECISIONS.md` (`hasm-query` and direct line reads), `docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md`, `docs/OWNER-DECISION-PACKAGE-2026-12-09.md`, `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md`, migration 0071 and its logical dictionary, and the stock and costing code. This review is NOT an owner decision, authorization, activation or professional sign-off, and R2 was not edited.

Coverage: the cited decisions of 61 of the 70 rows (87%) were re-read. All 16 INV, 9 SAL and 13 PUR rows were checked, plus 14 of 18 CDF and 12 of 14 CASH rows. No external URL was fetched, so R2's IFRS paragraph statements were checked only against the standard text as I know it. They are labelled as such below.

## Verdict

**ACCEPT WITH CORRECTIONS.** There is no Critical finding. The High finding (H-1) and the Medium findings (M-1 to M-6) must be fixed before the lead puts R2 into the canonical register. The Low findings can be fixed at integration.

## Findings

### High

**H-1 Q-CDF-010, C2 and R-2: the disposition is wrong, and the owner question leaves out the option that complies with the SRS.**
- **Evidence:**
  - `docs/SRS.md:108` (SRS 12 bullet 2): drafts by default, plus an option for automatic approval or posting. That option depends on the operation type, permissions, separation of duties and the fiscal period.
  - `docs/SRS.md:173` (19.5): automated tasks never bypass approvals.
  - `docs/SRS.md:192` (21.7): a scheduled operation that fails the approval or separation-of-duties rules, or falls in a closed period, fails and keeps the reason. This acceptance case assumes automatic posting exists.
  - `docs/DECISIONS.md:31` (D-024, owner): "ترحيل آلي مشروط بموافقة وصلاحية وفترة" (automatic posting, conditional on approval, permission and period).
  - `docs/DECISIONS.md:201` (D-212): forbids bypassing approval, and only for vouchers and transfers.
- **Problem:** Option B (submit automatically, never approve automatically) narrows an approved SRS requirement and an approved owner decision. R2 reports this (C2, R-2), but still labels the row ACCEPTED-RECOMMENDED. If the row is integrated as accepted direction, the narrowing becomes the silent supersession that the owner acceptance forbids. R-2 also offers only "accept B and defer". That presents a scope reduction as the only path.
- **Correction:**
  - Set Q-CDF-010 to ACCEPTED-CONDITIONAL. Binding condition: "R-2 recorded by the owner before any 3.21 posting design is frozen".
  - Add D-024, SRS 19.5 and SRS 21.7 to Governing.
  - Rewrite R-2 with two options:
    - (i) SRS-compliant: automatic approval or posting only for document types outside D-212 (never vouchers or transfers), and only when the applicable approval policy needs no further independent approver, the template owner holds the posting permission, separation of duties holds and the period is Open. Otherwise the run falls back to B or fails per 21.7.
    - (ii) B only, with automatic approval or posting deferred. This is an explicit owner-recorded reduction of SRS 12 bullet 2 and D-024.
  - Recommended: (i), with B as the shared default. Either way the scheduler design (T-PRT-002) may start now.

### Medium

**M-1 Q-SAL-004, C1 and R-1: the owner question omits that the owner explicitly declined this alternative.**
- **Evidence:**
  - `docs/OWNER-DECISION-PACKAGE-2026-12-09.md:285`: ODP-16 Q-S9 offered option B, "Allow after ODP-07 and ODP-18".
  - `docs/DECISIONS.md:527` (D-530): "Alternatives not chosen: the package's B to D options".
  - The package's basis for A is AR-04, "cost formula versus lot identity".
- **Problem:** R2 says only that the refusal has "no stated expiry". In fact R-1 asks the owner to reverse a choice made on 2026-12-10, not to clarify an interim default.
- **Correction:**
  - Add to C1 and R-1: "D-530 explicitly did not choose ODP-16 Q-S9 option B; R-1 therefore reverses an explicit owner choice, motivated by SRS 9 bullet 1, D-219 ('refusal of expired-stock dispatch by default', `DECISIONS.md:208`) and D-256 CQ-4/5 (`DECISIONS.md:245`), which presuppose the dispatch of non-expired tracked stock."
  - Add these binding conditions:
    - D-256 CQ-10/11: goods whose required treatment the model cannot represent are identified as unsupported. This answers the AR-04 concern.
    - The D-488 quantity-only acknowledgement stays the activation prerequisite.
    - The reserved-stock part of Q-S9 and the tracked-item refusal in reservations (Q-R3, Q-INV-005) are NOT changed by R-1.
  - State why the package's ODP-07 dependency (stocktake parent, Q-INV-004) is or is not needed for sales. My view: it is not needed for sales issues.
  - The verdict on the direction stands: R-1 with recommendation A is right, and it is owner-reserved.

**M-2 Part 5 T-SAL-004 dependencies and the Q-SAL-004 code evidence.**
- **Dependencies:** "Depends on T-INV-002" is backwards. T-INV-002 is 3.8C S6, returns of tracked goods (`REMAINING-WORK-INVENTORY.md:166`). Tracking lineage for sales returns needs a tracked sales issue first. T-INV-004 is the per-company activation by owner act (`:168`). It gates activation, not implementation, and the S2d issue path is already merged and gated.
  - **Correction:** "Depends on T-SAL-001 (F) and R-1 (owner). Uses the merged 3.8C S2d issue path. Activation only through T-INV-004 per company. The sales direction of T-INV-002 depends on T-SAL-004, not the reverse."
- **Evidence:** `StockPosting.cs:340/357` are refusals of tracked items in negative-stock settlement and obligation (D-019), not the Q-S9 sales refusal. "No opt-in caller yet" is false: `StockPosting.cs:344` sets `TrackedItemsAccepted` for the gated S2c/S2d stock documents. Only the commercial path has no opt-in (`Commercial/PhysicalLineMapping.cs:21`).
  - **Correction:** cite `InventoryCostingService.cs:168/180` and `PhysicalLineMapping.cs:21`, and drop the StockPosting citation and the "no opt-in caller" claim.

**M-3 C4 and Q-CASH-005/006: the 0071 analysis is incomplete and partly misleading.** These are confirmed facts in `src/backend/Hasm.Infrastructure/CompanyDatabase/Migrations/0071_company_cheque_register.sql` (merged; an ancestor of `origin/main`):
- Register CHECK `state BETWEEN 0 AND 5` (line 48). R2 has this right.
- UNIQUE (cheque, from_state) on the log (line 80). R2 has this right.
- **Missing from R2:** the transition-log CHECK allows `from_state BETWEEN 0 AND 4` and `to_state BETWEEN 1 AND 5` (line 74). So no transition into Portfolio (0) can be written at all.
- **Missing from R2:** the IMMUTABLE rule function `f_de1c4b3e` (lines 18-21) lets an outgoing cheque move only 0 to 3 and 0 to 5. Outgoing Returned (4) is unreachable even though the value exists.
- **Missing from R2:** the commit-time consistency (lines 181-196) assumes states only move forward.
- **Correction:**
  - Replace R2's "Returned and Cancelled already exist" (Q-CASH-006) with: "the value 4 exists, but the rule function forbids it for outgoing cheques. Outgoing Returned, a distinct Stopped state, and re-presentation (Returned to Portfolio) each need a forward-fix migration that changes the rule function, the log CHECK and the forward-only consistency trigger."
  - Add this note: "a stop before presentation could map onto the existing outgoing 0 to 5 (Cancelled) without a migration, if the owner and the specialist accept those semantics".

**M-4 Q-CASH-004 and C3: the uniqueness claims are overstated.**
- **Evidence:** UNIQUE (direction, bank name, cheque number) is confirmed at line 55, with logical names from `CompanySchema.ChequeRegister.cs:18-22,39`. But the bank name is free `varchar(200)` with trim-only validation (line 50). There is no case or spelling normalization, and there is no drawer-account or own-account column.
- **Problem:** "DB-enforced uniqueness on the validated business key (already true for the 3-column key)" does not hold. Spelling variants evade the key. Legitimately distinct cheques, from different accounts at the same bank with the same number, are falsely refused, and that is exactly the problem Q-CHQ-1 names. "Option B is impossible" is also wrong: keeping the key is the current state. What is impossible is registering the second legitimate cheque.
- **Also record:** the 0071 header (line 9) calls the identity "a PROPOSAL, owner question Q-CHQ-1", but the register classes Q-CASH-004 as TECH with PO approval N.
- **Correction:** reword C3 and the Q-CASH-004 row along these lines. Add "a bank master or a normalized bank key" to the forward-fix scope.

**M-5 Rows labelled ACCEPTED-RECOMMENDED that carry exact-artifact or professional gates.** The CONDITIONAL definition in the register header covers "subject to exact artifact, activation, evidence or professional gate".
- Q-CASH-004: forward-fix migration with AUTH.
- Q-CASH-005: RP-04 practice and legal validation plus a migration. PO approval Y.
- Q-CASH-006: stop-payment legality (PROF) plus a migration.
- Q-CASH-013: the accepted option A covers only bank charges. The FX-difference half of SRS 11 bullet 4 (`SRS.md:102`) is unresolved (C6).

**Correction:** set Q-CASH-004/005/006 to ACCEPTED-CONDITIONAL with their stated conditions. Split Q-CASH-013 into "bank charges: ACCEPTED-RECOMMENDED (voucher path)" and "FX differences: OPEN, pending 3.18 (Q-FX)". Recompute the counts. Q-SAL-004 stays C, per M-1. Q-CDF-010 becomes C, per H-1.

**M-6 C5 and Q-CASH-007: R2 confirms the mis-citation but marks the governing source UNVERIFIED, when it exists.**
- **Confirmed:** D-206 is "Phase 3.13 Q17: direct-mode stock documents" (`DECISIONS.md:195`).
- **Source exists:** the mapping maker-checker pattern is in D-313 P1-A (`DECISIONS.md:300`: "the D-202 pattern (versioned, company-specific, independently approved mappings, no seeded accounts)"). It is also in P11 of 2026-12-11 (`OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md:18`: maker-checker for inter-branch clearing mappings).
- **Correction:** in C5, replace "UNVERIFIED (D-202 only authorizes versioned mappings)" with "governing pattern D-313 P1-A (D-202 pattern, independently approved) and P11 (2026-12-11); D-206 to be removed from Q-CASH-007 and PHASE-3.19 Q-CHQ-5". Add D-618 (`DECISIONS.md:608`, cheque-policy activation gate closed) to the Governing of Q-CASH-007.

### Low

- **L-1 Undisclosed reclassification.** The ChatGPT dispositions for these 70 rows are PRESERVE 23, RECOMMEND 30, CONDITIONAL 12 and OPEN 5. R2 moves Q-INV-006, Q-PUR-004 and Q-SAL-004 from RECOMMEND to C. That is stricter and correct, but R2 does not say so. Add a sentence naming the three rows.
- **L-2 IAS 2 statements** (checked against the standard text from memory; not re-fetched).
  - Para 11 also includes transport, handling and other directly attributable costs, and deducts trade discounts and rebates. R2's summary ("price, duties, non-recoverable taxes") omits these, and they matter for Q-PUR-001 and landed cost.
  - The para 33 phrase R2 quotes is the paragraph's first sentence, not a heading. The reversal sentence follows it.
  - Para 23 and IAS 21 para 21 are stated correctly.
  - No statement in R2 claims IFRS applicability to Syria (consistent with D-550 and D-609).
- **L-3 L-1 article list.** "L-1 records only Arts 10-38, 115-116" should read: Arts 10, 16-19, 22, 37 (and 38 in the addendum), 115, 116 (`ACCOUNTING-STANDARDS-AND-REFERENCES.md:35`, `:102`). The conclusion that L-1 has no invoice-numbering or cheque rule is still right.
- **L-4 Q-CDF-012.** "No real bank transfers" is SRS 12 bullet 4 (`SRS.md:110`), not 12.3. D-069 is backup scheduling and applies only by analogy, so say that.
- **L-5 Q-SAL-003.** Add D-530 ODP-16 Q-S5 ("credit hook inert in 3.16", decided together with Q-R6, package line 281) to Governing. The change rests on ODP-17 being interim, and Q-S5 follows from ODP-17.
- **L-6 Q-CASH-005.** Add the "Cheques" row of 2026-12-11 (`OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md:52`: explicit authorized transitions, no invented statutory rules) to Governing.
- **L-7 Q-PUR-001/013.** "D-313 Q-P3" should be "D-313 P3-A". The team name in D-313 (`invoice_value_differs_from_receipt`) differs from the code constant (`value_differs_from_receipt_valuation`, `Purchasing/SupplierInvoiceClearing.cs:8`). Cite the code constant.
- **L-8 For the lead at integration.** The register's Q-SAL-004 "Decisions" field cites "D-256 (CQ-3 no expired dispatch)". The owner's interpretation is CQ-4/CQ-5, which R2 uses correctly. Fix the register text when integrating.

## Claims verified as correct

- **(b) 0071, Q-CASH-004/005/006:** merged. The UNIQUE identity index on (direction, bank name `varchar(200)`, cheque number `varchar(64)`), the register CHECK `state BETWEEN 0 AND 5` and the log UNIQUE (cheque, from_state) are all present. Each requested change needs a forward-fix migration with exact-hash authorization. M-3 and M-4 add precision but do not reverse these claims.
- **(c) D-206 mis-citation:** confirmed. M-6 corrects the "source unverified" part.
- **(d) Q-PUR-004 against D-603:** correct. D-603 (`DECISIONS.md:593`) requires exact reconciliation of the supported GRNI-related components, not the whole journal. Net-debit equality alone could hide offsetting errors, so making component and account-identity verification (D-604 Q-S6-4) binding and classing the row C is right.
- **(e) Q-CDF-010 against SRS 12.2:** the conflict is real. The fix is H-1.
- **(f) Inventory costing and landed cost:**
  - Q-INV-008/009 match D-255 RQ-6 and RQ-9.
  - Q-INV-013 matches SRS 9 bullet 4 and D-019.
  - Q-INV-014 matches D-219, D-256 CQ-10/11 and D-488.
  - Q-PUR-005 matches D-218 and D-258 LQ-4/LQ-8.
  - Q-PUR-011 matches D-565 and D-604 Q-S6-6.
  - No invented accounting rule was found. Every professional point stays PROF or Spec.
- **(a) Q-SAL-004:** the direction (a scope conflict, an owner-reserved reversal, recommendation A, and a new tracked-sales slice T-SAL-004 in BATCH-1) is right, with the corrections in M-1 and M-2. The task id T-SAL-004 is unused in `REMAINING-WORK-INVENTORY.md`.
- **Non-authorization:** R2 keeps every non-authorization statement (no exact SQL, no D-214, no activation, no protected file, no sign-off). Its OPEN rows (Q-PUR-001/008/010, Q-CDF-004, Q-CASH-008) are kept open and fail-closed.

No professional or legal validation was obtained or claimed by this review.

## Review disposition

Applied on branch `docs/batch0-fix` (documentation only). Each correction was checked against the cited evidence first (migration 0071 lines 9, 18-21, 48, 50, 55, 74, 80; `InventoryCostingService.cs:168/180`; `StockPosting.cs:344`; `SupplierInvoiceClearing.cs:8`; D-206, D-313, D-530 and SRS lines); all confirmed. No finding is disputed.

- H-1 -> FIXED (Q-CDF-010 ACCEPTED-CONDITIONAL, D-024, SRS 19.5 and 21.7 added, C2 and R-2 rewritten with the two options, recommended (i)).
- M-1 -> FIXED (Q-SAL-004, C1, R-1: D-530 explicit non-choice of option B, D-256 CQ-10/11, D-488, reserved-stock part unchanged, ODP-07 not needed for sales).
- M-2 -> FIXED (T-SAL-004 dependencies; code citations corrected).
- M-3 -> FIXED (C4 and Q-CASH-006: transition-log CHECK, rule function, forward-only trigger; Cancelled mapping note).
- M-4 -> FIXED (C3 and Q-CASH-004 reworded; bank master or normalized key added; 0071 header PROPOSAL noted).
- M-5 -> FIXED (Q-CASH-004/005/006 ACCEPTED-CONDITIONAL; Q-CASH-013 counted once as ACCEPTED-CONDITIONAL with the split recorded in the row, C6 and the header because the register has one entry per id).
- M-6 -> FIXED (C5 and Q-CASH-007: D-313 P1-A, P11, D-618; D-206 to be removed).
- L-1 to L-8 -> FIXED (reclassification sentence, IAS 2 wording, L-1 article list, SRS 12 bullet 4, D-530 Q-S5, "Cheques" row, D-313 P3-A and code constant, register text note).

Resulting counts: ACCEPTED-APPROVED 23, ACCEPTED-RECOMMENDED 22, ACCEPTED-CONDITIONAL 20, OPEN 5 (total 70).
