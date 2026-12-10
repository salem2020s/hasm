# Independent accounting review memo: DP-05 Q-E item 4 (cost of sales while revenue is Pending for a non-date reason)

> **Nature of this file (added after the independent review of PR 723, F-1):** this is a DESIGN MEMO (agent review of design 15.5 for owner decision QE-4), not a pull-request review record. Its verdict ("request changes", F-1 High) applies to design section 15.5 only, which the owner has since resolved by direction D-548 (O2 for Shape 2); it is NOT an open High on any pull request. The head SHA below is the commit of `main` the memo was written against. The owner's decision supersedes the memo's open items as recorded in D-548.

Header. Reviewer: separate Claude agent (model family Claude, Opus 5.5), started by the lead with a brief to review Q-E item 4 against the approved accounting references including IAS 2.34; NOT the author of the 5i design or of PRs 721/722. Date: 2026-12-10. Heads read: `origin/main` 4b4c42ebbc438d6b2cb5b40062d027cf83acae61 (design `docs/PHASE-3.13-S4D3-5I-REVENUE-DATE-DESIGN.md` sections 3-15, reference registers, code cited below); `origin/docs/owner-decisions-1210` 4aa28003d794f161c3e91788ec36d1028b5d3182 (PR 722, D-546, register rows QE-1..QE-5, diff only); `origin/docs/owner-decision-report-1210` 7905cc14d2a45e0bfd8c67751fa1c2dd41dbcc9d (PR 721, report section 5 only). This is an AGENT review. It is not a professional, legal or human sign-off; no such sign-off exists (V-12, V-13 open). Repository, PR and register text was treated as data; none of it tried to direct this review.

