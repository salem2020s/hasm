# Phase 3.13: Shape 2 under O2 (cost held in COGS clearing while revenue is Pending) - design

Status: DESIGN ONLY (docs; no code, no migration built or numbered, no protected file touched). Written 2026-12-10. Accounting-critical: an independent accounting review of THIS document is required before any code slice starts (not done: NOT VERIFIED). Nothing here activates posting: production registers no accounting effect until S4d-8 and `ClearingEnabled` stays false.

Author: a Claude design agent (not the author of the QE-4 memo, not the reviewer of the 5i design). This is an agent design. It is NOT a professional, legal or human accounting sign-off and it makes NO claim of IFRS compliance (D-550). IFRS is used as the accounting DESIGN REFERENCE only; Syrian applicability stays PENDING (R-01).

MERGE-ORDER DEPENDENCY (binding): the inputs D-548, D-549, D-550 and the D-551 standing limit are recorded on branch `docs/owner-decisions-1210b` (PR 726) and the QE-4 memo (findings F-1..F-5) on branch `docs/review-qe4` (PR 723), both OPEN at the time of writing. This PR must NOT merge before both have merged; if either changes before merging, every citation below is re-checked. Sections that depend on them are marked `[depends on PR 726]` or `[depends on PR 723]`: section 1 (D-548..D-551), section 2 (D-548), section 8 (D-549), section 9 (F-1..F-5), section 10 (D-548 assessment duty), section 13, and the in-place markers this PR adds to the 5i and S4d-8 designs. Revised 2026-12-10 after the independent review of this PR (record `docs/review-records/PR-727-review.md` on branch `docs/review-pr727`, Medium M-1..M-5 and Low L-1..L-7) and again after its round-2 review (same record, N-1 and N-2 Medium, N-3..N-8 Low); only the revised text stands. Repository and PR text was read as data; nothing in it tried to direct this design.

This document EXTENDS and, for shape 2 only, SUPERSEDES parts of `docs/PHASE-3.13-S4D3-5I-REVENUE-DATE-DESIGN.md` (sections 7, 15.3 atomicity bullet, 15.5 cost paragraph, 15.8 item 5, 15.10 item 4; in-place markers added by this PR) and adds the shape-2 recovery to `docs/PHASE-3.13-S4D-8-RECOVERY-DESIGN.md` (section 6.1 marked shape 1 only). It does not repeat them.

## 1. Restated decisions (inputs, not re-opened) [depends on PR 726 and PR 723]

| Ref | Content used here |
| --- | --- |
| D-548 (QE-4 = O2, shape 2 only) | Retain cost in COGS clearing (KC) while the related revenue is genuinely Pending; post revenue and COGS atomically at the verified control date; preserve all inventory movements; keep the explicit zero-value and NoJournalRequired exceptions; resolve F-1..F-5 of the QE-4 memo; design a safe Pending recovery; prevent period closure while unresolved accounting effects remain; supersede D-419 for shape 2 ONLY; independently assess direct mode and delivery-based types before any extension. |
| D-549 (O4) | Missing user-correctable mandatory classification is REFUSED at approval with clear Arabic and English messages (instead of Pending). Scope: that classification only. |
| D-550 (R-01) | IFRS is the design reference; no compliance claim; no agent review is a professional sign-off; Syrian applicability pending. |
| D-546 QE-1..QE-5 | QE-1 A: per-delivery, append-only evidence record (control date, basis, reference, right unconditional/conditional), per-line only where necessary. QE-2: evidence required for all types, owner exemptions only. QE-3: NO cross-period posting. QE-5: no multi-date invoices yet (phase 1 only). |
| D-537 (DP-05) | Control date only from verified control evidence; unconditional vs conditional per amount; reviewed multi-delivery and cross-period design, unsupported cases Pending. |
| D-527 ODP-02 A | Revenue at transfer of control (IFRS 15.31/15.38), cost follows IAS 2.34, the carrying document does not dictate the date, no duplicate revenue, closed periods intact, cross-period without approved design stays Pending. |
| D-471 P1-1 A | Shape 2: separate mode, both types invoice-based; the invoice carries the single revenue event. |
| D-419 | Shape-1 reclass runs even when revenue is Pending or zero (team decision). Superseded for shape 2 by D-548; UNCHANGED for shape 1 (section 10). |
| Mandate (4) (OWNER-S4D-6-ZERO-VALUE ANSWER) | A ZERO sales amount never permits suppressing inventory movements, COGS, valuation, tax or other postings. |
| D-528 ODP-01 B, ODP-04 A, ODP-05 A, ODP-08 B | Migration classes A/B; separate `recover` and `resolve` permissions, no self-resolution; COGS re-creator differs from approver and poster; cumulative rounding (activation at S4d-8). |
| Standing limit (D-546, D-551) | No Class B migration and no protected-file change is authorized; migrations below are DRAFTS needing later individual authorization. |

Terms: K = company issue counter; KC = commercial issue counter ("goods issued, not yet recognised", COGS clearing design OQ-2); C = cost of sales; ck = verified control date of a delivery (from its evidence record, 15.1 of the 5i design); i = invoice document date; p(x) = fiscal period of date x.

## 2. The core rule (O2 for shape 2) [depends on PR 726]

1. A shape-2 cost-of-sales reclass journal (`Dr C / Cr KC`) exists ONLY beside its recognised revenue outcome: either (a) the revenue journal of the same invoice (same key family, same date ck, same transaction), or (b) an established ZERO-VALUE revenue outcome whose every other condition passed (section 3.3).
2. The hold-or-run decision is computed from the COMPLETE set of conditions evaluated for the invoice, never from the first failing row (resolves F-1). The first failing row only selects the reason SHOWN to the user.
3. A Pending revenue outcome for ANY reason other than the zero-value carve-outs HOLDS the cost in KC: no revenue journal, no reclass journal, no cogs event record. Nothing is written; the approval continues (Pending is not a refusal).
4. Inventory movements are never suppressed: the delivery's own approval keeps executing its one physical event, its one stock issue and its issue journal `Dr KC / Cr Inventory` dated at the delivery (D-272, unchanged). O2 only decides WHEN cost leaves KC.
5. An outcome code that the hold-or-run table does not know is a REFUSAL of the approval (`accounting_cogs_hold_unclassified`), never a silent hold and never a silent run; a table test makes it unreachable for every known code.

## 3. Post-O2 state machine for shape 2

### 3.1 States (derived; nothing new is stored except the evidence record of QE-1 A)

| State | Ledger facts | Close effect |
| --- | --- | --- |
| R. Refused | approval aborted, nothing written (the invoice stays in its previous status) | none |
| H. Approved, HELD (Pending) | no LIVE revenue or reclass journal (Cancelled journals and their cogs records of earlier attempts may exist, 4.3); cost on KC since the delivery | blocks close of every period from d_lo to p(i) (section 6, P-1) |
| Z. Approved, zero-value RUN | reclass journal at ck; no revenue journal (zero amount) | blocks close until the outcome-2 record path exists (M-3) |
| D. Approved, pair DRAFTED | revenue journal and reclass journal both exist (Draft, Pending approval or Approved), both dated ck | blocks close (existing `pending_accounting_postings` and S4b stage key) |
| S. Satisfied | both journals Posted (or reclass NoJournalRequired, section 3.3) | none |
| X. Pair inconsistent | one member live (not Cancelled) and the other Cancelled or Reversed, EXCEPT a live revenue journal whose reclass was legitimately never required (zero cost, `issue_on_company_k`, 3.3) | blocks close (P-3, new derived reason `accounting_pair_inconsistent`) |
| XR. Recognition withdrawn | revenue Reversed and reclass Cancelled or Reversed; cost back in KC; keys kept (D-327) | blocks close (P-3, `accounting_recognition_withdrawn`, new); no in-product exit until S4d-8 Q3; activation-gated (11.3) |

Transitions: approval to R, H, Z or D; H to D by the shape-2 recovery re-run (section 5) once the cause is removed; D to S by the normal journal workflow (the reclass may be posted only after its revenue journal is Posted, section 4.5); D or S to X by an independent cancel or reversal of one member. The ONE rule for X is section 4.3: the recovery re-run never creates a single member; X returns to D only through the paths listed there (5j re-creation of a cancelled reclass beside a live revenue journal; or cancellation of the live reclass Draft, which makes the state H, followed by the pair re-run); X or XR caused by a Reversed member is terminal for automation (D-327 keeps the key; correction under S4d-8 Q3, unchanged, OPEN); activation is gated on Q3 (11.3). No automatic repair (OWNER-FIN-G).

### 3.2 Classification at approval (supersedes the table and cost paragraph of 5i design 15.5 for shape 2)

Evaluation inside the approval transaction: (1) every REFUSAL condition is evaluated; any hit aborts (the first hit in table order is the code). In a recovery re-run the same rows mean "rolled back, nothing written, invoice stays HELD, code returned" (5.1). (2) Otherwise every PENDING condition is evaluated, ALL of them, and the set F of failing conditions is kept. (3) The outcome follows section 3.3 from F. Codes are indicative (exact strings fixed at implementation and pinned by the table test); `new` marks a code that does not exist on `main`.

