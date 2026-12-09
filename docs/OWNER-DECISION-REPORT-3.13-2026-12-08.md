# Owner decision report: Phase 3.13 (commercial document framework), 2026-12-08 (revised after D-472 research)

## 0. Revision summary (D-472 evidence reassessment, 2026-12-08)

All 24 decisions were reassessed under D-472. Accounting treatments must come from authoritative sources that apply, not from assumptions. The research entries (sources, quotes, examples, tests) are in `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md`, section 4b (OR-1 to OR-24), with the source entries S-2 (IFRS texts), L-1 (Commercial Law 33/2007) and L-2 (Income Tax Law 24/2003). Sources the agents could not read are listed in `docs/ACCOUNTING-EXTERNAL-RESEARCH-REQUESTS.md`.

**What changed in the evidence.** On 2026-12-08 the FULL texts of IFRS 15, IAS 2, IAS 8, IAS 21 and IFRS for SMEs (third edition) were read from the IFRS Foundation's public HTML editions on `www.ifrs.org`. Syrian Income Tax Law 24/2003 was read from WIPO Lex. The earlier statement "no IFRS 15, IAS 8 or IAS 21 text was readable" no longer holds. Still NOT read: the Syrian Civil Code (sale and delivery), the Companies Law 29/2011, any Syrian indirect-tax law or tax-rounding rule, and any Arabic professional reference. Whether IFRS applies to an unlisted Syrian entity therefore stays UNRESOLVED (F-1).

| Resolution | Count | Decisions | Reason |
|---|---|---|---|
| EVIDENCE-RESOLVED | 0 | none | No decision is settled by a source alone: the texts read are EVIDENCE READ and still await the independent accounting review of their application. OR-20 was marked EVIDENCE-RESOLVED in the first revision; the independent review (finding M-1) showed that IAS 21 does not settle the rounding-residual case that OD-FIN-F asks you to confirm, so it moved to ESCALATE. |
| OWNER-DIRECTION | 4 | OR-2, OR-4, OR-11, OR-19 | Your earlier directions already answer them: D-472 P1-3 (cumulative allocation; option B also meets D-350 Q9, see OR-2), D-350 Q1, P1-7, D-471 P1-4, P1-9/P1-10. The IFRS texts read do not contradict them. |
| PENDING-EVIDENCE | 2 | OR-18, OR-24 | Gifts and zero-value goods have no source that was read. Professional validation (V-13) and the Syrian texts are missing. |
| FAIL-CLOSED | 2 | OR-3, OR-5 | Option A invents no rule. It is your D-351 or the fail-closed default, so Release 1 needs no answer. |
| TEAM (technical, D-048) | 3 | OR-6, OR-8, OR-17 | These are technical choices or the status quo, settled with independent review. No accounting source question arises. |
| ESCALATE (owner) | 13 | OR-1, OR-7, OR-9, OR-10, OR-12, OR-13, OR-14, OR-15, OR-16, OR-20, OR-21, OR-22, OR-23 | OR-1: a conflict between your own statements that you recorded as open (D-472). The evidence now supports A. OR-20: OD-FIN-F (interim policy of the D-459 guard) is still open (D-459); IAS 21 sets only the Phase 3.18 target rule. OR-7, 9, 10, 13 (migration only), 14, 15, 16, 23: security, database-safeguard or protected-guard authorizations. OR-12, OR-21, OR-22: business workflows or conflicting requirements. |

Partial results inside other decisions:
- In OR-18, the allocation of the purchase cost over all units including same-purchase bonus units is an inference from IAS 2 paras 10 and 11 (EVIDENCE READ; no text read names bonus units); it rests on your direction P1-5.
- In OR-13, the margin cost basis is consistent with IAS 2 para 25.
- In OR-1, the substance (date at transfer of control) follows from IFRS 15 paras 31 and 38; paras 107 and 108 give the contract asset or receivable between delivery and invoice.
- In OR-20, IAS 21 paras 23 and 28 give the Phase 3.18 target rule (EVIDENCE READ), not the interim policy.

No decision is marked as professionally or independently validated. Every entry still needs the independent accounting review, and V-13 before commercial Release 1. An independent documentation review of this revision (record `docs/review-records/PR-accounting-research-review.md` on branch `docs/review-accounting-research`) re-fetched the main quotations and found them accurate; it is not a professional validation.

**Owner decisions needed now for Phase 3.13: 9** (previously 13): OR-1, 7, 9, 10, 12, 13 (migration only), 14, 15 and 16. OR-2, OR-3, OR-4 and OR-5 left the owner set: OR-2 and OR-4 follow your existing directions, and OR-3 and OR-5 stay fail-closed under D-351. Outside 3.13: OR-20, OR-21, OR-22 and OR-23 (owner), and OR-24 (you arrange the validation).


**What this is.** One consolidated report of every open decision that still stops Phase 3.13 (sales and purchase documents: quotes, orders, deliveries, receipts, invoices, and their stock and accounting effects) or the phases that wait for it. It was prepared from `origin/main` at `ac19fa05388a7f3c6ee3bbca26b477f3cde54319` (PR 623) on 2026-12-08, and revised under D-472 from `origin/main` at `b7c877e0` (PR 630) on 2026-12-08 (section 0 and the "Reassessment" notes per decision).

**What this is not.** Nothing in this file is decided by you yet. Every "Recommended" entry is a proposal from the preparing agent. Section 0 records which entries are settled by your existing directions, by evidence, or by the fail-closed default; those need no answer, but you may object to any of them. Once you answer, your answer is recorded once in `docs/DECISIONS.md` and in the owner-decision register of `docs/INTEGRATION-STATUS.md`, as `CLAUDE.md` requires. Until then the affected behaviour stays fail-closed: the product refuses, or leaves the document in an explicit "accounting pending" state, and posts nothing.

**How to answer.** Reply by id, for example `OR-1 A; OR-2 B; OR-3 A ...`, or "accept all recommendations except ...".

**Reading notes.** "Fail-closed" means the product refuses the action, or keeps the document in an explicit "accounting pending" state that blocks the period close; it never guesses. "Migration" means a permanent change to the company database structure. Merged migrations cannot be undone (`CLAUDE.md`, standing authorization section), so every migration below needs an explicit authorization. On `main` the last company migration is 0062 (`docs/INTEGRATION-STATUS.md` line 537, which names 0063 as next free). D-490 (PR 629, merged and on `main`) reserves **company migration 0063 for S4a** ("Unblocks the deterministic part of S4a (company migration 0063, additive only)"). S4a uses 0063 (D-490); the next free after it is **0064**, which is where the 3.13 migrations below would start. Only one migration PR may be open at a time.

**Correction to the lead's starting list (checked here).** Several items the lead listed as "open" are already answered and must not be asked again: OWNER-REVIEW-3.15, SHORT-CLOSE-READINGS, OWNER-S4D-6-ZERO-VALUE and OWNER-2026-12-01-S4 (see section 5). Two facts change the picture:
- Slice **5k** is not waiting for an owner answer today. D-471 already decided that you will be asked when the code is ready.
- Slice **S4d-7** (tax) must also change the same protected database function as 5k.

There is also one open accounting item the lead's list did not name: the reconciliation-rounding questions **OQ-2 (a), OQ-2 (b) and OQ-3** of the S4d-6 design. They are folded into OR-2.

---

## 1. Executive summary (one page)

Classification key: MAND = mandatory accounting requirement (for an entity that applies IFRS); CONF = configurable accounting policy; BIZ = business-workflow preference; TECH = technical implementation decision; SEC = security authorization (protected file, permission or database safeguard).