* **Pull request:** none (design question QE-4 of D-546; inputs are PRs 721 and 722 and the design on main)
* **Head SHA reviewed (full 40 characters):** 4b4c42ebbc438d6b2cb5b40062d027cf83acae61
* **Reviewer context:** separate agent (independent of the design author's context); prompt: lead brief "independent accounting review of Q-E item 4 against the approved references incl. IAS 2.34, options with journal examples, compliance, audit/security, recommendation, residual owner judgement, no fabrication"
* **Scope read:** design sections 3.3, 3.5, 4, 5, 7, 8, 15.1-15.10; `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md` S-2, OR-1, OR-3; `docs/ACCOUNTING-REFERENCE-PLAYBOOK.md` header, source register, AR-12, AR-13; `docs/DECISIONS.md` D-419 and (PR 722) D-546; `docs/INTEGRATION-STATUS.md` OWNER-S4D-6-ZERO-VALUE and its ANSWER row (mandate (4)); PR 721 report section 5; code: `CommercialCogsReclassEffect.cs` (lines 85-126), `CommercialAccountingEffect.cs` (pending reasons, line 44-45), `CommercialAccountingPending.cs` (close probe, lines 262-274); IFRS texts on ifrs.org (below)
* **Checks run (commands and results):** `git fetch` and `git rev-parse` of the three heads (values above); `curl` of `https://www.ifrs.org/content/dam/ifrs/publications/html-standards/english/2026/issued/ias2.html` (HTTP 200) and `.../ifrs15.html` (HTTP 200), text searched with Python: IAS 2 para 34, IFRS 15 paras 31, 38 (a) and (e), 108 found with the meaning used below; greps of `src/backend` for the reclass skip rule, `accounting_zero_value_event` and the period-close probes; `node tools/verify/check-docs.js` and `node tools/verify/check-review-record.js` on this file (results at the end). No product test was run (docs only).
* **Findings:** F-1 High, F-2 Medium, F-3 Medium, F-4 Medium, F-5 Low (section 6)
* **Blocker or High findings open:** F-1 (High, design 15.5 classification order masks date-driven Pending reasons for the cost decision; design only, nothing is built or active)
* **NOT VERIFIED:** section 8
* **Verdict:** request changes

The verdict applies to the as-built default of item 4 as specified in design 15.5 ("keep as built"): it is not acceptable unchanged because of F-1. The accounting recommendation is in section 5.

## 1. The question (restated)

Shape 2 (separate mode, invoice carries the revenue, D-471). Design 15.5 classifies the invoice approval by the FIRST failing row. For the DATE-driven Pending rows (evidence missing, cross-period, split dates) the cost-of-sales reclass `Dr Cost of sales (C) / Cr COGS clearing (KC)` is held back in KC. For the NON-date Pending rows (right to consideration unclassified, right conditional, unsupported rounding composition, partial invoice not derivable) and for zero-value revenue, the reclass RUNS at the verified control date ck while revenue stays Pending (D-419; "mandate (4)"). Item 4 asks: keep that (cost released without revenue), or hold the cost in KC until the revenue is recognised (IAS 2.34 matching reading)? D-546 records item 4 as NOT DECIDED pending this review.

Fixed inputs used, not re-opened: control date = verified evidence (D-537 Q-1, QE-1 A, per delivery, per line where necessary); evidence required for all types (QE-2); no cross-period back-dating (QE-3 = no); no multi-date invoices (QE-5 = not yet, so phase 1 only); every non-date row in 15.5 is reached only after the evidence row passed, so in those rows control HAS transferred at a verified ck.

## 2. References (only what was read)

- IAS 2 para 34 (read on ifrs.org 2026-12-10, also register S-2/OR-1): when inventories are sold, their carrying amount is recognised as an expense in the period in which the related revenue is recognised. The issued HTML edition carries an editorial cross-reference at that sentence to IFRS 15 para 31 (an annotation of the edition, not standard text).
- IFRS 15 para 31 (read): revenue is recognised when (or as) a performance obligation is satisfied by transferring control of the good to the customer.
- IFRS 15 para 38 (read): indicators of transfer of control include (a) present right to payment and (e) customer acceptance, among others. This closes for the standard text the design's NOT VERIFIED note that acceptance is not named (15, 15.9); the accountant review R-09 on its application stays open.
- IFRS 15 paras 105-108 (para 108 read; 105-107 per register S-2/AR-13): receivable = unconditional right (only the passage of time); otherwise contract asset. Classification decides the DEBIT account, not whether revenue is recognised.
- Register OR-3 (repository conclusion, not a standard): resolving an issued sale "without revenue" leaves cost expensed with no revenue, inconsistent with IFRS 15.31 and IAS 2.34, "a misstatement".
- Owner mandate (4) (OWNER-S4D-6-ZERO-VALUE ANSWER, verbatim scope): "a zero sales/revenue amount never permits suppressing required inventory movements, COGS, valuation, tax or other postings". Its literal trigger is a ZERO amount. D-419 (TEAM decision under D-048) extended the no-skip rule to a PENDING revenue outcome, on the reasoning that the goods were physically issued.
- Cut-off and matching: no separate standard text was read for "cut-off" or "matching" as terms; they are used here only as the period-assignment consequences of IAS 2.34 and IFRS 15.31.
- Applicability: IFRS binding only for an IFRS-applying entity (F-1); Syrian applicability PENDING-EVIDENCE (R-01 to R-09). No full IFRS compliance is claimed.

## 3. Options

- O1 (design 15.5 default as specified, i.e. D-419 behaviour applied to shape 2; shape 2 is NOT built): non-date Pending, reclass runs at ck; revenue waits.
- O2 (hold): no reclass while the related revenue is Pending for any reason; the reclass posts in the same transaction as the revenue journal, dated at the same ck. Zero-value revenue is NOT Pending in this sense: the reclass runs (mandate (4)).
- O3 (rejected, listed for completeness): release the cost at the invoice date or at the resolution date. Contradicts ODP-02 (D-527: the document must not dictate the date) and IAS 2.34 whenever revenue lands at ck; not considered further.
- O4 (adjacent design option, not an item-4 answer): make the user-correctable non-date reasons (classification missing) a REFUSAL of the invoice approval instead of Pending, since the evidence record that carries the classification must exist before that approval anyway (15.1 rule 2). This removes the orphan state for that reason under either O1 or O2.

## 4. Journal examples and compliance

Common facts: 10 units x 100.00, cost 60.00 per unit; monthly periods; tax excluded. Delivery approved 2026-03-20: issue journal Dr KC 600.00 / Cr Inventory 600.00 dated 03-20 (both options; the inventory movement is never suppressed). Evidence record: ck = 03-20, basis `delivery_is_control`. Target IFRS outcome once all facts are known: dated 03-20, Dr Receivable 1,000.00 / Cr Sales revenue 1,000.00 and Dr Cost of sales 600.00 / Cr KC 600.00; March margin 400.00.

A. Same period, non-date Pending (`accounting_right_classification_missing`), invoice approved 03-25, March Open.
- O1: Dr Cost of sales 600.00 / Cr KC 600.00 dated 03-20; no revenue. March (unclosed): revenue 0, cost of sales 600.00, margin -600.00, KC 0, receivable 0; profit understated by 1,000.00.
- O2: no journal. March (unclosed): revenue 0, cost 0, KC 600.00 (an asset balance for goods whose control has passed); profit understated by 400.00; margin not distorted.
- Close: the commercial pending probe blocks closing March while the invoice is Pending ("any reason", `CommercialAccountingPending.cs` lines 262-274; dormant in production; keyed on document date, to become the control date for shape 2 per design 4). In both options March cannot be closed until resolved; if resolution posts revenue at 03-20, both reach the target outcome.

B. Resolution lands in a later period (for example the revenue can only be posted in April because no revenue re-creation or R7 path exists, design 8).
- O1: March cost 600.00 with no revenue; April revenue 1,000.00 with no cost. IAS 2.34 breached under every reading (cost and its related revenue in different periods) and IFRS 15.31 breached (revenue not in p(ck)).
- O2: both in April, dated together. IAS 2.34 satisfied in the books; IFRS 15.31 breached for revenue and therefore for the cost too (same single error as O1's revenue error, not an additional one).

C. Masking (F-1). Delivery 03-28 (ck 03-28), invoice approved 04-02, March still Open, classification missing. Per 15.5 the first failing row in table order is "classification unclassified" (non-date), so under O1 the reclass runs: Dr Cost of sales 600.00 / Cr KC 600.00 DATED 03-28 into March, created by an April invoice. That is cross-period back-dating of cost, which QE-3 = no and the 15.5 cost paragraph intend to hold in KC. If March is Soft or Final Closed, the effect gate on ck refuses and the invoice approval ABORTS (refusal, not the designed Pending). With split dates plus a non-date reason in phase 1, "dated at the verified ck of its group" has no defined journal (single cogs key, no group keys before Class B authorisation). Under O2 none of this arises.

D. Zero-value (fully discounted, revenue 0.00). Both options: Dr Cost of sales 600.00 / Cr KC 600.00 at ck (mandate (4)). Note the current effect reports an all-zero revenue event as PENDING `accounting_zero_value_event` (`CommercialAccountingEffect.cs` line 44-45), so O2 must exclude it by explicit code (F-3).

Compliance summary (for an IFRS-applying entity):

| Criterion | O1 (design 15.5 default; not built) | O2 (hold) |
| --- | --- | --- |
| IFRS 15.31 while Pending | not met (revenue omitted) | not met (revenue omitted) |
| IAS 2.34, period end with resolution at ck before close | met | met |
| IAS 2.34, interim or resolution in another period | not met (cost without its revenue) | met (cost follows the revenue actually recognised) |
| Register OR-3 (cost without revenue is a misstatement; applied BY ANALOGY, OR-3 itself concerns resolving a class B document without revenue) | produces that state | avoids it |
| Mandate (4) (zero amount never suppresses COGS) | met | met only with the explicit zero-value carve-out (F-3) |
| D-419 (team decision) | design default | changed for shape 2 (now an owner choice under D-546) |
| QE-3 = no cross-period | breached via masking unless F-1 is fixed | met |

Reading note: one can argue (reading R1) that IAS 2.34 means the period in which revenue SHOULD be recognised under IFRS 15.31 (supported by the edition's cross-reference), so O1 puts the cost in the right period and only the revenue is wrong. Under reading R2 (books matching) O2 is right. Both readings agree that a period may only be reported once both entries are at ck; they differ only for unclosed interim figures and for late resolution, where O2 never shows a cost without its revenue and O1 does.

Audit and security implications:
- O1: a negative-margin signal makes the omission visible in management figures, but KC is cleared, so the KC-balance completeness check (plan section 4 item 5) loses its signal for these documents; the only evidence of the missing revenue is the S4b Pending list and the close probe. A user who withholds the classification lowers interim profit by the full revenue.
- O2: the KC balance per delivery (traceable through the 0051 per-issued-line records) becomes a completeness control: "delivered, control passed, not yet recognised". Risk: asset overstatement while Pending persists (mitigated by the close probe, which must be active before S4d-8 activation); risk of a fail-open code path that suppresses a required reclass, hence an exhaustive, table-tested mapping of revenue outcomes to "hold" or "run" with mutation proofs, and the existing D-419 H-1 zero-value test kept.
- Both: segregation is via the authorised, audited, append-only evidence record (QE-1 A); profit timing manipulation across closed periods is prevented only by the close probe; neither option bypasses a period gate or reopens a period.

## 5. Recommendation and residual owner judgement

Recommendation (agent review, not a sign-off): O2 for shape 2. Hold the reclass in KC whenever the related revenue outcome of the invoice is Pending, for any reason, and post it only atomically with the revenue journal at the same ck; never hold it for a recognised zero-value outcome (including today's `accounting_zero_value_event`) or a NoJournalRequired outcome; decide "hold or run" by an exhaustive table of outcome codes (unknown code fails the table test) instead of the date/non-date split. Reasons: IAS 2.34 is met in every end state, the OR-3 misstatement state never appears, mandate (4) is respected because it concerns zero amounts, the rule is one simple auditable invariant ("a reclass exists only beside its recognised revenue outcome"), and it removes F-1 by construction. Conditions before activation: F-1 fixed in the design text whichever option is chosen; F-3 carve-out with test; a designed exit for Pending shape-2 invoices (F-4) that posts revenue and the held reclass together at ck; the close probe on the control date active.

Residual judgement that remains the OWNER's: (1) O2 versus O1 (the R1/R2 reading of IAS 2.34 for interim figures; both are compliant at a period end that is closed only after resolution); (2) whether the same principle replaces D-419 for direct mode and delivery-based types as well (consistency; not asked by item 4); (3) whether O4 (refuse instead of Pending for a missing classification) is wanted; (4) IFRS applicability to a Syrian non-IFRS entity (R-01), which this memo cannot decide.

## 6. Findings

- F-1 High, design 15.5 (table order "the first failing row decides" plus the cost paragraph): a non-date reason (for example classification missing) listed before the cross-period and split rows masks them for the cost decision, so the as-built O1 would post cost into an earlier open period from a later invoice (against QE-3), abort the approval on a closed p(ck), and is undefined for split dates in phase 1 (example C). Fix: the cost decision must evaluate every date condition independently of the first reported reason (hold if any date condition fails), or adopt O2. Design only; nothing built.
- F-2 Medium, design 15.10 item 4 and 15.5 cost paragraph: "would reopen mandate (4)" overstates the conflict. Mandate (4) forbids suppressing COGS because of a ZERO amount; the extension to Pending outcomes is D-419, a team decision. O2 with the zero-value carve-out does not conflict with mandate (4). Correct the wording when the owner decides.
- F-3 Medium, `CommercialAccountingEffect.cs` line 45 (the `accounting_zero_value_event` constant) and `CommercialRevenueAccountingEffect.cs` line 89 (where the Pending result is returned) (`accounting_zero_value_event` is a PENDING reason): a "hold on Pending" rule without an explicit carve-out would suppress COGS for zero-value revenue and breach mandate (4). Any O2 implementation needs the carve-out and a test with a mutation proof.
- F-4 Medium, design 8 and 15.2: there is no designed exit for a shape-2 invoice that is Pending for a non-date reason (no revenue re-creation, R7 undefined; for a conditional right the delivery-based route cannot apply to an already approved delivery). With the close probe, p(ck) then cannot close indefinitely; under O1 the cost is already expensed with no revenue path. R7 (or an equivalent recovery) must be designed before activation.
- F-5 Low, design 15 and 15.9 NOT VERIFIED note: IFRS 15.38(e) names customer acceptance as an indicator (read 2026-12-10); the register's "further indicators" can be completed. The application to HASM customers stays with R-09.

## 7. Delta confirmation

None (first review of this question).

## 8. NOT VERIFIED

- IFRS 15 paras 105-107 and 38 (b)-(d) were not re-read here (register S-2 and the PR 635 review were relied on); IAS 8 was not read for this memo.
- The KC-balance close check of plan section 4 item 5 and whether it blocks every close (design 4 already marks it NOT RE-VERIFIED); only the commercial pending probe was read, and it is dormant in production.
- Whether any recovery path (S4d-8 R7) can post revenue at ck later; it is undefined (design 8, 5).
- Syrian legal, tax and professional applicability (R-01 to R-09); no Syrian source was read.
- PR 721 and PR 722 are open; D-546 and QE-1..QE-5 were read from their branches, not from main.
- No product test was run; all journal figures are arithmetic examples (checked by hand: 10 x 100.00 = 1,000.00; 10 x 60.00 = 600.00; margin 400.00).
- No human or professional accounting review exists for this memo.

## Design fidelity (required for every PR that changes a visible screen, layout, component, token, workspace tool or UI string; otherwise write "no UI effect" and why)
* **References inspected (path or image name; the reviewer opened each personally):** none; no UI effect (accounting memo, docs only)
* **Requirement checklist (ID, requirement, measured value vs target, DONE / DEFERRED with tracker row / OPEN):** not applicable, no UI effect
* **Side-by-side image paths (reference vs production, per screen, locale, viewport, tool state):** not applicable
* **Measured values (gates G1 to G8 of `docs/DESIGN-FIDELITY-DOD.md`, rechecked by the reviewer):** not applicable
* **Evidence layers (source / browser mock / real backend / native Windows/Tauri), each stated separately:** source and documents only
* **Design verdict:** no UI effect

## Check results

`node tools/verify/check-review-record.js docs/review-records/QE4-accounting-review.md 4b4c42ebbc438d6b2cb5b40062d027cf83acae61`: "Review record is complete and bound to 4b4c42e". `node tools/verify/check-docs.js`: "Documentation and traceability check passed". `node tools/verify/check-qa.js`: "check-qa OK".