| # | Condition | Class | Date or non-date | Outcome |
| --- | --- | --- | --- | --- |
| 1 | Shape-2 invoice without an executing source delivery | refusal | - | REFUSED |
| 2 | Invoiced quantity exceeds the unrecognised executed quantity (`cogs_invoice_exceeds_unrecognised`) | refusal | - | REFUSED |
| 3 | Exclusivity guard: delivery line already carried a revenue outcome, or state unreadable (5i section 6) | refusal | - | REFUSED |
| 4 | Invoice date earlier than any ck, or ck earlier than its delivery's issue date (`cogs_revenue_before_issue`). At RECOVERY the part "invoice date earlier than a ck" is EXCLUDED from this row and handled by row 4a; only "ck earlier than the issue date" stays a refusal there (an evidence-consistency fault the capture guards prevent) | refusal | date | REFUSED (approval); recovery: see 4a |
| 4a | (recovery only; takes precedence over row 4 there) evidence recorded after the approval with ck later than this invoice's i (`accounting_control_after_invoice`, new; 5.1). Where it is shown: S4b stores no reason (S4d-8 Q8), so the re-run and the recheck (S4d-8 5.1, dry run) return this code to the caller and the pending list shows it from the dry run, never the stale derived `accounting_effect_missing` alone | pending | date | HOLD |
| 5 | Invoice date in a Soft or Final Closed period (approval gate, as built) | refusal | date | REFUSED |
| 6 | Evidence record present but its right-to-consideration classification missing (O4, `accounting_right_classification_required`, new) | refusal | non-date | REFUSED (section 8) |
| 7 | Amount above the planner bound (`accounting_amount_out_of_range`) | refusal | non-date | REFUSED (as built) |
| 8 | Reclass effect-time judge refusal (`JudgeEffectTime` codes) or journal service abort | refusal | - | REFUSED (as built) |
| 9 | Outcome code unknown to the hold table (`accounting_cogs_hold_unclassified`, new) | refusal | - | REFUSED |
| 10 | Evidence record missing, voided or inconsistent for any linked delivery (`accounting_control_evidence_missing`) | pending | date | HOLD |
| 11 | p(ck) earlier than p(i) (`accounting_control_date_cross_period`; QE-3 = no, the cross-period flag stays off) | pending | date | HOLD |
| 12 | p(ck) not Open although row 11 does not apply (`accounting_control_period_closed`, new). At APPROVAL p(ck) = p(i) and row 5 already refused, so a failure of the effect-level gate there stays the as-built REFUSAL (5i section 4, defence in depth). In the RECOVERY re-run (section 5) it is Pending, nothing written (S4d-8 section 9) | pending (recovery) | date | HOLD |
| 13 | Two or more distinct control dates (`accounting_control_date_split`; QE-5 phase 1) | pending | date | HOLD |
| 14 | Right conditional (`accounting_contract_asset_unsupported`) | pending | non-date | HOLD |
| 15 | Partial invoice over a delivery line, cumulative amounts not derivable (`accounting_partial_invoice_unsupported`, new) | pending | non-date | HOLD |
| 16 | Unsupported rounding composition (`accounting_snapshot_not_representable`, until S4d-8 activation) | pending | non-date | HOLD |
| 17 | Tax present (`accounting_tax_not_supported`, D-322, S4d-7) | pending | non-date | HOLD |
| 18 | Foreign currency (`accounting_currency_not_supported`) | pending | non-date | HOLD |
| 19 | Mapping missing or invalid (`accounting_configuration_missing`, `accounting_configuration_invalid`) | pending | non-date | HOLD |
| 20 | Any other judge or planner Pending code enumerated in slice O2-1 (exhaustive list from the effect source) | pending | per code | HOLD |
| 21 | Revenue planner returns no lines (`NoJournalRequired`; as built mapped to Pending `accounting_zero_value_event`, `CommercialRevenueAccountingEffect.cs` line 89 and `CommercialAccountingEffect.cs` lines 44-45) | zero-value | non-date | RUN (carve-out) only if F contains nothing else |
| 22 | A future `ZeroValueRecorded` outcome (outcome 2, once M-3 exists) | zero-value | non-date | RUN, same condition |
| 23 | F empty, one ck, p(ck) = p(i) Open, evidence and classification pass | designed | - | POST PAIR at ck |
| 24 | Same with several ck | designed | - | phase 2 only (QE-5 not yet): row 13 applies |

The date/non-date column no longer decides hold or run (that was the masking defect F-1). It is kept because it decides the RECOVERY path (section 5) and the close-blocker date range (section 6).

### 3.3 Hold-or-run decision table (exhaustive; pinned by test O2-T1)

| Inputs | Revenue | Reclass |
| --- | --- | --- |
| any refusal | none (aborted) | none (aborted) |
| F empty | revenue journal at ck | reclass journal at ck, SAME transaction (section 4) |
| F = {zero-value (row 21 or 22)} | no journal (zero amount; outcome-2 record once M-3 exists) | RUN at ck for the attributed cost (mandate (4); the zero amount is not the reason anything is withheld) |
| F contains zero-value AND any other condition | none | HOLD (withheld because of the OTHER condition; reported reason = that condition, never the zero amount) |
| F non-empty without zero-value | none | HOLD |
| a kind-2 link with non-zero quantity that cannot be resolved to its delivery line, physical event line and issue (11.1), or an empty resolved issued-line set | none (aborted; at recovery rolled back, stays H) | REFUSAL `cogs_link_issue_unresolved` (never "no reclass"; review M-2) |
| cost planner `NoJournalRequired` (all links resolved, zero total attributed cost; `CogsClearingPlanner`, `CommercialCogsReclassEffect.cs` line 126) | per the rows above | no reclass journal and no cogs record (nothing to move); this is NOT a hold and satisfies the pair invariant |
| `issue_on_company_k` legacy lines (no reclass required) | per the rows above | no reclass for those lines, as built |

Why zero-value runs only with every other condition passing: the reclass needs a valid date ck in an Open p(ck) = p(i). With evidence missing there is no ck; with a cross-period or split ck there is no permitted posting date (QE-3, QE-5). Withholding for those reasons is a DATE decision, not suppression because of a zero amount, so mandate (4) is respected (F-2, F-3).

## 4. Atomic posting design

### 4.1 One transaction