| Id | Decision (short) | Class | Resolution (D-472) | Recommended / settled answer | Urgency | Owner needed? |
|---|---|---|---|---|---|---|
| OR-1 | P1-1R: when an invoice carries the revenue for goods already delivered, is the revenue dated at delivery (transfer of control) or at invoice approval? | MAND | ESCALATE (confirmation; evidence supports A: IFRS 15 paras 31, 38, 107 and 108, IAS 2 para 34) | A, with the cross-period case kept Pending in Release 1 | HIGH | YES (you recorded the conflict as open, D-472) |
| OR-2 | Rounding of partial deliveries and of the later invoices (V-12, D-353 M1, S4d-6 OQ-2 a/b, OQ-3) | CONF | OWNER-DIRECTION (D-472 P1-3 "cumulative allocation", D-350 Q1/Q9, D-351, D-471 P1-3); tax rounding PENDING-EVIDENCE | Settled: (i) B after the team pins the A/B measurement; (ii) A; (iii) A; (iv) A; residual refusals stay Pending | HIGH | NO (object only if you disagree) |
| OR-3 | S4d-8 Q1: approved, stock-issued document that cannot be posted exactly | CONF | FAIL-CLOSED (D-351) | Settled for Release 1: A (stays Pending); B returns to you only with a design (V-12) | HIGH | NO now |
| OR-4 | S4d-8 Q2: may recovery cancel an approved document that issued stock? | BIZ | OWNER-DIRECTION (P1-7; O-3, D-336) | Settled: A (correction by a return or credit document) | HIGH | NO (YES only if you want B) |
| OR-5 | S4d-8 Q10: mapping version for a recovered revenue | CONF | FAIL-CLOSED | Settled for Release 1: A (refuse on mismatch); B optional later | MEDIUM | NO now (optional) |
| OR-6 | S4d-8 Q3: new revenue attempt after a reversed revenue journal? | TECH | TEAM (D-327 status quo) | A | LOW | NO |
| OR-7 | S4d-8 Q4: recovery permission names and the identity rule | SEC | ESCALATE | A, answered with OR-14 and SoD-1 | MEDIUM | YES (confirmation) |
| OR-8 | S4d-8 Q5, Q8, Q9 (technical) | TECH | TEAM | as the design recommends | LOW | NO |
| OR-9 | Standing rule for additive migrations (P3-6) and the S4d-5b wording | SEC | ESCALATE | B (two classes) | HIGH | YES (governance) |
| OR-10 | S4d-7 tax: migration and the second replacement of `f_8b49ace7` | SEC | ESCALATE; Syrian tax PENDING-EVIDENCE | Authorize under the usual gates; two-step guard procedure | MEDIUM | YES |
| OR-11 | Slice 5k: replacement of the protected guard `f_8b49ace7` | SEC | OWNER-DIRECTION (D-471 P1-4) | Team builds 5k and presents the exact body | n/a now | YES, only at presentation |
| OR-12 | S5b Q9: does a below-minimum-margin line force an approval round? | BIZ | ESCALATE | A (yes) | LOW | YES |
| OR-13 | S5b: margin cost source and cost snapshot | TECH + SEC | ESCALATE (migration only); cost basis consistent with IAS 2 para 25 | Team default A; migration under OR-9 | LOW | Migration only |
| OR-14 | D-473: may the re-creator of a cancelled COGS journal be its original approver or poster? | SEC | ESCALATE | Forbid the same person | MEDIUM | YES (security) |
| OR-15 | Reversal rows inserted directly in status 5 or 6 escape guards 0055/0058 | SEC | ESCALATE | One small additive guard migration (low priority) | LOW | YES (guard migration) |
| OR-16 | P3-9: no role holds the commercial-accounting permissions | SEC | ESCALATE | C for the families accepted for Release 1 | MEDIUM | YES (security) |
| OR-17 | S4d-5b: does delivery revenue need a new migration? | TECH | TEAM | Team checks in the 5b design | MEDIUM | NO |
| OR-18 | P1-5 rest: gifts and genuinely zero-value inbound goods (S3e) | MAND | PENDING-EVIDENCE (same-purchase bonus: OWNER-DIRECTION P1-5, inference from IAS 2 paras 10 and 11) | Keep the refusal; the team designs the bonus allocation | LOW | NO now |
| OR-19 | P1-9 and P1-10 inside 3.13 | MAND | OWNER-DIRECTION; tax rounding PENDING-EVIDENCE | Team implements P1-9; P1-10 stays fail-closed | MEDIUM | NO |
| OR-20 | P1-11 / OD-FIN-F: foreign-currency base residual blocks the year end | MAND | ESCALATE (interim-policy confirmation open, D-459); IAS 21 paras 23 and 28 read for the 3.18 rule; rounding residual PENDING-EVIDENCE | A: confirm the interim guard; 3.18 implements retranslation | LOW | YES (confirmation) |
| OR-21 | P1-14: informational valuation columns | BIZ | ESCALATE | B, with C as fallback | LOW for 3.13 | YES |
| OR-22 | P1-15: data migration and opening balances (12 topics) | BIZ | ESCALATE plus professional validation | Accept recommendations; answer topics 6 and 8 | LOW for 3.13 | YES (blocks 3.27) |
| OR-23 | V-10 and V-11 | SEC | ESCALATE | Keep open and release-blocking | LOW for 3.13 | YES (release) |
| OR-24 | V-13 professional validation; supply of the listed sources | (validation) | PENDING-EVIDENCE | Arrange before commercial Release 1 | LOW for 3.13 | YES (you arrange it) |

**Count.** 24 entries (OR-20 to OR-24 are five separate items). For Phase 3.13, **9 need your decision now**: OR-1, 7, 9, 10, 12, 13 (migration only), 14, 15 and 16. One more (OR-11) needs you later, when 5k is presented. **Seven 3.13 items need no answer from you**: OR-2, 3, 4 and 5 (your existing directions or the fail-closed default), OR-6, 8 and 17 (team, with independent review). Two more 3.13 items need none either: OR-18 (evidence first) and OR-19 (your direction exists). Outside 3.13: OR-20 (confirmation), OR-21, OR-22 and OR-23 are your decisions; OR-24 is an arrangement you make.

### Recommended order of answering
1. **OR-1** (one letter, now backed by the IFRS 15 text; unblocks the 5i design).
2. **OR-9** (migration framework). It decides how OR-10, OR-13, OR-15 and possibly OR-17 are authorized, and saves repeated questions.
3. **OR-7 with OR-14** (and P3-10 SoD-1), so that one identity rule applies everywhere.
4. **OR-16** (permissions). Without it nobody can acceptance-test 3.13 accounting with real roles.
5. **OR-10** (tax migration; it can wait until the S4d-5b and recovery migrations have passed through the one-at-a-time slot).
6. **OR-12, OR-13, OR-15** (low urgency).
7. Outside 3.13, whenever convenient: **OR-20** (one letter: confirm the interim guard), **OR-21, OR-22, OR-23**. Then arrange **OR-24** (V-13 validation) and, optionally, the documents of `docs/ACCOUNTING-EXTERNAL-RESEARCH-REQUESTS.md`.

You may object to any settled item (OR-2, 3, 4, 5, 6, 8, 17, 18, 19). An objection reopens that item. Otherwise the team proceeds as stated, under independent review.

---

## 2. What is left in Phase 3.13 and why it waits (facts)

- Phase status (`tools/roadmap/phases.js` line 196, read through `hasm-query phase 3.13`): in progress, about 40 sub-slices merged but not activated, 11 not started. Production registers only `purchase_order`, with no effect.
- That status text still says "S4d-6d open as PR #471". This is stale: PR 471 is MERGED (REST read 2026-12-08). The same is true of PRs 430 (0052), 458 (0053), 514, 587, 588 and 592.
- Dependants: 3.13 is a prerequisite of 3.14, 3.15 and 3.16, and through them of 3.17 to 3.27 and 5.1 to 5.3 (`docs/OWNER-DECISION-PACKAGE-LATEST.md` line 11). Phase 3.15 Block B (purchasing posting) "stays BLOCKED by the 3.13 S3/S4 dependency" (register line 366).
- Status of each slice:

| Slice | State | What stops it |
|---|---|---|
| S4d3-5i (shape 2: invoice carries revenue in separate mode) | Design only (D-471, D-472) | OR-1 |
| S4d3-5k (lift the COGS refusal in guard `f_8b49ace7`) | Not started. Prerequisites (slices a to j) appear merged (PRs 417, 421, 426, 430, 454, 456, 497, 514, 587, 592); full verification against plan section 4 is NOT VERIFIED here | OR-11 (owner authorization at presentation, D-471 P1-4) |
| S4d-5b (delivery revenue posting) | Design released on the original order-line terms (D-471 P1-3) | OR-2 (rounding), OR-17 (migration question) |
| S4d-7 (tax wiring) | Not started | OR-10, OR-19 |
| S4d-8 (activation plus the recovery path R0 to R7) | Design R0 merged (PR 588, reviews `docs/review-records/PR-588-review*.md`) | OR-1 to OR-8 |
| S5b (margin and cost control) | Not started; no written design (no file found under `docs/`) | OR-12, OR-13 |