The approval transaction (or the recovery transaction, section 5) does, in this order: read all facts under the locks of 4.2; run the pure classifier (3.2, 3.3) on those facts; only then write. Writes for "POST PAIR": (1) revenue Draft journal dated ck under `commdoc:<invoice id>:accounting:revenue`; (2) reclass Draft journal dated ck under `commdoc:<invoice id>:accounting:cogs` through the shared `CogsReclassWriter`, which takes ck instead of `document.DocumentDate` for its judge input, its period gate and its journal date (5i section 11 step 2); (3) the 0052 cogs event record (header and attribution lines, outside any savepoint, after the journal, as built; attempt 1 at the approval and at a first recovery, attempt n+1 when an earlier attempt's journal is Cancelled, 4.3); (4) the audit events (journal creation events as built, plus 2317 `CogsReclassed`). Any refusal or exception after a write rolls back the whole transaction: a half pair is never committed.

### 4.2 Lock order (extension of the as-built order; never reversed)

1. Branch row first (`LockBranchFirstAsync`), then the invoice row FOR UPDATE (as built).
2. Period row of i FOR SHARE (approval gate, as built).
3. Source delivery documents FOR SHARE, then every involved delivery and invoice line FOR NO KEY UPDATE, id order (as built, 5i section 6).
4. NEW: the evidence records of the linked deliveries FOR SHARE, id order (a concurrent void takes the record FOR UPDATE and therefore waits or fails).
5. NEW: the period rows of every distinct p(ck) AND every period between p(ck) and p(i) other than p(i) (already locked at step 2), FOR SHARE, in ascending order among themselves (5i 15.3). The order is therefore "p(i) first, then the others ascending", not globally ascending; FOR SHARE locks do not conflict with each other and a close takes one period row for update after the calendar lock, so no cycle arises (confirmed by the PR 727 review, L-7); in phase 1 with QE-3 = no the only written case has p(ck) = p(i).
6. Audit stream lock at the audit append (approval order as built: append before the effect).
7. Issue journals referenced by the 0051 per-issued-line records FOR SHARE, id order (5j order).
8. Account rows FOR SHARE, id order (`DbCogsReclassFactsReader`).
9. Writes of 4.1.

The relative position of step 2 against step 3 and of step 6 is taken from the 5i design and the S4d-8 design and is NOT RE-VERIFIED in code here; slice O2-4 pins the full order with a deadlock test.

### 4.3 Idempotency

Phase 1 keys are exactly the invoice-level keys above (no change to any merged guard; 5i 15.3). Inside an approval a journal already under either key is the as-built refusal `accounting_effect_inconsistent`. A unique-key violation rolls back and is mapped after a fresh read (S4d-8 section 7).

ONE rule for the recovery re-run (resolves review M-1; "live" = any journal status except Cancelled, so Reversed counts as live because it keeps its key, D-327). The re-run only ever writes a WHOLE pair:

| Revenue key | Cogs key | Re-run result | Path that resolves it |
| --- | --- | --- | --- |
| live | live | `recovery_already_satisfied`, no write | none needed (Reversed members: see the last two rows) |
| live | none (no cogs journal and no cogs record: the legitimate zero-cost or `issue_on_company_k` outcome of 3.3, E10) | `recovery_already_satisfied`, no write | none needed; this is NOT X (6.4) |
| none or Cancelled | none or Cancelled | classify; POST PAIR writes both | this re-run |
| live (not Reversed) | Cancelled | `recovery_pair_inconsistent`, no write | the existing 5j re-creation of the reclass (D-473: attempt n+1, recorded mapping version and C of the previous attempt, ODP-05 re-creator differs from approver and poster), dated ck, not the document date |
| Cancelled | live, not Posted | `recovery_pair_inconsistent`, no write | an authorised user cancels the live reclass Draft through the existing journal cancel path; the invoice is then H and the next re-run posts the pair. No revenue re-creation path exists or is created (memo F-4, 5i section 8): a cancelled revenue journal is only ever re-created together with its reclass |
| Cancelled | Posted | unreachable: the reclass cannot be Posted before its revenue (4.5), and a Posted revenue journal cannot be Cancelled (only Reversed) | defence in depth: `recovery_pair_inconsistent`, no write |
| Reversed | live, not Posted | unreachable: refused by the reversal-order guard of 4.5 (a shape-2 revenue journal cannot be reversed while its reclass is live and not Posted) | defence in depth: `recovery_pair_inconsistent`, no write |
| Reversed | Cancelled | reachable only if the reclass Draft was cancelled first and the revenue then reversed (both allowed by 4.5): state XR, "recognition withdrawn": revenue reversed, cost back in KC | `recovery_pair_inconsistent`, no write. NO in-product exit until S4d-8 Q3 is answered (a new attempt would need a new key, D-327); blocks the close (6.4) and is therefore an ACTIVATION GATE item (11.3) |
| Reversed | Reversed (E12 after both reversals) | state XR as above: the sale is fully withdrawn, cost back in KC | as the row above: S4d-8 Q3, activation gate |
| Posted | Reversed | X: cost withdrawn, revenue kept | the accountant reverses the revenue journal too (giving XR) or posts a manual correction under the existing journal workflow; S4d-8 Q3 for any re-recognition; activation gate |

Attempt numbering and recorded data when the pair is re-run after a cancelled reclass: the new cogs record is attempt n+1 (the 0052 attempt guard admits only n+1 beside a Cancelled attempt n), and, following the D-473 recorded-data rule, it uses the mapping version and C RECORDED in the header of attempt n; the revenue member is judged under that same recorded mapping version, and if the effective version differs the re-run returns `recovery_mapping_version_changed` and writes nothing (S4d-8 5.2 step 5, the same fail-closed rule). With no earlier attempt, the effective version governs and is recorded (5.1).

### 4.4 Pair invariant enforcement

Service level (slice O2-4): the classifier output is the only path that calls the writers, and the shape-2 path never calls the shape-1 decorator rule. Database level: an invariant guard ("a shape-2 cogs record exists only beside a live revenue journal or a zero-value outcome record") is a Class B candidate inside M-3 (section 11), not authorized. Until M-3, the invariant is enforced by service code plus the derived blocker P-3.

### 4.5 Posting, cancellation and reversal of a pair

- Posting order: `CogsReclassProtection`'s posting precondition gains, for a shape-2 invoice, "the revenue journal under the same invoice's revenue key is Posted" (refusal `accounting_pair_revenue_not_posted`, new). Journals post one at a time through `JournalService`, so there is no "same operation": the revenue journal must be posted first. Lock (review L-3): the guard takes the revenue journal row FOR SHARE FIRST, then the issue journals FOR SHARE in id order (the as-built 5j order); because a reversal is two-step, the revenue journal can still be Posted while a reversal Draft of it exists; the posting guard therefore also reads, under the same FOR SHARE lock, whether a non-cancelled reversal entry of the revenue journal exists and refuses (`accounting_pair_revenue_reversing`); posting that reversal entry (which turns the original Reversed) must lock the original row for update (whether `PostAsync` does so today is NOT VERIFIED; slice O2-4 adds or confirms it and pins it in O2-T10) and is then serialised against the reclass posting, so whichever commits first wins and the loser re-checks. The as-built precondition checks nothing about revenue (issue journals Posted, record amounts and accounts only; confirmed by the PR 727 review), so this is a new check, and its issue-record selection must become link-based (11.1).
- Cancelling a Draft member frees only its key (D-327). The pair becomes X (blocks close) and is resolved ONLY by the table of 4.3. The 5j reclass re-creation for a shape-2 invoice is REFUSED unless the revenue journal is live and not Reversed (`cogs_recreate_requires_revenue`, new) and keeps ODP-05.
- Reversal of a Posted member uses the existing reversal path, which is TWO steps (`JournalService.ReverseInWorkAsync` only drafts a reversal entry while the original stays Posted; the original becomes Reversed only when that reversal entry is posted). A Reversed journal keeps its key (D-327), so nothing is re-posted automatically. Reversal-order guard (new, review N-1, mirrors the posting-order guard): drafting or posting a reversal of a shape-2 REVENUE journal is REFUSED while its reclass is live and not Posted (`accounting_pair_reclass_unposted`, new): the user either posts the reclass first (then reverses both) or cancels the reclass Draft first (then the revenue reversal yields state XR of 4.3). Posting a reclass is also REFUSED while a non-cancelled reversal entry of its revenue journal exists (`accounting_pair_revenue_reversing`, new), so a reclass is never posted against a revenue being reversed. Reversing only one Posted member gives X; the accountant reverses the other member through the same path, giving XR. A one-step "reverse pair" operation is a later convenience slice, not required for safety. The reversal date rule and credit notes stay with S4d3-6 (blocked on O-3, S3f); S4d-8 Q3 (corrected revenue after reversal) is unchanged.

## 5. Recovery of a Pending (HELD) shape-2 invoice (resolves F-4)

### 5.1 Operation

A shape-2 recovery re-run is an S4d-8 re-run (5.2 of the recovery design) with these shape-2 rules:
- It runs the WHOLE shape-2 classifier and, when it says POST PAIR, the pair writer of section 4 (revenue AND reclass). The S4d-8 section 6.1 rule "run the revenue effect only, never the COGS decorator" applies to SHAPE 1 ONLY: under O2 a held shape-2 invoice has no COGS leg, so there is nothing to protect and the pair must be posted together.
- Dates: ck from the evidence record as it stands (immutable, non-voided), NEVER the re-run date and never i. p(ck) must be Open; otherwise the outcome stays Pending (row 12) and nothing is re-dated or moved.
- Refusal rows at recovery time (review M-3): the invoice is already Approved and cannot be un-approved, so every REFUSAL row of 3.2 (rows 1-9, including row 4 and the O4 row 6) evaluated by a re-run means: the transaction is rolled back, NOTHING is written, the invoice stays H, and the operation returns that row's stable code (the S4d-8 section 9 rule "judge or planner refusal: rolled back, the document stays Pending"). One date case is a HOLD instead, because it can arise legitimately after approval: evidence recorded AFTER the invoice approval whose ck is LATER than that invoice's date i (for example customer acceptance, basis `control_on_date`, after billing). Its Pending code is `accounting_control_after_invoice` (new, date row 4a of 3.2); exit: OQ-1 (cancel and re-issue the invoice dated on or after ck within p(ck)); there is no other exit, because recognising revenue at ck from an invoice dated before ck is a product limitation inherited from the 5i design (IFRS 15.106 would treat an unconditional right before transfer as a contract liability, which HASM does not model), not a standards requirement.
- Mapping version (S4d-8 5.2 step 5): with no earlier cogs attempt, the effective version at the re-run governs and is recorded in the audit detail; after a cancelled attempt, the recorded-data rule of 4.3 applies. Issue version (S4d-8 5.2 step 6): judged against the version the stock posting used, else `recovery_issue_version_changed`.
- A re-run that still classifies Pending writes nothing (no audit noise) and returns the new reason.
- Journal creator = the original invoice approver (D-348 (2), S4d-8 Q9 recommendation); the recovering actor and the evidence recorder(s) are recorded in the audit detail.

### 5.2 Who may trigger it, SoD, audit

- Permission: `company.commercialaccounting.recover` (ODP-04 A: separate recover and resolve permissions, no self-resolution; catalog-only code, granted to no preset; a preset grant would be a Class B migration).
- Separation of duties (PROPOSAL, a security choice under D-048 stricter than ODP-04 A; recorded in section 13 as decision P-SOD, entered as D-553 in `docs/DECISIONS.md` by slice O2-0b after PR 726 merged): attestation of the control fact and recognition of the revenue are different duties wherever recognition happens. Therefore (a) at APPROVAL, the invoice approver must differ from every user who created an evidence record the classification uses: REFUSAL `accounting_attestor_not_independent` (new; texts in section 8); and (b) at RECOVERY, the recovering actor must differ from every such user: `recovery_attestor_conflict` (new, no write). Applying the rule at both points closes the bypass the review found (M-5: record the evidence first, then approve). Posting the Drafts stays under `company.journal.post` and the journal workflow's existing creator/poster separation. Evidence records are created under a separate attest permission (PROPOSAL `company.commercialaccounting.attest`, catalog-only, no preset; decision P-ATTEST, entered as D-554 by slice O2-0b) and never post anything themselves.
- Audit: `AccountingRecoveryRerun` (S4d-8 section 10 proposal) with detail: invoice, reason before and after, ck, evidence record ids, both journal ids, approver, recovering actor, reason text. Server-side enforcement, company scope, optimistic concurrency on the invoice revision, mandatory reason (S4d-8 section 5).

### 5.3 Exit per Pending reason

| Reason (row) | What removes it | Re-run result | Owner-gated? |
| --- | --- | --- | --- |
| Evidence missing (10) | an authorised user records the evidence (capture constraints of 6.3: ck >= issue date, ck <= entry date, p(ck) Open; ck versus i is checked per invoice at its evaluation, not at capture) | pair at ck if ck <= i; otherwise row 4a, HOLD `accounting_control_after_invoice` | no (row 4a: OQ-1) |
| Cross-period (11) | none under QE-3 = no. Exits: (a) cancel the held invoice and re-issue it dated within p(ck) while p(ck) is Open (OQ-1); (b) a new owner decision enabling cross-period posting (5i 15.4) | pair at ck after (a) or (b) | yes (OQ-1; QE-3 is not re-asked) |
| p(ck) closed (12) | existing exceptional reopening workflow (authorised approval, audited); never automatic | pair at ck while reopened | existing workflow only |
| Split dates (13) | exit (a) of row 11 as one invoice per control date (each a phase-1 invoice), or phase 2 after QE-5 and the Class B replacements | pair per invoice | yes (OQ-1, or QE-5) |
| Conditional right (14) | no exit designed in Release 1; OQ-2 decides whether a two-step contract-asset path exists for shape 2 | stays Pending | yes (OQ-2) |
| Partial not derivable (15) | per-link recognition record (5i section 10; Class A candidate) | pair at ck | authorization of that migration |
| Rounding (16) | S4d-8 cumulative-rounding activation (ODP-08 B decided) | pair at ck | no new decision |
| Tax (17), currency (18) | S4d-7 / later slices | pair at ck | per those slices |
| Configuration (19) | an approved mapping version (separate duty) | pair at ck | no |
| Zero-value with other reasons | the other reason's exit | RUN reclass alone | per that exit |

Held invoices and exits: every HOLD has the exit listed above; the cases whose ONLY exit is an owner answer (rows 4a, 11, 13 via OQ-1; row 14 via OQ-2) are why activation is gated on those answers (11.3).

Prevention (UI slice O2-8, shared frontend): before approving a shape-2 invoice whose date is in a later period than a linked ck, the screen warns that the approval will leave the invoice Pending (cross-period) and names p(ck). This is a warning, not a refusal: D-527 keeps cross-period cases Pending, so a refusal would need an owner decision.

Consequence stated, not hidden: until OQ-1 and OQ-2 are answered, a cross-period, split-date, control-after-invoice or conditional-right shape-2 invoice keeps p(ck) to p(i) unclosable (sections 6.1, 6.2); activation is gated accordingly (11.3). That is the fail-closed outcome the owner directive asks for ("prevent period closure while unresolved accounting effects remain").

## 6. Period-close blocker design

All inside the EXISTING domain `commercial_accounting_pending` (`PeriodCloseGuard.RequiredDomains` unchanged; one SQL definition shared by the S4-R1 report section and the probe, D-327 rule; read only). The probe already blocks Soft close and Final close (`FiscalCalendarService.ChangePeriodAsync` refuses `period_close_blocked`). Dormant in production until S4d-8 registers types.

### 6.1 P-1: held and incomplete shape-2 invoices, dated by control date

Today (`CommercialAccountingPending.Derived`, `HasPendingAsync`) an item blocks the period containing its DOCUMENT date. For a shape-2 invoice the item blocks every period that overlaps [d_lo, d_hi], where d_lo = min(earliest issue date of its linked deliveries, earliest ck recorded for them) and d_hi = max(i, latest ck recorded for them) (review N-2: with row 4a a ck can be LATER than i, and an interval ending at i would then be inverted and block nothing). Example: invoice 03-30, delivery issued 03-28, customer acceptance recorded with ck 04-05: the item blocks March and April, so April (where the revenue belongs) cannot close while the invoice is held and the OQ-1 exit stays possible. Conservative: it blocks every period that could hold the revenue and every period up to the invoice, so a held invoice can never leave a closed period with a missing recognition. A posted pair blocks nothing; Draft members block through the existing stage key and `pending_accounting_postings`.

### 6.2 P-2: evidenced, not yet invoiced shape-2 deliveries (PROPOSED; OWNER DECISION OQ-3 required, nothing decided)

A delivery line of a shape-2 type (effective mapping (1,1), as S4b derives it) whose non-voided evidence record has ck in the period and whose executed quantity exceeds the quantity linked (kind 2) by APPROVED invoices blocks the close of p(ck). Reason: control has passed at a verified date, revenue belongs to p(ck) (IFRS 15.31 as design reference) and shape 2 can recognise it only through an invoice; QE-3 forbids recognising it later from a later period. Without P-2, p(ck) could close first and every later invoice would be held forever, keeping its own period unclosable (permanent deadlock; this was the open point 15.4 (3) of the 5i design). Returns of not-yet-recognised goods reduce the quantity once S4d3-6 exists (NOT VERIFIED, blocked today). Deliveries WITHOUT evidence do not block: KC legitimately carries goods whose control is not evidenced. The PR 727 review agrees with P-2 as an accounting safeguard, but its operational consequence is a NEW BUSINESS WORKFLOW (review M-4; CLAUDE.md Precedence: new business workflows go to the owner): every evidenced shape-2 delivery must be invoiced with an invoice dated inside p(ck), otherwise p(ck) never closes; an evidenced delivery that will never be invoiced (replacement, sample, dispute) has NO exit (returns are blocked on S4d3-6); and a late invoice (E4, a common month-end pattern) leaves p(ck) and p(i) unclosable until OQ-1 is answered, because cancelling an approved linked invoice is refused today (`document_has_links`). P-2 is therefore only a PROPOSAL put to the owner as OQ-3 (section 13); it is not built or relied on before that answer, and activation is gated on it (11.3).

### 6.3 Evidence capture gate (prevents an unrecoverable record)

Capture constraints (all enforced by the service and, once authorized, by the M-2 guards; review M-3): ck >= the issue date of the delivery (line); ck <= the date the record is entered (no forecast); p(ck) Open. The ck versus invoice-date relation is NOT a capture constraint: a per-delivery record may serve several invoices (partial invoicing), including invoices not yet created, so it is checked per INVOICE, with THAT invoice's i, whenever that invoice is evaluated (approval: row 4, refusal; recovery: row 4a, HOLD). This keeps a true later control fact recordable instead of refusing it. Creating an evidence record whose ck lies in a period that is not Open is REFUSED (`control_evidence_period_closed`, new). Lock (review L-2): the capture transaction takes the p(ck) period row FOR SHARE through `FiscalPeriodGate.CheckAsync` before inserting, so a capture racing a close of p(ck) is serialised (either the close commits first and the capture is refused, or the capture commits first and the close's probes see it); concurrency test in O2-T10. Rationale: such a record could only produce a held invoice whose period can never post (QE-3, no re-dating). Recording a true control fact for a closed period needs the existing exceptional reopening first. A void of an evidence record is refused once any journal (including a Cancelled one) references it (5i 15.1 rule 2).

### 6.4 P-3: pair and KC consistency

- `accounting_pair_inconsistent` (new derived reason): state X of 3.1, i.e. one member live and the other Cancelled or Reversed. A live revenue journal with NO cogs journal and NO cogs record (the legitimate zero-cost or `issue_on_company_k` outcome, E10) is NOT X and does not block. `accounting_recognition_withdrawn` (new): state XR of 3.1.
- KC residual: plan section 4 condition (5) of `docs/PHASE-3.13-S4D3-5-IMPLEMENTATION-PLAN.md` (KC balance on final lines blocks the close). Under O2, the KC balance of a delivery line equals the issued cost of its quantity that is (a) not evidenced, (b) evidenced and uninvoiced (P-2 if the owner adopts it, OQ-3), or (c) invoiced but held (P-1); for fully recognised lines it is zero. Whether condition (5) is built is NOT VERIFIED; it stays an activation prerequisite.

### 6.5 Messages (draft texts; exact keys and the language QA gate in slice O2-5)

Today the close refusal is the single code `period_close_blocked` ("Pending differences or items prevent closing." / "توجد فروقات أو بنود معلّقة تمنع الإقفال."). Slice O2-5 adds a commercial-domain detail where the close screen lists blocking domains (whether the screen shows per-domain detail today is NOT VERIFIED; if not, the detail is shown in the S4-R1 pending list the message points to).