---

## 3. The decisions in detail

### OR-1. P1-1R: revenue date when the invoice carries the revenue (slice 5i)

> **Reassessment 2026-12-08 (D-472).** Class: MAND (timing, for an entity that applies IFRS) and a conflict between two owner statements. Evidence read: IFRS 15 para 31 (revenue "when (or as) the entity satisfies a performance obligation by transferring" control), para 38 (indicators: present right to payment, legal title, physical possession, and others), para 107 (contract asset when the entity has performed before payment is due) and para 108 (receivable: a right that is unconditional, "only the passage of time is required"); IFRS for SMEs 23.49 and 23.58; IAS 2 para 34 (cost of sales in the period of the related revenue). No read source supports dating revenue at invoice approval when control passed earlier. Syrian sale law (Civil Code, referred to by Commercial Law Art. 116) NOT read. Resolution: ESCALATE (confirmation only): D-472 records P1-1R as your open confirmation, so the team does not close it. The evidence now supports A. The closed-period case stays FAIL-CLOSED. Applicability to non-IFRS Syrian entities: PENDING-EVIDENCE (request R-01). Details: `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md` entry OR-1.

**Question.** In separate mode (delivery note first, invoice later), where both document types are set to invoice-based revenue, D-471 decided that the invoice carries the single revenue entry. Is that entry dated at the **delivery** (when control of the goods passed to the customer) or at the **invoice approval**?

**Why it is open.** Two of your statements of 2026-12-07 differ:
- D-471 P1-1 says the invoice carries the revenue event "at its approval" (`docs/DECISIONS.md` line 443).
- The evidence-based clarification (D-472) says the recognition date follows the satisfaction of the performance obligation, not merely the invoice approval (`docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md` entry P1-1).

The knowledge base records this as a conflict that needs your confirmation (entry P1-1; `docs/OWNER-DECISION-PACKAGE-LATEST.md` line 47).

**What it blocks.** Slice 5i stays design-only. Shape-2 documents stay "accounting pending: trigger unresolved", which blocks the period close for such a company. Recovery design section 13 marks shape-2 recovery as "undefined until P1-1 is answered". Recovery step R7 depends on P1-1. User-visible effect: a company configured "invoice-based, separate delivery" cannot post its sales.

**Options.**
- **A. Confirm the reconciliation.** The invoice owns the single revenue entry, and the entry is dated at the transfer of control (normally the delivery date).
- **B. Literal D-471.** The entry is dated at invoice approval.
- **C. Take shape 2 out of Release 1.** Keep it unresolved. Companies that deliver before invoicing use delivery-based recognition, which is already approved (D-322, register line 356) and has its own design (S4d-5 and S4d-6).

**Accounting implications.**
- *A.*
  - Revenue and receivable fall in the period of delivery, even though the invoice is approved later.
  - Cost of sales follows revenue. This is the one IAS 2 fact actually read: "the carrying amount of sold inventory is recognised as an expense in the period in which the related revenue is recognised" (IAS 2 summary page; knowledge base entry P1-1; full text now read, entry S-2). So the cost-of-sales reclass journal of 5i is dated with the revenue.
  - Cross-period problem: when the delivery is in an earlier and already closed period, a journal dated there is refused by the period gate. Your direction P1-6 says closed periods are respected (D-472; D-476 line 454). The case therefore needs either an accrual (unbilled receivable) at delivery, which is exactly the delivery-based model, or a Pending state.
  - The derived pending check uses the DOCUMENT date (D-327, `docs/PHASE-3.13-S4D-IMPLEMENTATION-PLAN.md` line 10), so dating the entry at the delivery needs that derivation changed. This is a technical change, not a new rule.
  - Tax is an independent policy (D-322) and is unaffected.
  - Audit trail: one revenue journal, linked to the invoice and to the delivery.
- *B.*
  - Revenue is recognised when the invoice is approved. When delivery and invoice fall in different periods, revenue (and, through IAS 2, cost of sales) lands in the later period, although control passed earlier.
  - Between the two dates the issued cost sits in the clearing account KC (designed in `docs/PHASE-3.13-S4D3-COGS-CLEARING-DESIGN.md`, approved by D-336).
  - Under IFRS 15 this is a departure when the periods differ: para 31 ties recognition to the transfer of control, not to invoicing (text read 2026-12-08, knowledge base S-2 and OR-1).
- *C.* No new accounting. The configuration simply stays unsupported. Revenue at delivery is available through delivery-based recognition (unbilled receivable, then reconciliation at invoicing, D-350).

**Risks.**
- A: needs a reviewed design for the cross-period case and for the date derivation, so there is more work. Until then that case stays Pending, which is safe.
- B: reports revenue in the wrong period whenever invoices lag deliveries across a period end. That is a reporting-correctness risk, and it is hard to undo after posting, because posted records are never repaired automatically (P1-12/13).
- C: no integrity risk. You withdraw a configuration you approved on 2026-12-07; some users must change their setup.
- No option needs a migration: 5i is planned without one (`docs/PHASE-3.13-S4D3-5-IMPLEMENTATION-PLAN.md`, slice 5i heading).

**Dependencies.** None before it. OR-1 precedes 5i and recovery step R7. It is independent of OR-2.

**Recommended: A**, with the cross-period case (delivery in an earlier period than the invoice approval) kept Pending (fail-closed) in Release 1, and those companies directed to delivery-based recognition. This matches the evidence-based direction, avoids misdated revenue, and needs no new rule beyond your confirmation. The knowledge base and the LATEST package also recommend A, subject to independent accounting review and a qualified accountant for Syrian specifics (V-13).

**Owner needed: YES (confirmation only).** It reconciles two of your statements, and D-472 records it as your open confirmation: the knowledge-base escalation rule (section 1) and the `CLAUDE.md` escalation list. The IFRS 15 text now read supports A.

---

### OR-2. Rounding of partial deliveries and of the invoices that follow (V-12; D-353 M1; S4d-6 OQ-2 (a), OQ-2 (b), OQ-3)

> **Reassessment 2026-12-08 (D-472).** Class: CONF (rounding allocation inside approved rules); (iv) TECH. Evidence read: No rounding rule exists in IFRS 15, IAS 2, IAS 8 or IAS 21 (text search). IFRS 15 paras 73 and 74 cover allocation only. Your directions apply: D-472 P1-3 ("deterministic cumulative allocation with residual reconciliation where supported by the applicable accounting and tax policy"), D-350 Q1 ("Refuse unreconciled differences") and Q9 (residual to the final delivery, prevent over-allocation), D-351 (no invented gross/discount rule), D-471 P1-3 (Pending for internal development; V-12). How B meets D-350 Q9: each cumulative amount is round(total x cumulative quantity / ordered quantity), which is deterministic and proportional; the final part is the total minus everything allocated before, so the residual lands on the final delivery; and a cumulative amount never exceeds the total, so nothing is over-allocated. Option A meets Q9 too, so Q9 does not choose between them; the later D-472 wording "cumulative allocation" does, and it also answers the owner reservation D-353 recorded for the cumulative variant. Verified arithmetic, including the D-353 case that B still refuses (net 1 / -1 / 1): see knowledge base OR-2 (P1-3 updated accordingly). Resolution: OWNER-DIRECTION. Settled: (i) B, implemented after the team has pinned the A/B measurement in a test (the 168/399 figures are now MEASURED and pinned by `RevenueRoundingMeasurementTests` (2026-12-09, PR 650): A 399, B 168 (88 also refused by A, 80 refused only by B, so B is not a subset of A), C 0 (non-negativity only, split rule undesigned); B still refuses the D-353 example; the 168 figure is CONFIRMED. "Object only if you disagree" is NOT an approval to activate: the inert variant B exists, activation stays with S4d-8); (ii) A; (iii) A (D-350 Q1); (iv) A. (i) C is NOT adopted (it needs a new rule, D-351). Tax rounding: PENDING-EVIDENCE (request R-04). Negative non-final parts: FAIL-CLOSED. V-12 still needs the recovery path. Details: `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md` entry OR-2.