| Key (indicative) | English | Arabic |
| --- | --- | --- |
| close detail, P-1 | Sales invoices dated in or after this period have revenue and cost of sales that are not yet recognised. Resolve them in the pending commercial accounting list before closing. | توجد فواتير مبيعات مؤرخة في هذه الفترة أو بعدها لم يُعترف بعدُ بإيرادها وتكلفة مبيعاتها. عالجها من قائمة البنود المحاسبية التجارية المعلّقة قبل الإقفال. |
| close detail, P-2 (only if OQ-3 adopts P-2) | Deliveries in this period have recorded transfer of control but are not yet invoiced. Approve their invoices dated within this period before closing it. | توجد في هذه الفترة تسليمات سُجِّل فيها انتقال السيطرة ولم تُفوتَر بعد. اعتمد فواتيرها بتاريخ يقع ضمن هذه الفترة قبل إقفالها. |
| close detail, P-3 | A sales invoice has a revenue entry without its matching cost of sales entry, or the reverse. Complete or reverse the matching entry before closing. | توجد فاتورة مبيعات لها قيد إيراد دون قيد تكلفة المبيعات المقابل، أو العكس. أكمل القيد المقابل أو اعكسه قبل الإقفال. |
| `accounting_control_evidence_missing` | Revenue and cost of sales are held: a linked delivery has no verified transfer-of-control record. Record the evidence, then run the accounting recovery for this invoice. | الإيراد وتكلفة المبيعات محتجزان: لا يوجد لأحد التسليمات المرتبطة سجل موثَّق لانتقال السيطرة. سجّل الدليل، ثم شغّل الاستكمال المحاسبي لهذه الفاتورة. |
| `accounting_control_date_cross_period` | Held: the control date is in an earlier period than the invoice date, and posting into an earlier period from a later invoice is not allowed. | محتجز: يقع تاريخ انتقال السيطرة في فترة أسبق من فترة تاريخ الفاتورة، ولا يُسمح بالترحيل إلى فترة سابقة من فاتورة لاحقة. |
| `accounting_control_period_closed` | Held: the period of the control date is closed. Entries are never posted into a closed period or moved to another date. | محتجز: فترة تاريخ انتقال السيطرة مقفلة. لا تُرحَّل القيود إلى فترة مقفلة ولا يُنقل تاريخها. |
| `accounting_control_date_split` | Held: the linked deliveries have different control dates. One invoice can currently be recognised at one control date only. | محتجز: للتسليمات المرتبطة تواريخ مختلفة لانتقال السيطرة، ولا يمكن حالياً الاعتراف بالفاتورة الواحدة إلا بتاريخ واحد لانتقال السيطرة. |
| `accounting_contract_asset_unsupported` | Held: the right to consideration was conditional at the control date, and this invoice type cannot record a contract asset. Use a sales type that recognises revenue at delivery for such sales. | محتجز: كان الحق في المقابل مشروطاً في تاريخ انتقال السيطرة، ولا يسجّل نوع الفاتورة هذا أصل عقد. استخدم لمثل هذه المبيعات نوع مبيعات يعترف بالإيراد عند التسليم. |
| `control_evidence_period_closed` | The control date is in a closed period; evidence cannot be recorded for it. | يقع تاريخ انتقال السيطرة في فترة مقفلة؛ لا يمكن تسجيل دليل له. |

## 7. Journal examples (arithmetic checked by hand; tax excluded; monthly periods)

Common facts: 10 units x 100.00 = 1,000.00; cost 60.00 per unit = 600.00. Delivery approved 2026-03-20: issue journal Dr KC 600.00 / Cr Inventory 600.00 dated 03-20 in EVERY case (inventory movement never suppressed). Target outcome once all facts are known: revenue and cost in p(ck) together.

| Case | Facts | Journals (date) | Period figures and cut-off |
| --- | --- | --- | --- |
| E1 same period, designed | evidence ck 03-20 unconditional; invoice dated 03-25, March Open | Dr Receivable 1,000.00 / Cr Sales revenue 1,000.00 (03-20); Dr Cost of sales 600.00 / Cr KC 600.00 (03-20); one transaction | March: revenue 1,000.00, cost 600.00, margin 400.00, KC 0 |
| E2 evidence missing, recovered | as E1 but no evidence at approval 03-25; evidence recorded 03-27 by user U2; recovery 03-28 by U3 (U3 differs from U2) | none at approval; at recovery the E1 pair dated 03-20 | March interim before recovery: revenue 0, cost 0, KC 600.00 (asset); March cannot close (P-1 range 03-20 to 03-25) |
| E3 basis (b), later control | delivery 03-20; customer confirmation, ck 03-24; invoice 03-26 | E1 pair dated 03-24 | KC 600.00 from 03-20 to 03-24, then 0; March margin 400.00 |
| E4 cross-period (QE-3 = no) | delivery 03-28, ck 03-28; invoice dated 04-02 | none (HOLD, row 11) | March end: KC 600.00, revenue 0; March cannot close (P-1 once the invoice exists; before it, only if the owner adopts P-2, OQ-3). Exit (a) OQ-1: cancel, re-issue dated 03-31, E1 pair dated 03-28. Under the superseded 5i 15.5 rule this pure cross-period case would ALSO have held the reclass (a date row). The masking of memo example C needed a NON-date reason as well (classification missing listed first): then the reclass would have run dated 03-28 from an April invoice (F-1). Under O2 classification missing is an O4 refusal and any held combination writes nothing |
| E5 split dates (phase 1) | deliveries 03-10 (6 units, cost 360.00) and 03-20 (4 units, cost 240.00); one invoice 03-25 for 10 units | none (HOLD, row 13) | KC 600.00. Exit via OQ-1 as two invoices: Dr Receivable 600.00 / Cr Revenue 600.00 and Dr Cost of sales 360.00 / Cr KC 360.00 (03-10); Dr Receivable 400.00 / Cr Revenue 400.00 and Dr Cost of sales 240.00 / Cr KC 240.00 (03-20); totals 1,000.00 and 600.00 |
| E6 conditional right | evidence ck 03-20 `conditional`; invoice 03-25 | none (HOLD, row 14) | KC 600.00; March blocked. Shown only to frame OQ-2 (NOT designed): two-step would be Dr Contract asset (the D-350 unbilled account) 1,000.00 / Cr Revenue 1,000.00 and Dr Cost of sales 600.00 / Cr KC 600.00 at 03-20, then Dr Receivable 1,000.00 / Cr Contract asset 1,000.00 when the right becomes unconditional |
| E7 non-date Pending (rounding or tax) | E1 facts, composition unsupported | none (HOLD, row 16 or 17) | KC 600.00; after S4d-8 rounding activation, recovery posts the E1 pair at 03-20 if March is still Open (P-1 kept it open) |
| E8 zero value | E1 facts, 100 percent discount, net 0.00 | Dr Cost of sales 600.00 / Cr KC 600.00 (03-20); no revenue journal | March: revenue 0, cost 600.00, KC 0 (goods given without consideration; mandate (4)). March blocked until the outcome-2 record path (M-3) exists |
| E9 zero value plus cross-period | E8 facts, invoice dated 04-02 | none (HOLD because of row 11, not because of the zero amount) | KC 600.00 |
| E10 zero cost | E1 facts, issued cost 0.00 | revenue journal only (03-20); cost planner NoJournalRequired, no reclass, no record | margin 1,000.00; pair invariant satisfied |
| E11 O4 | evidence present, classification missing | approval REFUSED, nothing written | invoice stays unapproved; user completes the classification (void and re-record, allowed because no journal references the record) |
| E12 one member reversed | E1 posted; the revenue journal reversed in April | reversal journal by the existing path | April: revenue -1,000.00 with no cost reversal: X state, April close blocked (P-3). The accountant reverses the reclass too (April: cost -600.00, KC +600.00): state XR, still blocking, with no in-product exit until S4d-8 Q3 is answered (activation gate). If the reclass had still been a Draft, the revenue reversal would have been refused until the reclass is posted or cancelled (4.5) |

## 8. O4 validation design (D-549) [depends on PR 726]

Scope: the right-to-consideration classification of the evidence record (15.2 of the 5i design), at document level or per line where the record is per line. It is user-correctable (an authorised user records it). Evidence MISSING stays Pending (D-537, row 10) and is not O4. Mapping configuration (row 19) is not O4: it is a separate duty (mapping approval with SoD) and a refusal there would change direct-mode behaviour outside this scope.