**Question.** When one order line is delivered or invoiced in several parts, how are the amounts of each part rounded so that no part is refused forever?

**Facts.**
- (i) Delivery revenue today is rounded per event from the line total (`round(G x e / Q)`). A NON-final delivery can then be refused (`accounting_residual_negative`). Because a delivered quantity is physical and cannot be redrafted, it stays Pending forever and blocks the close. Example from D-353 (`docs/DECISIONS.md` line 339): quantity 3, gross 2, discount 1, minor units 0. Delivery 1 takes the whole net of 1, and delivery 2 is refused. The exhaustive report counted 399 of 5,670 compositions in band 1 refused, all on non-final events (`docs/PHASE-3.13-S4D-6A-REACHABILITY-REPORT.md`, "Permanently Pending deliveries"). D-353 states that the cumulative variant "is a rounding-policy change to D-204 and goes to the OWNER".
- (ii) The unbilled balance is released at invoicing by cumulative rounding. This was built unwired as a team choice (D-375, line 358). The S4d-6 design marks it "YES owner" before S4d-8 (`docs/PHASE-3.13-S4D-6-DESIGN.md` line 96).
- (iii) When invoices and deliveries split a line differently, the invoice's own D-204 amount can differ by one minor unit from the amount released. Read literally, D-350 Q1 refuses that invoice, so it is permanently unapprovable (reachability report, "Reading" item 2; design line 96, OQ-2 (b)).
- (iv) OQ-3: an invoice can be approved only after its delivery's revenue journal is Posted. This is a change in working order and needs you only if billing must come first (design line 97).
- Your direction of 2026-12-07 (knowledge base entry P1-3) already speaks of "deterministic cumulative allocation with residual reconciliation where supported by the applicable accounting and tax policy". It says unresolved rounding stays Pending during internal development and that a verified recovery mechanism is required before final acceptance (V-12, `docs/VERIFICATION-BACKLOG.md` line 18). Which cumulative rule the product adopts was recorded as PENDING-EVIDENCE (same entry); updated 2026-12-08: the accounting side has no IFRS rounding rule and your cumulative wording selects B; the tax side stays PENDING-EVIDENCE.

**What it blocks.** Activation of delivery-based revenue (S4d-5b) and of the invoice reconciliation (S4d-6d, merged but inert), V-12, and S4d-8. User-visible effect: deliveries and invoices that happen to round badly stay "accounting pending" with no way out.

**Options.**
- **(i) Delivery revenue.**
  - A: keep per-event rounding (today). A refused delivery waits for a manual recovery operation (D-351 approved recovery in principle). Measured: 399 of 5,670 band-1 compositions refused, all on non-final deliveries (pinned in the reachability report).
  - B: cumulative rounding of gross and of discount separately, the D-353 variant: each delivery takes round(G x cumulative quantity / Q) minus what earlier deliveries took, and the same for the discount. The final delivery is always exact. **This REDUCES but does NOT eliminate refusals.** Gross and discount are rounded independently, so a non-final delivery can still get a negative net. In D-353's own example (quantity 3, gross 2, discount 1, minor units 0), delivery 1 takes gross 1 and discount 0, then delivery 2 takes gross 0 and discount 1, a net of -1, and it is still refused. The independent reviewer of PR 630 counted 168 of 5,670 band-1 compositions still refused, against 399 under A. That figure is the reviewer's scratch arithmetic (round half up) and is NOT VERIFIED by the product planner or a pinned test.
  - C: cumulative rounding of the NET, plus a defined rule that splits each part's net into gross and discount. By arithmetic, a cumulative rounding of a non-negative net never gives a negative part (not pinned by a test). However, the split rule is a new presentation-rounding rule of the kind D-351 deferred ("do not silently invent a gross rounding or discount adjustment rule"). It would need a written design, independent accounting review and your approval. Nothing is designed yet.
- **(ii) Unbilled release.** A: confirm cumulative release (as built). B: per-link release. The report shows per-link can release more than was recognised (qty 5, net 3: four 1-unit links release 4), so B is not offered as safe.
- **(iii) One-minor-unit mismatch.** A: refuse (literal Q1); the document waits for the recovery path. B: accept the difference through a defined rule that carries it to the final link, where both sides are exact by construction. This needs a written design and review; nothing is designed yet.
- **(iv) OQ-3.** A: keep "post the delivery journal before invoicing". B: allow invoicing first, which needs a new design.

**Accounting implications.**
- Totals per order line are identical under every option: the sum of the parts always equals the approved total (D-204, D-350, P1-3). Only the split between parts and periods differs, by at most one minor unit per part.
- (i) B and C move at most one minor unit of each amount between partial deliveries compared with A. If the deliveries fall in different periods, revenue moves between periods by that amount. The knowledge base gives the net-only 100.00 → 33.33 / 33.34 / 33.33 example (knowledge base entry P1-3). That example has no discount, so it does not show the gross/discount problem of B.
- (i) C additionally changes how gross and discount are presented per delivery (a D-351 matter). The net and the line totals are unchanged.
- (ii) A never releases more than was recognised (invariant I2) and is exact at the final link.
- (iii) B leaves a temporary one-minor-unit difference between receivable and unbilled receivable, which disappears at the final link. A leaves the invoice unapprovable.
- Tax rounding is NOT covered: tax stays refused until S4d-7, and the tax rounding rule is PENDING-EVIDENCE (P1-10, knowledge base entry P1-10).
- Audit trail: every allocation is deterministic and recomputable from the sealed snapshots.

**Risks.**
- (i) A: permanent Pending documents that block the period close until recovery exists. That is safe but operationally heavy.
- (i) B: a code change to an already merged pure planner, reversible until activation. Some non-final deliveries are still refused, so the recovery path (OR-3) is still needed.
- (i) C: a new rounding rule that needs design and review before any code. If it turns out wrong after activation, posted parts cannot be repaired automatically (P1-12/13).
- (iii) B: a new rule that needs design and independent accounting review.
- No migration is needed for (i), (ii) or (iv). For (iii) B: NOT VERIFIED.

**Dependencies.** OR-2 precedes S4d-5b activation and S4d-8. It is independent of OR-1. OR-3 handles whatever stays Pending.

**Recommended.**
- **(i):** first have the team pin the measurement of A, B and C in a test (the B figure above is unverified). On today's evidence the preparing agent's provisional preference is **B**: it fits your 2026-12-07 wording "cumulative allocation", reduces refusals, and adds no new gross/discount rule. The deliveries it still refuses stay Pending and are handled under OR-3. **C** is the only option that would remove the refusals, but it is a new rule, so it is for later and only after a reviewed design.
- **(ii) A.** For the unbilled release of a net amount, the reachability report does show that cumulative rounding never over-releases and is exact at the final link.
- **(iii) A** for Release 1 (with recovery per OR-3), with B recorded as a later enhancement.
- **(iv) A.**
- **Honest consequence:** no option available today removes every permanently Pending partial delivery. V-12 therefore still needs the recovery mechanism, whichever option you choose.

**Owner needed: NO (revised 2026-12-08).** D-353 had classified (i) B as a change to D-204 for the owner. Your later direction D-472 P1-3 ("deterministic cumulative allocation with residual reconciliation") supplies that answer. (ii) is the same direction. (iii) A is D-350 Q1 verbatim ("Refuse unreconciled differences"). (i) C stays excluded, because it would change D-351. Object if you meant something else.

---

### OR-3. S4d-8 Q1: an approved, stock-issued document whose amount cannot be posted exactly

> **Reassessment 2026-12-08 (D-472).** Class: CONF (D-351 territory). Evidence read: No read source sets a gross/discount split rounding rule. D-351 (your words): "fail closed for inexact amounts ... Do not silently invent a gross rounding or discount adjustment rule". Option C is excluded on evidence: cost expensed with no revenue contradicts IFRS 15 para 31 and IAS 2 para 34. Resolution: FAIL-CLOSED (A) under D-351. Nothing for you to answer for Release 1 internal development. Option B comes back to you only with a written design, as part of the V-12 acceptance item. Details: `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md` entry OR-3.