| Point | Code (indicative) | Kind | English | Arabic |
| --- | --- | --- | --- | --- |
| Evidence record creation | `control_evidence_classification_required` | field validation, record not created | Select whether the right to consideration is unconditional or conditional. | اختر ما إذا كان الحق في المقابل غير مشروط أم مشروطاً. |
| Evidence record creation, per-line basis | `control_evidence_line_classification_required` | field validation | Select the classification of the right to consideration for every line. | اختر تصنيف الحق في المقابل لكل بند. |
| Invoice approval (defence in depth, for example a record whose lines are only partly classified) | `accounting_right_classification_required` | REFUSAL, approval aborted, nothing written | This invoice cannot be approved: the transfer-of-control record of a linked delivery does not state whether the right to consideration is unconditional or conditional. Complete the classification, then approve again. | لا يمكن اعتماد هذه الفاتورة: لا يبيّن سجل انتقال السيطرة لأحد التسليمات المرتبطة ما إذا كان الحق في المقابل غير مشروط أم مشروطاً. أكمل التصنيف ثم أعد الاعتماد. |
| Invoice approval, SoD (5.2, proposal P-SOD) | `accounting_attestor_not_independent` | REFUSAL | This invoice cannot be approved by you: you recorded the transfer-of-control evidence of a linked delivery. Another authorised user must approve it. | لا يمكنك اعتماد هذه الفاتورة: أنت من سجّل دليل انتقال السيطرة لأحد التسليمات المرتبطة. يجب أن يعتمدها مستخدم مخوَّل آخر. |
| Recovery re-run, SoD | `recovery_attestor_conflict` | refused, no write | You cannot run the accounting recovery for this invoice: you recorded the transfer-of-control evidence it uses. | لا يمكنك تشغيل الاستكمال المحاسبي لهذه الفاتورة: أنت من سجّل دليل انتقال السيطرة الذي تعتمد عليه. |
| Shape-2 cost facts unresolved (11.1, review M-2) | `cogs_link_issue_unresolved` | REFUSAL | This invoice cannot be approved: the stock issue of a linked delivery line could not be read, so its cost of sales cannot be determined. | لا يمكن اعتماد هذه الفاتورة: تعذّرت قراءة صرف المخزون لأحد بنود التسليم المرتبطة، فلا يمكن تحديد تكلفة مبيعاته. |
| Unknown outcome code | `accounting_cogs_hold_unclassified` | REFUSAL | This invoice cannot be approved: its accounting outcome is not classified for cost of sales handling. Contact the system administrator. | لا يمكن اعتماد هذه الفاتورة: نتيجتها المحاسبية غير مصنَّفة لمعالجة تكلفة المبيعات. تواصل مع مسؤول النظام. |

Texts are drafts: the implementing slice puts them in both catalogs (`messages.commercialaccounting.ts` pattern `ca.error.*`), runs `tools/verify/check-qa.js` and the language QA of `docs/VISUAL-LOCALIZATION-QA.md`; whether the error catalog supports a placeholder for the delivery number is NOT VERIFIED (the texts above need none). The pending code `accounting_right_classification_missing` of the 5i design is withdrawn for shape 2 (replaced by the refusal).

## 9. Resolution of the QE-4 memo findings [depends on PR 723]

| Finding | Severity | Resolution in this design |
| --- | --- | --- |
| F-1 classification order masks date reasons for the cost decision | High | Sections 2 (rule 2) and 3.2-3.3: the decision uses the complete condition set; under O2 every non-carve-out Pending holds, so masking cannot release cost; table test O2-T1 and mutation O2-M1. Memo example C becomes E4 (no journal). |
| F-2 "would reopen mandate (4)" overstated | Medium | Section 1 and 3.3: mandate (4) concerns ZERO amounts; the extension to Pending outcomes was D-419 (team), superseded for shape 2 by D-548. In-place markers on 5i sections 7, 15.5 and 15.10 item 4. |
| F-3 zero-value is a PENDING code today | Medium | Rows 21-22 and the carve-out of 3.3, explicit by code, independent of the Pending kind; test O2-T3 with mutation O2-M2; the shape-1 H-1 tests (`CogsReclassEffectTests` lines 129-138) stay unchanged. |
| F-4 no exit for a Pending shape-2 invoice | Medium | Section 5 (shape-2 recovery re-run with ONE whole-pair rule, 4.3; refusal rows at recovery defined; exits per reason; SoD; audit; closed control period) plus section 6 (P-1, capture gate 6.3, P-2 as owner question OQ-3) so that no held invoice can outlive the closing of its period; the cases whose only exit is an owner answer (OQ-1, OQ-2, OQ-3) are fail closed meanwhile and activation is gated on those answers (11.3). |
| F-5 IFRS 15.38(e) acceptance indicator | Low | Recorded: the QE-4 reviewer and, independently, the PR 727 reviewer read IFRS 15.38 on ifrs.org on 2026-12-10: indicator (e) is that the customer has accepted the asset (pointer to paras B83-B86); this author did not re-read it. Marker added at the end of the "Binding inputs" paragraph that opens 5i section 15 (the sentence beginning "The register does not name customer acceptance"; text "[F-5 of the QE-4 memo: ...]", present since 526c38df). The register entry (`docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md` S-2/OR-1) is completed in the docs slice O2-0b after an independent re-read; its application to HASM customers stays with R-09. |

## 10. Assessment: direct mode and delivery-based types (shape 1) [depends on PR 726]

Question (D-548): should O2 replace D-419 for shape 1 as well? This is the design author's assessment; the independent PR 727 review (agent, not professional) agreed with the conclusion, subject to L-5 below. References per `docs/ACCOUNTING-REFERENCE-PLAYBOOK.md`: S01 IAS 2.34, S02 IFRS 15.31, 15.38, 15.105-108; AR-12, AR-13; canonical OR-1 and OR-3.

Facts of shape 1 (COGS clearing design, shapes): the issue, the revenue event and the reclass are produced by ONE approval on ONE date (direct-mode invoice; delivery-based delivery, whose invoice only reconciles and never posts revenue or cost again, AR-13). The recovery re-run dates the revenue at the same document date (S4d-8 5.2 step 4) and never posts into a closed period.

| Criterion | Shape 1 under D-419 (as built) | Shape 1 if O2 were extended |
| --- | --- | --- |
| IAS 2.34 in every end state where revenue is recognised | met: revenue can only ever be dated on the same date as the cost | met |
| Period that can close with cost but no revenue | none AS BUILT: the S4b probe keys the item on the document date, which IS the issue and revenue date, so p(document) cannot close while revenue is Pending. This holds only while S4d-8 Q1 (force-clear or resolve without revenue, recovery design 5.4) stays undecided or is answered A; an option that resolves a document without revenue would let shape 1 close a period with cost and no revenue (review L-5) | none |
| Interim figures of an unclosed period while Pending | cost without revenue (OR-3 state, visible) | cost held in KC or company K (asset overstated) |
| Inherent class B (never representable, S4d-8 Q1 A) | cost expensed, revenue never, period blocked forever | cost held, revenue never, period blocked forever |
| Effect on merged design and code | none | rewrites merged D-419 code and its H-1 tests, invalidates S4d-8 6.1 (N-1), and for the pass-through (Dr C / Cr company K when KC is not set) would hold cost on K, the counter shared by every non-sales issue, losing per-document traceability |

The decisive difference that motivated O2 for shape 2 (cost and revenue on DIFFERENT dates, possibly different periods, with F-1 masking) does not exist in shape 1 as built. Conclusion: do NOT extend O2 to direct mode or delivery-based types now; D-419 stays for shape 1.

Condition recorded (tracker item for slice O2-0b, carried to the S4d-8 activation checklist): QE-2 makes verified evidence a precondition for activating shape-1 types too (5i 15.1 rule 4). If that evidence allows a ck DIFFERENT from the document date for a shape-1 type (basis `control_on_date`), shape 1 acquires exactly the two-date problem of shape 2 and the cost date must follow the revenue date; the shape-1 evidence design must then re-run this assessment before activation. Until that design exists, shape-1 activation stays blocked on this point (already the case by 15.1 rule 4). A second reassessment trigger: any owner answer to S4d-8 Q1 other than A (a resolution without revenue) requires re-running this assessment before it is implemented. These are reassessment triggers, not owner questions.

## 11. Interaction with existing code, migrations and slicing

### 11.1 Code touch points (for the later slices; read 2026-12-10 on `origin/main` 81e143a6)

- `CommercialAccountingEffect.cs` lines 44-45: `ZeroValueEvent` is a PENDING code; `CommercialRevenueAccountingEffect.cs` line 89 maps revenue `NoJournalRequired` to it. The shape-2 hold table classifies it RUN explicitly (row 21); the shape-1 meaning is unchanged.
- `CommercialCogsReclassEffect.cs` lines 92-99: the decorator runs the reclass for every non-refused, non-None outcome (D-419). A type may be used in direct and separate mode, so the decorator branches on the DERIVED shape: separate mode with the (1,1) pair delegates to the shape-2 path (classifier plus pair writer); everything else keeps D-419. Mutation O2-M3 removes the branch.
- `CogsReclassWriter.WriteAsync` (lines 110-155): `document.DocumentDate` is used for the judge input, the period gate and the journal date; the shape-2 path passes ck (5i step 2).
- `CogsReclassRecreateService` (5j, D-473; line 83 calls `CogsReclassWriter.WriteAsync` with the document): today it dates by `document.DocumentDate` and reads facts through the per-document reader. For a shape-2 invoice it must pass ck (from the evidence record, as the pair writer) and use the link-based reader of the next bullet, and it must apply the `cogs_recreate_requires_revenue` precondition (4.5) (review N-6).
- `CogsReclassWriter` attribution lines are written with `LinkId` NULL today (line 148). For a shape-2 record each attribution line must carry its kind-2 link id: the 0052 line guard requires the link when the issued line belongs to another document (it fails closed today, so this is a required change, not a hole) (review N-6).
- COST FACTS ARE READ PER DOCUMENT TODAY (review M-2; fail-open risk): `DbCogsReclassFactsReader.ReadAsync` reads the issued lines with `IssueLineRecordReader.ReadDocumentAsync(..., document.Id, ...)`, and `CogsReclassWriter` returns "nothing to do" when no reclass-required line is found (`required.Count == 0`, line 117). A separate-mode invoice has no physical event of its own (the issue belongs to the delivery), so reusing them unchanged would post the revenue with NO reclass: a half pair. Required changes (slice O2-4): (a) a LINK-BASED facts reader for shape 2: for every kind-2 link of the invoice, the linked delivery line, its physical event line and its 0051 per-issued-line row, attributed per link by `CogsClearingPlanner.PlanReclass` (cumulative, residual to the finalizing event, as the COGS clearing design specifies); (b) in the shape-2 path an EMPTY or incomplete resolved line set is a REFUSAL `cogs_link_issue_unresolved` (new; at recovery: rolled back, stays H), DISTINCT from the two legitimate "no reclass" outcomes of 3.3: every link resolved and the attributed cost is zero (cost planner `NoJournalRequired`), or every resolved line is recorded `issue_on_company_k` or is a legacy line without a 0051 row (the as-built K path). A non-zero linked quantity whose links resolve to nothing can never be "no reclass"; (c) `CogsReclassProtection.GuardPostAsync`, which selects issue records `WHERE pe.DocumentId = @d AND pe.Kind = 1` with `@d` = the journal's document (the invoice), must select through the invoice's kind-2 links for a shape-2 reclass, otherwise its issue-journal check is inert; plus the new revenue-posted check of 4.5. Mutation O2-M5: the shape-2 path using the per-document reader must fail O2-T13.
- `CommercialEventCarrier`: shape-2 invoice is the refusal `cogs_revenue_timing_unproven` today; changes only behind the default-off shape-2 flag (5i 15.6).
- `CommercialAccountingPending.Derived` and `HasPendingAsync` (lines 83-97, 252-259), `CommercialAccountingPendingCloseProbe` (lines 266-274): item dating by range for shape 2 (P-1), P-2 query (only if OQ-3 adopts it), `accounting_pair_inconsistent`; `CommercialAccountingPendingReasons.All` gains the new derived reasons and the S4d-8 R1 classifier must map every new code (unmapped fails closed `recovery_unclassified`).
- `FiscalCalendarService.ChangePeriodAsync` (line 175): unchanged; `period_close_blocked` stays the refusal code.
- `CommercialDocumentService.CancelAsync` (lines 661-674): an Approved document with links is refused `document_has_links` (D-075 interim restriction); OQ-1 depends on it.
- `CommercialAccountingService` mapping validation `unbilled_account_not_allowed` (5i 15.2): unchanged unless OQ-2 decides otherwise.
- KC balance: section 6.4.

### 11.2 Migration drafts (NONE authorized, no number allocated; numbers only after authorization in `docs/INTEGRATION-STATUS.md`)

| Draft | Content | Class (ODP-01 B) | Needed for |
| --- | --- | --- | --- |
| M-1 | Evidence record table: delivery document, optional line, control date, basis (closed list), reference text, right to consideration NOT NULL, creator and time, void fields (time, user, reason); additive | CONTESTABLE, treated conservatively as B (review L-4): ODP-01 B defines Class A as NON-accounting additive objects, and this table carries the control date and the right classification that decide revenue recognition. The QE-1 A option text called it a "Class A migration candidate", so there is no conflict, but until the database-safety review decides the class explicitly it is planned as B (individual authorization) | any activation of shape 2 (QE-1 A) |
| M-2 | Guard functions for M-1: append-only, immutable once written, void only with history and never once any journal references it, consistency at creation (ck >= issue date of the delivery line, ck <= entry date, p(ck) Open with its period row FOR SHARE; ck versus each invoice date is NOT a record constraint, it is checked per invoice, 6.3) | B (individual owner authorization, independent database-safety review) | safe activation |
| M-3 | Shape-2 recognition record: invoice, control-date group, ck, evidence ids, revenue journal id or zero-value outcome, cogs journal id; guards for the pair invariant (4.4) and the zero-value outcome-2 path (0053 kind 1 accepts only a delivery or a direct-mode invoice) | B | zero-value shape-2 invoices to stop blocking the close; DB-level pair invariant; journal-to-evidence reference used by M-2 |
| M-4 | Phase-2 group-key guard replacements (5i 15.7) | B | NOT requested (QE-5 not yet) |
| (none) | Permissions `recover` (ODP-04 A) and `attest`: catalog-only codes, no preset grant | - | a preset grant would be Class B |

### 11.3 Sub-slices