**Question.** What may be done with an approved document that has already moved stock but cannot be posted? Either its amounts cannot be represented exactly in minor units (D-351), or a delivery was refused by rounding. Source: `docs/PHASE-3.13-S4D-8-RECOVERY-DESIGN.md` lines 179-181.

**What it blocks.** The scope of recovery slice R5, and whether a migration is needed (line 165). User-visible effect: such a document blocks the period close.

**Options.**
- **A.** Nothing in Release 1. The document stays Pending and blocks the close. D-351 is kept exactly: no rounding rule.
- **B.** (Future) an audited, permissioned operation in which an authorized accountant chooses only the gross/discount split. The receivable equals the sealed total; net and tax equal the sealed snapshot. Separation of duties applies.
- **C.** "Resolve without revenue": record a decision and post no journal.

**Accounting implications.**
- A: no entry, so revenue and receivable for that sale are missing until resolved, and the period cannot be closed. The close protection makes the gap visible rather than hidden.
- B: a journal whose receivable, net and tax are exact, with only the presentation split chosen by a person. This is per-document manual rounding of the kind D-351 deferred, so it would be a D-351 policy change.
- C: an issued sale is left unrecognised (cost moved, no revenue). That misstates the result and is not recommended by the design.

**Risks.**
- A: operational. A company could be stuck at period end, and the only remedy would be a later product change.
- B: needs a new design and a stored resolution record, which is a new migration (D-351: "any migration it needs needs its own explicit migration approval"; design line 165).
- C: misstatement and audit risk.

**Dependencies.** OR-2 reduces how often this happens. R5 depends on Q1 and Q2.

**Recommended: A** for Release 1, with B recorded as the future enhancement that D-351 already names. This is the design's recommendation (line 181). OR-2 (i) B reduces but does not remove refused deliveries (reviewer sketch: 168 of 5,670 band-1 cases still refused, NOT VERIFIED by a pinned test), so class B delivery cases remain alongside inexact snapshots.

**Owner needed: NO for Release 1 (revised 2026-12-08).** A is your D-351 applied literally. Option B comes back to you with a design (V-12).

---

### OR-4. S4d-8 Q2: may recovery cancel an approved document that issued stock?

> **Reassessment 2026-12-08 (D-472).** Class: BIZ. Evidence read: Your direction P1-7 (no generic cancellation of inventory-generated journals; controlled source-document workflows) and O-3 returns (D-336). Commercial Law 33/2007 Art. 17 (books without erasure). IAS 2 para 34. Resolution: OWNER-DIRECTION: A. Option B would be a new business workflow and needs you only if you want it. Details: `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md` entry OR-4.

**Options** (design lines 182-183).
- **A. No.** Cancel stays refused (`document_has_effects`). Correction goes through a return or credit document, a business workflow outside this design.
- **B. Yes, for class B documents only.** Cancellation reverses the stock issue and the journals, with a mandatory reason and separation of duties.

**Accounting implications.**
- A: the original stays as issued, and the correction is a new dated document. This matches your direction P1-7 (no generic edit or cancellation of inventory-generated journals; controlled source-document workflows, knowledge base entry P1-7). It also matches the dated-correction principle of Commercial Law 33/2007 Art. 17 (books without erasure; knowledge base entry L-1; evidence read, not reviewed).
- B: voids the official number and reverses stock and cost. The stock-reversal semantics for commercial documents are NOT VERIFIED (design line 197).

**Risks.**
- A: none to integrity. Returns are not built yet (S4f/S3f; O-3 decided, D-336), so the remedy arrives later.
- B: reverses posted inventory history; it is more complex and needs a new business workflow.

**Recommended: A.** **Owner needed: NO (revised 2026-12-08)** for A, which follows your P1-7 and O-3. YES only if you want the new workflow B.

---

### OR-5. S4d-8 Q10: mapping version for a recovered revenue

> **Reassessment 2026-12-08 (D-472).** Class: CONF (account mapping). Evidence read: No standard governs which configuration version maps a late journal. IAS 8 para 13 (consistency) concerns policies, not account codes. D-473 explicitly leaves Q10 open. Resolution: FAIL-CLOSED (A, refuse on mismatch; no rule invented). Your input is optional and not blocking: choose B only if recovery across a mapping change must work in Release 1. Details: `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md` entry OR-5.

**Question.** When the cost-of-sales leg was drafted under an older accounting-mapping version and the revenue is recovered after a newer version was approved, which version governs (design line 192)?

**Options.**
- **A.** Refuse on mismatch (as adopted fail-closed in design 5.2 step 5).
- **B.** The recorded version of the cost-of-sales leg governs.
- **C.** The current version governs and the mismatch is recorded.

**Accounting implications.**
- A: no journal until the configuration is consistent. The document can stay Pending forever if the old mapping cannot be restored.
- B: revenue posts to the accounts that were valid when the sale happened, consistent with the cost-of-sales leg. D-473 already chose "recorded version" for re-creating a cancelled COGS journal (line 445), and the approved clearing design says "using the recorded version and K of the event" (`docs/PHASE-3.13-S4D3-COGS-CLEARING-DESIGN.md` line 65, approved by D-336). D-473 states explicitly that it does NOT answer Q10 for revenue.
- C: revenue and cost of sales of one sale may land on accounts from different configurations.

**Risks.** A: permanent Pending. B: small, mirrors D-473. C: inconsistent account pairing.

**Recommended.** The design recommends A for Release 1 (no rule invented). The preparing agent notes that B matches D-473 and the approved "recorded version" principle for the COGS leg; if you prefer consistency with D-473, choose B. **Owner needed: NO for Release 1 (revised 2026-12-08).** A invents no rule and fails closed. Choosing B is optional and not blocking.

---

### OR-6. S4d-8 Q3: corrected revenue after a Reversed revenue journal

> **Reassessment 2026-12-08 (D-472).** Class: TECH. Evidence read: IAS 8 paras 41 and 42 (errors are corrected; material prior-period errors are restated in the statements) and Commercial Law Art. 17 are consistent with a separate dated correcting entry. Resolution: TEAM (status quo D-327, independent review). Details: `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md` entry OR-6.

**Options** (line 184).
- **A. No new attempt.** The correction is a separate manual entry. A reversed journal keeps its key (D-327); this is today's behaviour.
- **B. Allow a new attempt under a new key suffix.** This changes D-327 and the key scheme.

**Implications.** A: unchanged rules. B: changes an approved design rule (D-327) and adds a duplicate-revenue risk that must be guarded against.

**Recommended: A.** **Owner needed: NO** for A, which is the status quo under D-327; the team records it under D-048 with independent review. YES only if you want B.

---

### OR-7. S4d-8 Q4: recovery permissions

> **Reassessment 2026-12-08 (D-472).** Class: SEC. Evidence read: No accounting source applies (permission and separation-of-duties policy). Resolution: ESCALATE (security authorization). Details: `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md` entry OR-7.

**Options** (line 185).
- **A.** New catalog-only codes `company.commercialaccounting.recover` and `...resolve`, held by no preset. An approver may not resolve their own document.
- **B.** Reuse `...approve`.
- **C.** One code plus four-eyes through the approval framework.

**Implications.**
- No posting effect.
- Security: A keeps duties separate.
- No migration: permissions are code-catalog entries (register line 433, fact corrected 2026-12-05).

**Recommended: A.** **Owner needed: YES (a confirmation).** The design puts Q4 among the questions for the owner and says "the owner confirms the names" (recovery design line 185). Option A also contains a separation-of-duties identity rule (an approver may not resolve their own document). That is the same kind of rule as OR-14, which goes to you. The naming follows your P1-2 pattern (D-471: catalog-only code, no preset), so a one-line confirmation suffices. Sequence: answer OR-7 together with OR-14 (and P3-10 SoD-1) so that the identity rules agree. R3 can be built with the codes but cannot be activated before the confirmation. These codes will be as unobtainable as the others until OR-16 is answered.

---

### OR-8. S4d-8 Q5, Q8, Q9 (technical)

> **Reassessment 2026-12-08 (D-472).** Class: TECH. Evidence read: Not a source question; Q9 follows D-348 (2). Resolution: TEAM. Details: `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md` entry OR-8.