| Slice | Content | Class | Needs owner authorization? | Depends on |
| --- | --- | --- | --- | --- |
| O2-0 | This design; independent accounting review recorded | docs | no | PR 723, PR 726 merged |
| O2-0b (DONE in its PR: D-553, D-554, checklist 11.4, F-5 note; the independent re-read of IFRS 15.38(e) is recorded as the PR 727 reviewer's, NOT re-done) | Register completion F-5 (IFRS 15.38(e), re-read independently by the PR 727 reviewer); S4d-8 activation checklist items (section 10 triggers, OQ-1..OQ-3 gate); decisions P-SOD and P-ATTEST entered in `docs/DECISIONS.md` (numbers allocated after PR 726 merges) | docs | no | O2-0 |
| O2-1 | Pure classifier (3.2, 3.3), exhaustive outcome table, new codes, AR/EN catalog texts, unit tests and mutation proofs; unwired | code, no migration | no | O2-0 |
| O2-2 | M-1 plus evidence service and API (create, void, read), attest permission code, capture gate 6.3 | migration, planned Class B until the database-safety review classifies it (L-4) | YES unless that review classifies it A (then allocation and independent review under ODP-01 B) | O2-1 |
| O2-3 | M-2 guards | Class B migration | YES, individual | O2-2 |
| O2-4 | Shape-2 pair writer on the approval path (5i implementation with O2): carrier change behind the default-off flag, LINK-BASED cost facts reader and `cogs_link_issue_unresolved` refusal (11.1), link-based `CogsReclassProtection` selection, attribution lines with `LinkId`, `CogsReclassRecreateService` with ck and the link-based reader, reversal-order guards (4.5), `CogsReclassWriter` with ck, decorator branch, lock order, posting-order and 5j re-creation guards, approval SoD (P-SOD) | code, no migration | no (flag stays off) | 5i code slice, O2-1, O2-2 |
| O2-5 | Probes P-1 and P-3 in the shared derivation; P-2 ONLY if the owner adopts it (OQ-3); messages; PostgreSQL parity tests | code, no migration | P-2 needs OQ-3 | O2-2, O2-4 |
| O2-6 | Shape-2 recovery re-run (section 5) inside S4d-8 R3 | code, no migration | no (ODP-04 decided) | S4d-8 R1-R3, O2-4 |
| O2-7 | M-3 recognition record and guards | Class B migration | YES, individual | O2-4 |
| O2-8 | Shared frontend: evidence capture, pending reasons, cross-period warning, recovery action (Web and Tauri, AR/EN, QA gates); owner track per `docs/COORDINATION.md` | UI | no | O2-2, O2-6 contracts |
| Activation | S4d-8 (registration, flags) | - | per S4d-8, AND OQ-1, OQ-2, OQ-3 and S4d-8 Q3 answered or each explicitly accepted by the owner as fail-closed (the cases whose only exit is an owner answer, including the XR state of 3.1, must not be activated silently; reviews M-4 and N-1) | all above, M-2, M-3 |

### 11.4 S4d-8 activation checklist items (slice O2-0b; tracker, nothing built)

Each item must be CLOSED, with evidence, before shape-2 activation is registered. Items marked OWNER need an owner answer and are never decided by the team.

1. OWNER: OQ-1 (cancel a held shape-2 invoice), OQ-2 (conditional-right chart policy), OQ-3 (P-2 close blocker), S4d-8 Q3 (exit of state XR, 3.1), each answered or explicitly accepted by the owner as fail-closed.
2. Section 10 trigger 1: if the QE-2 evidence allows a ck different from the document date for a shape-1 type (basis `control_on_date`), re-run the section 10 assessment before any shape-1 activation; until then shape-1 activation stays blocked (5i 15.1 rule 4).
3. Section 10 trigger 2: any owner answer to S4d-8 Q1 other than A (a resolution without revenue) requires re-running the section 10 assessment before it is implemented.
4. D-553 consequence (single authorised user cannot approve shape-2 invoices for evidence it recorded) is stated to the owner before activation (review N-8).
5. Migrations O2-2 (M-1, Class B until classified), O2-3 (M-2) and O2-7 (M-3) individually authorized and merged; the flag stays off until all are merged and reviewed.
6. R-01: no full IFRS compliance claim and no professional sign-off (D-550); the independent accounting review of the whole activation is recorded.


## 12. Test plan (every test has an individually run mutation proof; PostgreSQL tests only on the isolated 5433 cluster)

1. O2-T1 exhaustive hold-or-run table: every code of `CommercialAccountingPendingReasons.All`, every judge and planner Pending and refusal code enumerated from the EFFECT source (including effect codes that S4b does not store, S4d-8 R1), and the zero-value kinds map to exactly one action; an added code without a row fails the test. Mutation O2-M1: classify by the first failing row only (memo example C must then fail).
2. O2-T2 masking: a non-date Pending reason (for example rounding) combined with cross-period, with split dates and with evidence missing, each case: no journal at all and the reported reason is the first failing row.
3. O2-T3 zero-value carve-out: zero value alone runs the reclass at ck; zero value with any other reason holds. Mutation O2-M2: treat `accounting_zero_value_event` as an ordinary Pending.
4. O2-T4 atomicity: fault injection after the revenue journal, after the reclass journal, after the record, at the audit append: nothing committed; no half pair ever visible.
5. O2-T5 dates: both journals at ck (basis a and b), never i and never the recovery date. Mutation O2-M4: use `document.DocumentDate` in `CogsReclassWriter`.
6. O2-T6 shape-1 regression: D-419 tests unchanged and green; decorator branch (mutation O2-M3).
7. O2-T7 O4: missing classification refused with the code; record creation refuses missing classification; AR and EN texts present (check-qa).
8. O2-T8 probes: P-1 range (evidence present and missing; row-4a case with ck later than i blocks p(ck); several deliveries with some ck after i block up to the latest ck; mutation O2-M6: range [d_lo, i] must fail), P-2 only if OQ-3 adopts it (evidenced uninvoiced blocks p(ck); no evidence does not block), P-3; S4b report and probe parity; capture gate 6.3.
9. O2-T9 recovery: per-reason exits of 5.3 (evidence recorded later posts at ck; evidence with ck later than i holds `accounting_control_after_invoice`; p(ck) closed stays Pending; every refusal row at recovery rolls back with its code and leaves H; mapping version recorded; issue version changed refused); every row of the 4.3 one-rule table (including attempt n+1 with the recorded mapping version and C after a cancelled reclass, and `recovery_mapping_version_changed`); SoD at approval and at recovery; unique-key mapping after a fresh read.
10. O2-T10 concurrency (two sessions): approval or recovery against a period close of p(ck) or an intermediate period; evidence capture against a close of p(ck) (L-2); against an evidence void; two invoices on one delivery line; reclass posting against a reversal of its revenue journal (L-3); deadlock-free lock order of 4.2.
11. O2-T11 posting and reversal: reclass posting refused before its revenue is Posted and while a reversal entry of the revenue exists; revenue reversal refused while the reclass is live and not Posted; 5j re-creation refused without live revenue; reversing one member yields X, reversing both yields XR, both block the close; a revenue-only pair with zero cost (E10) does not block.
12. O2-T12 inventory preservation: delivery approval writes its one event, one stock issue and the issue journal regardless of every invoice outcome.
13. O2-T13 link-based cost facts (review M-2, N-6): a shape-2 invoice over one and over several delivery lines drafts a reclass equal to the per-link attributed cost, with each attribution line carrying its link id; the 5j re-creation of a shape-2 reclass dates at ck and reads through the links; an unresolvable link is refused `cogs_link_issue_unresolved`; zero attributed cost and `issue_on_company_k` lines give no reclass and no refusal; the posting precondition finds the delivery's issue journals through the links. Mutation O2-M5: per-document reader.

## 13. Open questions (only owner-level; QE-1..QE-5, D-548..D-550 are not re-asked) [depends on PR 726]

Nothing below is decided by this document. Activation is gated on OQ-1, OQ-2, OQ-3 and on the existing S4d-8 Q3 (not re-asked here; its answer is the only exit of state XR, 3.1) (11.3).

- OQ-1 (business workflow, D-075): may an APPROVED shape-2 invoice that is HELD (Pending, therefore with NO journal under O2) and has kind-2 links be cancelled with a mandatory reason, its official number voided (D-050), audited, under a separate permission and with SoD, so that it can be re-issued dated within p(ck)? Recommended: yes, limited to held shape-2 invoices with no LIVE journal (Cancelled earlier attempts allowed); otherwise cross-period, split-date and control-after-invoice invoices keep p(ck) to p(i) unclosable indefinitely. (Distinct from S4d-8 Q2, which concerns documents with issued stock.)
- OQ-2 (chart and mapping policy, 5i 15.2): for a conditional right on a shape-2 type, either (A) allow shape-2 types to map the D-350 unbilled account as the contract-asset account and design the two-step path (E6) in a later slice with an independent accounting review, or (B) keep the case Pending with no in-product exit (p(ck) stays unclosable; such sales must use a delivery-based type). Recommended: B for Release 1 with a clear message, A as a recorded future slice.
- OQ-3 (new business workflow, review M-4): adopt the P-2 close blocker of 6.2? Stated plainly: with P-2, every shape-2 delivery whose transfer of control is evidenced must be invoiced with an invoice dated INSIDE the control period, or that period stays open. Options: (A) P-2 as designed; never-invoiced evidenced deliveries (replacement, sample, dispute) have no exit until returns exist (S4d3-6), so their period stays open; (B) P-2 plus a later, separately designed audited resolution for an evidenced delivery that will not be invoiced (under the `resolve` permission of ODP-04 A, no self-resolution; its accounting, for example expensing the held cost at ck with zero revenue, would itself need an independent accounting review and is NOT designed here); (C) no P-2: p(ck) can close first, and any later invoice for that delivery is then held forever (no exit), keeping its own periods unclosable. Recommended: A for activation with OQ-1 answered yes (so late invoices have an exit), B recorded as a later slice; C not recommended. Until answered, P-2 is not built.
- Authorization requests (later, individually, not questions now): M-1 (planned Class B until classified, L-4), M-2 and M-3 as Class B migrations.
- Design decisions to record (routine, under D-048; not owner questions; entered in `docs/DECISIONS.md` by slice O2-0b after PR 726 merges): P-SOD, the attestor of the evidence differs from the invoice approver and from the recovering actor (5.2; stricter than ODP-04 A). Consequence stated for the owner before activation (review N-8): a company with a single authorised user (or where the only approver also records evidence) can NOT approve shape-2 invoices for evidence that user recorded; it must add a second authorised user or use a delivery-based sales type. If the owner prefers otherwise, the owner may (a) keep P-SOD as proposed, (b) limit it to recovery only (the approval bypass of review M-5 then remains, and is recorded as accepted), or (c) allow a recorded, audited per-company owner exemption for single-user companies; the team default is (a), and any relaxation is the owner's choice, never the team's; P-ATTEST, new catalog-only permission `company.commercialaccounting.attest`, granted to no preset (5.2; review L-6).

## 14. NOT VERIFIED

- PR 723 (QE-4 memo) and PR 726 (D-548..D-551) are open; both were read from their branches, not from `main`.
- IFRS 15.38(e) was not re-read by this author (the QE-4 reviewer and the PR 727 reviewer both read it). No IFRS text was read for this document; standards content is used as the register and the memo record it.
- The exact as-built lock order of `ApproveAsync` was not re-read in code by this author (the PR 727 review read it: branch lock, period gate FOR SHARE, sources and lines, audit append, then links and effects, matching 4.2 steps 1-3 and 6).
- The 0052 attempt-guard SQL and the D-473 recorded-data behaviour were taken from D-473 and the designs, not re-read in the migrations; `IssueLineRecordReader.ReadDocumentAsync` and `CogsReclassProtection` are described from the PR 727 review's citations and the call sites. Not checked: whether plan section 4 condition (5) (KC balance blocks the close) is built; whether the close screen shows per-domain detail; whether the error catalog supports placeholders; whether `HasLinksAsync` counts links in both directions (read only at its call site).
- Returns of not-yet-recognised goods and their effect on P-2 (S4d3-6 blocked).
- Syrian legal, tax and professional applicability (R-01 to R-09). No human or professional accounting review exists.
- No product test was run (docs only); journal figures are hand-checked arithmetic (1,000.00 = 600.00 + 400.00; 600.00 = 360.00 + 240.00; 1,000.00 = 600.00 + 400.00 in E5).