- **Q5:** keep refusing the approval when a configuration problem also leaves the COGS account unresolvable.
- **Q8:** compute the pending reason on demand, with no storage.
- **Q9:** the recovered journal's creator stays the approver, as decided in D-348 (2), and the recovering person is recorded in the audit.

Source: design lines 186, 189 and 191. **Owner needed: NO**: these are technical choices or follow an approved decision. The team settles them with independent review.

---

### OR-9. Standing rule for additive migrations (P3-6), and the S4d-5b wording

> **Reassessment 2026-12-08 (D-472).** Class: SEC (database-safeguard governance). Evidence read: Not a source question. Resolution: ESCALATE. Details: `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md` entry OR-9.

**Question.** May additive company migrations inside an approved, reviewed design proceed under a standing two-class framework, instead of one owner authorization each? (`docs/OWNER-DECISION-PACKAGE-LATEST.md` line 76.)

**Why 3.13 needs it now.** D-354 authorizes only the listed S4d-6 and S4d3-5 migrations (`docs/DECISIONS.md` line 340). Every other 3.13 migration still needs its own approval: S4d-7 (`docs/PHASE-3.13-S4D-IMPLEMENTATION-PLAN.md` line 35), any recovery record (D-351), the S5b cost snapshot (OR-13) and the 0055/0058 gap guard (OR-15). The register also says S4d-5b's migration goes "under the D-354 ledger with its own authorization" (line 521). That wording can be read either as "recorded individually under D-354" or as "a fresh owner approval": NOT VERIFIED which one was meant.

**Options.**
- **A. Status quo**: one authorization each.
- **B. Two classes.** Class A (non-accounting additive objects, entered in the migration ledger and independently reviewed) proceeds. Class B (accounting, security, permission, audit and guard functions) always needs you.
- **C. Broad authorization** (not recommended by the package).

**Implications.**
- No direct accounting effect. Class B keeps every accounting-relevant migration with you.
- Database safety is unchanged in all options: one migration PR at a time, independent database-safety review, migration tests and the loader's refusal of DROP.

**Risks.**
- A: many small questions, and an idle migration slot.
- B: you must trust the classification. Each classification is recorded in the ledger and reviewed.
- C: too wide.

**Recommended: B**, and please state that the S4d-5b wording means "recorded individually under D-354" (it concerns the recognized-amount records that D-354 lists). **Owner needed: YES** (governance; it changes a gate). Note: under B, the S4d-7 confirmation table, the recovery record and the 0055/0058 guard would still be Class B, so you would still decide them.

---

### OR-10. S4d-7 tax wiring: migration authorization and the second guard replacement

> **Reassessment 2026-12-08 (D-472).** Class: SEC (migration, protected guard) plus tax policy. Evidence read: IFRS 15 para 47: the transaction price excludes "amounts collected on behalf of third parties (for example, some sales taxes)", so output tax is a liability. IAS 2 para 11: recoverable taxes are excluded from inventory cost. No Syrian indirect-tax law was read (Income Tax Law 24/2003 does not cover it). Resolution: ESCALATE (authorizations). Syrian tax applicability and rounding: PENDING-EVIDENCE (R-04). Taxed documents: FAIL-CLOSED until then. Details: `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md` entry OR-10.

**Facts.**
- Your OQ-4 answer exists. Each tax trigger is a company-specific capability that needs an audited confirmation by an authorized accounting administrator, and is never enabled globally (`docs/OWNER-DECISIONS-2026-12-02.md` line 17; D-336).
- S4d-7 needs ONE additive migration: the confirmation record plus a guard change (plan line 35, "separate approval"). D-354 does not cover it.
- The database refusal of taxed mapping lines is raised inside the same protected function as the COGS refusal. Migration 0049 line 268 has `tax_scenario_unsupported` and line 278 has `cogs_clearing_not_supported`, both in `f_8b49ace7` (line 260). Lifting either one means replacing that function through the allowlist procedure (`docs/DEVELOPMENT.md` lines 91 and 98; `docs/PHASE-3.13-S4D3-5-IMPLEMENTATION-PLAN.md` line 15).
- D-471 P1-4 covers only slice 5k. The 5k body keeps the tax check "byte for byte identical" (plan line 79), so S4d-7 needs a second, separate replacement request.

**Options.**
- **A.** Authorize the S4d-7 migration now, under the usual gates. Acknowledge that S4d-7 will bring its own body for `f_8b49ace7`, presented like 5k (exact body, line-by-line review, interim state and merge request together), sequenced AFTER 5k.
- **B.** One combined replacement that lifts both refusals in one body.
- **C.** Defer taxed sales documents beyond the first activation.

**Accounting implications.**
- Until S4d-7, every taxed sales document stays Pending (Q7, plan line 68). Only untaxed or explicitly zero-rated, exempt or not-applicable documents can post. P1-9 also requires explicit categories (OR-19).
- With S4d-7, output tax is posted per the confirmed trigger, and each invoice is reconciled with `JudgeReconciliation`.
- The tax rounding rule is PENDING-EVIDENCE (P1-10), and Syrian tax applicability is NOT VERIFIED (knowledge base F-1, V-13).

**Risks.**
- Loosening a guard cannot be undone except through another allowlist procedure (plan line 79). Two sequenced replacements (A) keep each review small.
- B couples two independent features in one irreversible change.
- C keeps most real sales Pending.

**Dependencies.** Shares the one-migration slot. After OR-9; after 5k (OR-11) for the guard part; after OR-19 for refusing missing tax rules.

**Recommended: A.** **Owner needed: YES** (a migration outside D-354, a protected safeguard change, and tax policy).

---

### OR-11. Slice 5k: the `f_8b49ace7` replacement (already decided procedure)

> **Reassessment 2026-12-08 (D-472).** Class: SEC (protected guard). Evidence read: IAS 2 para 34 supports reclassifying cost to the revenue period without duplicating it. Resolution: OWNER-DIRECTION (D-471 P1-4 procedure). Nothing to answer now. Details: `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md` entry OR-11.

**Fact.** D-471 P1-4 (line 443): no advance authorization. When 5k is ready, the exact body, an independent line-by-line review, the interim safety state and the merge request are presented together. The plan's lift conditions (section 4, line 82) allow 5k without 5i, provided shape-2 types stay refused (condition 3).

**What the team does now.** Build 5k on a branch and obtain the database-safety and line-by-line reviews, then present it. There is **no question for you today**; you will be asked once, with the body.

**Accounting implication of the later answer.** A COGS account that differs from the stock issue counter becomes possible. The cost is reclassified atomically, never duplicated (D-322 S4-2; D-336).

**Risk.** Irreversible loosening; mitigated by the procedure.

**Owner needed:** YES at presentation only.

---

### OR-12. S5b Q9: does a below-minimum margin force an approval round?

> **Reassessment 2026-12-08 (D-472).** Class: BIZ (internal control). Evidence read: No accounting standard governs approval routing. SRS section 8 allows both readings. Resolution: ESCALATE (business workflow). Details: `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md` entry OR-12.

**Facts.**
- SRS section 8 (`docs/SRS.md` line 76) requires margin control with minimum limits "or an exceptional approval according to policy".
- The 3.13 plan (line 123) recommends: yes, with an explicit approval record citing the margin flag, never auto-approved.
- This was recorded as an agent default (D-057, line 62), not as your decision. The plan says it "may be answered later" (line 19).
- Q18 is decided (D-207): with a margin action of Block or RequireApproval, approval is refused when the cost is unavailable; under Warn the margin shows "NOT COMPUTED".

**Options.**
- **A.** Yes: a flagged line forces an approval round even if no policy matches.
- **B.** No: the configured approval policies alone decide.

**Implications.** No posting or valuation effect; this is an internal-control workflow. A gives stronger control but more approvals. B could let a below-minimum sale pass when no policy matches.

**Recommended: A.** **Owner needed: YES.** It is a business workflow, and the SRS wording allows both readings. Low urgency: S5b is the last slice.

---

### OR-13. S5b: cost source and cost snapshot

> **Reassessment 2026-12-08 (D-472).** Class: TECH (cost definition, configurable default) plus SEC (migration). Evidence read: IAS 2 para 25 and IFRS for SMEs 13.18 (FIFO or weighted average; the same formula for similar inventories). Using the costing engine's own formula cost keeps the margin consistent with the official valuation. Example: cost 1,000.00 / 110 = 9.0909..., price 12.00, margin 2.91 (24.24 percent). Resolution: ESCALATE for the migration only. The cost definition is the team default A. Details: `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md` entry OR-13.

**Facts.**
- Pricing still takes the unit cost from the caller. A document that seals a price must get the cost from the server (`docs/PHASE-3.11.md` line 62).
- The SRS requires cost to be kept as a historical snapshot on issued invoices (`docs/SRS.md` line 77), and costing is per item and per warehouse, FIFO or moving average (line 83).
- There is no S5b design yet.

**Options.**
- **A. (team default under the SRS)** The cost for margin is the costing engine's current unit cost of the item in the line's warehouse at approval. In direct mode, it is the actual issue cost known in the same transaction. The cost is sealed into the document snapshot. It is configurable and recorded in `docs/DECISIONS.md`.
- **B.** Last purchase price. This depends on the undecided P1-14, so it is not recommended.
- **C.** Margin shows "not computed" until a later phase.

**Accounting implications.** None on postings or valuation: margin is management information, and the official valuation stays the costing ledger. The stored cost snapshot is informational and auditable.

**Risks.** Storing the snapshot needs a migration (new columns), which is reversible only by adding more. Sealing at approval must not slow the approval transaction (a technical risk).

**Dependencies.** After OR-9 (classification of the migration) and OR-12.

**Recommended: A.** **Owner needed:** only for the migration (Class A under OR-9 B, otherwise one authorization). The cost definition is a configurable default where the SRS is silent (`CLAUDE.md`, Precedence), so the team decides it, and you only object if you disagree.

---

### OR-14. D-473: identity rule for re-creating a cancelled COGS journal

> **Reassessment 2026-12-08 (D-472).** Class: SEC. Evidence read: Not a source question. Resolution: ESCALATE (security). Details: `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md` entry OR-14.

**Fact.** D-473 (line 445) built re-creation with an independent permission held by nobody by default. It records that "NO identity rule between the original approver/poster and the re-creator is invented ... recorded for the owner, not blocking". This is the same family as P3-10 SoD-1 (exclude only the last editor or any editor; LATEST package line 80).

**Options.**
- **A.** The re-creator must differ from the document approver and from the poster of the cancelled journal.
- **B.** Permission separation only (today).
- **C.** A plus four-eyes approval of the re-created journal.

**Implications.** No figure changes; this is internal control only. A closes a self-correction path in which one person approves, cancels and re-creates the same journal. The audit trail records every step under all options.

**Risks.** A: more people are needed in small companies. B: a residual separation-of-duties gap. C: heavier.

**Recommended: A**, applied consistently with your SoD-1 answer. **Owner needed: YES** (security and control policy). It does not block development, but it should be settled before release.

---

### OR-15. Gap in guards 0055 and 0058 for reversal rows inserted directly in status 5 or 6

> **Reassessment 2026-12-08 (D-472).** Class: SEC (guard migration). Evidence read: Commercial Law Art. 17 supports the guarantee but says nothing about database privileges. Resolution: ESCALATE (guard migration). Details: `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md` entry OR-15.

**Fact.**
- The reversal-date triggers judge only rows in statuses 1 to 4. A direct database writer could insert an early-dated reversal row already in status 5 (Reversed) or 6 (Cancelled). See `docs/review-records/PR-595-review.md` line 8 (L-1) and `docs/review-records/PR-607-review.md` line 8.
- Exploiting this needs direct-insert privilege that already bypasses the posting gate. Status 6 rows have no ledger effect. Both reviews rated it Low.
- Recommendation recorded: a later additive migration that judges every INSERT of a reversal row regardless of status (`docs/review-records/PR-595-review.md` line 8, L-1 follow-up). `docs/RESTART-HANDOFF.md` line 27 lists it only as an open owner item ("a separate migration for the status 5/6 direct-insert gap of 0055/0058 (recommendation only)").

**Options.**
- **A.** One additive guard migration that judges every INSERT of a reversal row regardless of status (new trigger; no existing function replaced).
- **B.** Accept it and document it.

**Implications.** No effect on normal postings. A strengthens the audit-trail guarantee of P1-6 against direct writers.

**Risks.** A: any new guard is permanent, so it needs a narrow body and an accept test for legacy rows. B: residual theoretical gap.

**Recommended: A**, low priority, after the 3.13 migrations. **Owner needed: YES** (guard migration, Class B under OR-9).

---

### OR-16. P3-9: nobody can hold the commercial-accounting permissions

> **Reassessment 2026-12-08 (D-472).** Class: SEC. Evidence read: Not a source question. Resolution: ESCALATE (security). Details: `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md` entry OR-16.

**Fact.** Preset roles exclude whole feature families, including commercial accounting, purchasing, cash vouchers and transfers, and reconciliation. There is no roles editor, so even the bootstrap administrator cannot obtain these codes (LATEST package line 79).

**Options.**
- **A.** Keep fail-closed.
- **B.** Widen the Company Administrator preset (reviewed migration).
- **C.** A dedicated preset per family plus an offline grant command (the migration 0036 pattern).
- **D.** Change `CanGrant` (removes an escalation guard; not recommended).

**Implications.** No posting effect. Without B or C, the 3.13 and 3.14 accounting functions cannot be acceptance-tested with real roles.

**Risks.** B: broadens the administrator role. C: preset migrations (system database).

**Recommended: C** for the families accepted for Release 1. **Owner needed: YES** (security).

---

### OR-17. S4d-5b: is a new migration needed? (team)

> **Reassessment 2026-12-08 (D-472).** Class: TECH. Evidence read: Not a source question. Resolution: TEAM. Details: `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md` entry OR-17.

**Fact.** The S4d-6 design lists S4d-5b with migration "none": delivery revenue writes the kind-1 record of migration 0053, which is merged (`docs/PHASE-3.13-S4D-6-DESIGN.md` line 111). D-471 released the design on the original order-line terms (P1-3). Whether the order-line reference must be stored beyond 0053 is NOT VERIFIED.

**What the team does.** Write the 5b design and establish whether 0053 suffices. If a migration is needed, it is a recognized-amount record within D-354's list, handled per your OR-9 clarification.

**Owner needed: NO** (team, independent database-safety review), unless OR-9 says "fresh approval".

---

### OR-18. P1-5 rest: gifts and genuinely zero-value inbound goods (S3e)

> **Reassessment 2026-12-08 (D-472).** Class: MAND (inventory cost where IAS 2 applies). Evidence read: IAS 2 para 10 and para 11 ("The costs of purchase of inventories comprise the purchase price ... Trade discounts, rebates and other similar items are deducted"); IFRS for SMEs 13.6 (same). Nothing read covers inventory received without consideration. The Syrian tax view of free goods was NOT read. Resolution: PENDING-EVIDENCE for gifts and zero-value goods (refusal stays, FAIL-CLOSED; request R-08). Same-purchase bonus units: OWNER-DIRECTION (P1-5), supported by an inference from IAS 2 paras 10 and 11 (EVIDENCE READ; no text read names bonus units). The team designs 1,000.00 over 110 units = 9.0909... per unit, never rounded before multiplying. Details: `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md` entry OR-18.

**Fact.**
- Bonus goods of the same purchase: your direction applies. The total cost is spread over the total quantity; for example, 1,000 over 110 units = 9.0909... per unit (knowledge base entry P1-5).
- Gifts and genuinely zero-value goods are PENDING-EVIDENCE.
- The S3e refusal `receipt_amount_required` stays (D-422, line 407; knowledge base entry P1-5).

**Recommended.** The team designs the same-purchase bonus allocation under your direction. Gifts stay refused until the evidence and the V-13 professional validation exist. **Owner needed: NO now.** It needs evidence first, then possibly you, if sources conflict.

---

### OR-19. P1-9 and P1-10 inside 3.13

> **Reassessment 2026-12-08 (D-472).** Class: MAND (no invented tax) under your direction; the tax rounding rule depends on law. Evidence read: IFRS 15 para 47 (sales taxes collected for third parties are excluded from revenue). No Syrian indirect-tax text or rounding rule was read. Resolution: OWNER-DIRECTION (P1-9, P1-10). Tax rounding: PENDING-EVIDENCE (R-04). Mismatches: FAIL-CLOSED. Details: `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md` entry OR-19.

**Facts.**
- P1-9: a missing or expired required tax rule must be refused, not treated as zero tax (knowledge base entry P1-9). This means changing today's "untaxed" behaviour, and existing tests must be changed deliberately, with review.
- P1-10: the pricing engine governs the net amount; the tax rounding rule is PENDING-EVIDENCE, and mismatches are refused early (knowledge base entry P1-10).

**Recommended.** The team implements P1-9 before S4d-7, and P1-10 stays fail-closed. **Owner needed: NO** (your direction exists; this is implementation plus independent review).

---

## 4. Open items outside Phase 3.13 (they do not block 3.13; listed so nothing is missed)

| Id | Item | Class | Resolution (D-472, 2026-12-08) | Recommended / settled | Owner? | Source |
|---|---|---|---|---|---|---|
| OR-20 | P1-11 / OD-FIN-F: years with a foreign-currency base residual stay blocked until Phase 3.18 | MAND | ESCALATE (corrected after independent review M-1). D-459 records OD-FIN-F (owner confirmation of the interim policy) as still OPEN, and the LATEST package line 48 still asks "Confirm". EVIDENCE READ for the Phase 3.18 target rule: IAS 21 para 23(a) ("foreign currency monetary items shall be translated using the closing rate") and para 28 (exchange differences "recognised in profit or loss in the period in which they arise"); IFRS for SMEs 30.9 and 30.10. Not settled by that text: a base residual from per-line rounding at an unchanged rate (not an exchange difference) and applicability to non-IFRS Syrian entities (PENDING-EVIDENCE). Interim guard D-459 FAIL-CLOSED | A: confirm the interim guard; 3.18 implements retranslation of monetary items only (IAS 21 para 16) and designs the residual case | YES (confirmation only; the default already applies) | LATEST line 48; knowledge base OR-20 |
| OR-21 | P1-14: definition of informational "last purchase price" and "average cost as of a date" | BIZ | ESCALATE (D-319 versus OD-4). IAS 2 paras 25 and 36 cover only the official valuation; such columns must never feed statements | B, with C as fallback | YES (BIZ) | LATEST line 49; knowledge base OR-21 |
| OR-22 | P1-15: data migration and opening balances (12 topics) | BIZ | ESCALATE plus professional validation (PENDING-EVIDENCE) | accept recommendations; answer topics 6 and 8 separately | YES; blocks Phase 3.27 | LATEST line 50 |
| OR-23 | V-10 and V-11: independent approver identity; protection of workflow and verify files | SEC | ESCALATE | keep open and release-blocking; you ask Anthropic (P2-3) | YES (release only) | `docs/VERIFICATION-BACKLOG.md` lines 16-17 |
| OR-24 | V-13: professional validation by a qualified Syrian accountant; supply of the sources the agents could not read | validation | PENDING-EVIDENCE. The IFRS 15, IAS 8 and IAS 21 texts ARE now read (knowledge base S-2). What is still missing is listed in `docs/ACCOUNTING-EXTERNAL-RESEARCH-REQUESTS.md` (R-01 to R-09: Civil Code sale articles, Companies Law 29/2011, auditing-profession law, indirect-tax law and rounding, Ministry of Finance accounting rules, Commerce Ministry e-books instructions, Arabic IFRS terms, gift inventory, validation) | arrange before commercial Release 1 | YES (you arrange it) | `docs/VERIFICATION-BACKLOG.md` line 19 |

Standards status that matters for this report (revised 2026-12-08): the full texts of IFRS 15, IAS 2, IAS 8, IAS 21 and IFRS for SMEs (third edition) were read on `www.ifrs.org`, together with Syrian Commercial Law 33/2007 and Income Tax Law 24/2003 (WIPO Lex). On that evidence no decision is EVIDENCE-RESOLVED on its own: the texts are EVIDENCE READ. OR-1 and OR-20 are evidence-backed but stay with you as confirmations; the same-purchase bonus part of OR-18 is an inference from IAS 2 that rests on your direction P1-5. OR-2, OR-4 and OR-19 follow your existing directions, and the read texts do not contradict them. Nothing is independently reviewed yet, and nothing is professionally validated. Whether IFRS applies to an unlisted Syrian entity stays UNRESOLVED (knowledge base F-1; requests R-02 and R-03), so every IFRS-based conclusion holds for entities that apply IFRS and, for the others, holds only as accepted professional practice.

---

## 5. Already decided: please do not re-ask

| Item | Answer | Source |
|---|---|---|
| P1-1 (invoice carries revenue, shape 2) | A, 2026-12-07; date reconciliation = OR-1 | D-471, `docs/DECISIONS.md` line 443 |
| P1-2 (re-creation permission) | A, catalog-only `company.commercialaccounting.recreate`, no preset; built | D-471, D-473 |
| P1-3 (original order-line terms; rounding fail-closed for internal development; V-12 before acceptance) | A | D-471; V-12 |
| P1-4 / OQ-A (guard `f_8b49ace7`) | No advance authorization; present when 5k is ready | D-471; plan line 92 |
| P1-5 to P1-10, P1-12, P1-13 | Owner direction or closed, 2026-12-07 | D-472; LATEST lines 29-35 |
| OWNER-S4D-6-ZERO-VALUE | Option 2: zero-value events recorded without a journal | register lines 425, 429 |
| OWNER-2026-12-01-S4 (S4-1 revenue triggers, S4-2 COGS mapping, S4-3 discount presentation) | Decided | D-322; register line 356 |
| O-2, O-3, O-5 (returns cost, captions) | O2-yes, O3-A, O5-A | D-336, D-357; register line 420 |
| S4d plan Q1, Q9, Q10; gross representability | Approved | D-350, D-351 |
| S4d0 OQ-1, 2, 3, 5, 6; OQ-4 as a company-specific audited confirmation | Approved | D-336; `docs/OWNER-DECISIONS-2026-12-02.md` line 17 |
| Migrations of S4d-6 and S4d3-5 (scoped advance authorization) | Approved; 0050 to 0053 merged | D-354 |
| SHORT-CLOSE-READINGS | Q1 = A (whole remainder only), Q2 = A (closer differs from submitter and approver); implementation is team work | D-313; register line 365 |
| OWNER-REVIEW-3.15 (Q-P1 to Q-P13) | Answered; Block B waits only for the 3.13 tracks | D-313; register line 366 |
| 3.13 Q2, Q3, Q4/Q5, Q6, Q12, Q16, Q17, Q18 | Decided 2026-11-21 | D-200 to D-207 |
| 3.13 Q10 (screens) | Shared screens (S6) | D-079 |
| Reversal never dated before its original (P1-6 rule R3) | Implemented (migration 0058) | D-476 |

## 6. NOT VERIFIED in this report

1. That every prerequisite of 5k (plan section 4, conditions 1 to 6) holds on `main`. Merged PRs were read through REST, but the conditions were not re-checked one by one.
2. The intended meaning of "with its own authorization" for the S4d-5b migration (register line 521), and whether 5b needs a migration at all.
3. The final numbering: S4a uses 0063 (D-490, PR 629 merged); 0064 onward for 3.13 holds only if no other migration PR merges first.
4. Any Syrian Civil Code, Companies Law or indirect-tax text (requests R-01 to R-05). The IFRS 15, IAS 2, IAS 8 and IAS 21 texts were read on 2026-12-08 (knowledge base S-2); the earlier statement that none was readable is withdrawn.
5. The full list of the 11 not-started 3.13 sub-slices named in `tools/roadmap/phases.js`. Only the owner-blocked ones are covered here.
6. The reviewer's figure of 168 of 5,670 band-1 deliveries still refused under cumulative gross/discount rounding (OR-2): scratch arithmetic, not the product planner and not a pinned test.
7. Sources NOT VERIFIED by the independent documentation review of 2026-12-08: the IAS 12, IAS 37 and IFRS 18 texts (used only to say they are not relevant), IFRS 15 paras B79 and B81, the IFRS for SMEs Section 10 paragraphs, the F-1 Syria profile, and the WIPO pages of the 2015 and 2020 amendments and of the executive instructions. The other quotations were re-fetched by that review and found accurate.
