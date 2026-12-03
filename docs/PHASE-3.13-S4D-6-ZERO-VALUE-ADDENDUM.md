# Phase 3.13 S4d-6: zero-value events without a journal (design addendum)

Status: DESIGN PROPOSAL for independent review (team, 2026-12-03), docs only. No code, no migration file, no migration number, nothing activated. It amends `docs/PHASE-3.13-S4D-6-DESIGN.md` sections 3.3, 3.4, 3.5a, 3.6, 4 and 8 for the owner answer `OWNER-S4D-6-ZERO-VALUE ANSWER` (owner, 2026-12-03, OPTION 2; the row is in `docs/INTEGRATION-STATUS.md` on PR 451, to be read there until merged). Mandatory item 7 of that answer: this addendum is independently reviewed BEFORE the permanent 6c migration. Facts marked VERIFIED were read in `origin/main` at `039d0ec2`; everything else is a proposal. Where the approved text is silent, the point is an open question (section 9), never a rule.

## 1. What the owner approved (cited, nothing added)

Record zero-value recognition and reconciliation events WITHOUT a journal entry when no financial posting is genuinely required, for both cases of design section 8: (a) a reconciliation whose total release is 0 with quantity above 0; (b) a zero-net delivery recognition. Mandatory: (1) quantity tracking, cumulative reconciliation, final-link equality and every accounting invariant kept; (2) such events identifiable, traceable, auditable, linked to the originating commercial and inventory documents; (3) no artificial zero-value journal; (4) a zero revenue amount never suppresses inventory movements, COGS, valuation, tax or other postings; (5) legitimate no-journal events explicitly distinguished from missing, failed, pending, reversed or unauthorized postings; (6) finality, idempotency, concurrency protection, reversal safeguards, company isolation and database integrity preserved; (7) this addendum reviewed first; (8) regression and adversarial tests (section 8 below); (9) each physically delivered quantity yields exactly one inventory movement; (10) database-safety reviews, migration gates and S4d-8 activation are not bypassed. OQ-2 (release method, rounding) and the D-332 (6) / D-334 (c) wording stay as recorded.

## 2. When an event is legitimately "no journal" (derived, never chosen)

The no-journal condition is exactly the pure planners' existing `NoJournalRequired` (VERIFIED: `CommercialRevenuePlanner`, `CommercialReconciliationPlanner`: `Refusal is null && Lines.Count == 0`), computed from the sealed amounts by the same code that would otherwise build the journal. It is never a caller flag, a setting or a user choice.

* Recognition (kind 1), VERIFIED planner behaviour: no lines when total gross is 0, or, under NET presentation, total net is 0 (fully discounted lines). Under GROSS presentation a fully discounted line has gross above 0 and the planner DOES build lines (Dr discount account, Cr revenue), so a journal is required and exists: that case stays journaled. The addendum changes nothing about which events need a journal; it only changes what is recorded when the answer is none.
* Reconciliation (kind 2): total release 0 (cumulative rounding releasing 0 on a link, or all linked delivery lines having net 0).
* A mixed document (some lines zero, some not): the document is JOURNALED; its zero lines are recorded as lines with amount 0 inside the journaled header. "No journal" is a property of a whole event (header), never of a line.
* Not a no-journal reason, ever: a refusal (currency, tax, configuration, over-reconciliation, ...), a Pending result, a missing account, an unposted journal. These keep their present behaviour (Pending or approval refusal).

## 3. Explicit state (answers mandatory item 5)

Each record header carries a NOT NULL `outcome` and the journal link is nullable only for one outcome:

| outcome | meaning | journal | extra column |
|---|---|---|---|
| 1 JOURNALED | an accounting journal is the proof (design 3.4 unchanged) | NOT NULL, UNIQUE, exists, carries the event key | none |
| 2 NO_JOURNAL_ZERO_VALUE | the planner returned `NoJournalRequired`; nothing was owed to the ledger | NULL | `zero_reason` NOT NULL: 1 = zero net recognition, 2 = zero release |

Table CHECK: `(outcome = 1 AND journal IS NOT NULL AND zero_reason IS NULL) OR (outcome = 2 AND journal IS NULL AND zero_reason IS NOT NULL)`. The outcome is fixed at INSERT and the table is append-only (design 3.4 item 2), so a record can never change from one meaning to the other.

How every other situation stays distinguishable, by construction:

| Situation | Representation | Reported as |
|---|---|---|
| legitimate zero-value event | outcome 2 header, all its lines amount 0 | complete (leaves the S4b pending set, section 6) |
| never attempted or failed (approval rolled back) | NO record row (the record is written only inside the effect transaction, I8) | `accounting_effect_missing` (unchanged) |
| refused or Pending (any refusal code, including a non-zero amount that could not be posted) | no record row | Pending / refusal code (unchanged) |
| journal exists but not Posted | outcome 1 with journal status not 4 | `accounting_recognition_not_posted` (unchanged) |
| journal reversed | outcome 1 with journal status 5 | unchanged (design 3.5a) |
| unauthorized / posted outside the approval | no record; or a journal under the key without a record | `accounting_effect_missing` / new finding of section 6 |
| a journal that appears under the key of an outcome 2 record | CONFLICT (a zero event cannot have a journal) | new derived S4b finding `accounting_record_journal_conflict`, blocks the close |

A no-journal record is therefore never inferred from the ABSENCE of a journal: it is a positive, stored, attributable fact. Absence of both record and journal stays "missing".

## 4. 6c tables and constraints (additions to design 3.4; same ONE additive migration)

1. Header: add `outcome` and `zero_reason` as above; `journal` becomes nullable under the CHECK only. UNIQUE (journal) still holds (NULLs are distinct, and the CHECK confines NULL to outcome 2). PRIMARY KEY (document, event kind, attempt) unchanged. Attempt rules: attempt n+1 only when attempt n is outcome 1 with a Cancelled journal; an outcome 2 attempt is never superseded (no journal to cancel; see OQ-3). So at most one outcome 2 header per (document, kind), and never beside a live outcome 1 header.
2. Header guard (document row FOR UPDATE first, 0052 precedent): for outcome 2, within the same locked transaction, refuse when ANY journal that is not Cancelled exists under the document's key for that kind (equality lookup on the source-key index), or a live header already exists for (document, kind). For outcome 1 the existing journal checks apply.
3. Line tables: the amount columns allow 0 for every line (kind 1: `net >= 0`, `gross >= 0`, `discount >= 0`, `discount <= gross`; kind 2: `amount >= 0` as already corrected by D-375(d)); quantity stays above 0. Line columns, bounds, final flag, the cumulative bounds (quantity and amount over LIVE attempts against the LIVE recognition), the return-link refusal and the final equality (cumulative quantity = recognized quantity AND cumulative amount = recognized net) are UNCHANGED and now evaluated for outcome 2 headers too: the cumulative guard never depended on a journal, only on stored lines.
4. Kind-2 line guard, the "recognition is live" test (design 3.4 item 2 and 3.5a): replace "journal Posted, not Reversed, no non-Cancelled reversal" by: referenced kind-1 header is LIVE and either (outcome 1: journal Posted and not reversed, no reversal in flight, as today) or (outcome 2: nothing further, there is no journal to reverse). An outcome 2 recognition is only ever referenced with line amounts 0 (recognized net is 0), so a non-zero release against it is refused by the existing bound "cumulative amount <= recognized net".
5. Deferred checks at commit (one per table, 0052 precedent) become outcome-aware: outcome 1 as today (balanced, amounts equal the journal debit total); outcome 2: lines exist, the sum of all line amounts (kind 1: net; kind 2: amount) is exactly 0, journal is NULL and no non-Cancelled journal exists under the key.
6. Inventory link, unchanged and outcome-independent: kind-1 lines name the outbound physical event line (0051/0052 precedent, OQ-6). Add, for outcome 2 as for outcome 1: the named event line belongs to the same document and its quantity equals the line quantity; UNIQUE (event line) among LIVE kind-1 lines. The record table has no INSERT/UPDATE path into the inventory tables and no trigger touching them.
7. Cancel guard (design 3.4 item 3) and late-link guard (item 4) count a live record header of EITHER outcome as "has accounting effect" (otherwise a zero-value separate invoice could be cancelled or receive a late Invoices link after its reconciliation). Consequence, flagged: an approved zero-value separate invoice becomes uncancellable, exactly like any effected document (A6, D-051); see OQ-4.
8. Everything else of 3.4 is untouched: no function replaced, no DROP/DELETE/UPDATE, READ COMMITTED only, no SECURITY DEFINER, runtime role SELECT, INSERT only, opaque names. The three D-354 ledger rows are unchanged; the outcome column is part of the records row. A CHECK or nullable journal cannot be loosened later, hence this review precedes 6c.

## 5. 6d service behaviour

1. The effect (delivery revenue in 5b, invoice reconciliation in 6d) calls the planner, judge and refusals first, UNCHANGED. Only a result `NoJournalRequired` with no refusal takes the new branch; today that branch returns Pending `accounting_zero_value_event` (VERIFIED: `CommercialRevenueAccountingEffect`), which is replaced by "write an outcome 2 record, create no journal". Every other result is as designed.
2. Order inside the approval transaction is the existing one (design 3.5): locks, then judge, then record header (outcome 2, lines), then audit. No journal create/approve/post step exists for outcome 2, so no journal approval workflow, numbering, period-gate posting rule or poster authorization is involved (see OQ-1 on authorization). The audit stream records an event naming document, kind, outcome and reason code (traceability, item 2).
3. Liveness reader (`RecognitionLive`, the four conditions of design section 8): for an outcome 2 record the journal conditions are not applicable; it is live when the header exists and the document is Approved. Each branch is derived and unit tested. The judge runs over the stored link history plus the proposed links as design section 8 already requires, now including outcome 2 history, so a zero-release link still advances the cumulative quantity (this is exactly what prevents the stranded-quantity defect of design 8(a)).
4. Idempotency: the key lookup becomes "any header for (document, kind) with outcome 1 and a non-Cancelled journal, OR a live outcome 2 header" = already effected: replay returns the existing result and writes nothing (I8, `duplicate_source`). A replay never creates a second header; the header PRIMARY KEY plus the section 4 guards backstop it.
5. Delivery recognition of zero net with a later invoice: the invoice reconciliation finds a live outcome 2 recognition and releases 0 for that line (OQ-3 of the design, "delivery journal Posted", becomes "recognition live: Posted journal OR live outcome 2 record"; see OQ-5 because that is a reading of the approved OQ-3 default).
6. The effect never reads, writes or skips an inventory table. The physical effect and the COGS effect run exactly as today and independently of the revenue outcome (mandatory item 4).

## 6. Derived S4b and the journal-path protections (design 3.5a and 3.6)

* `CommercialAccountingPending.Derived` treats the revenue / reconciliation requirement as satisfied by EITHER a non-Cancelled posted journal under the key OR a live outcome 2 header of the matching kind. Documents move out of the pending set only by one of those two facts. Design risk R4 ("no item leaves the pending set except by a posted journal") is amended accordingly and the parity test is extended (section 8). The close therefore stops being blocked by genuinely zero documents (the D-332 (6) / D-334 (c) consolidation) while every missing, failed, Pending or refused item still blocks it.
* New derived findings (own codes; texts fitting, AR/EN under `ca.error.*`, not reusing the approval-refusal texts, design 8 note): `accounting_record_journal_conflict` (outcome 2 header plus a non-Cancelled journal under its key); the existing `accounting_unbilled_inconsistent` also covers a kind-2 line whose referenced recognition is neither a live Posted unreversed outcome 1 nor a live outcome 2 header. Direct SQL is detected, not prevented (same trade-off as 3.5a option (a)).
* 3.5a named journal paths: unchanged for outcome 1. An outcome 2 recognition has no journal, so there is nothing to cancel, edit or reverse through the journal service: the protected-path rule is vacuous for it. Conversely the revenue journal paths must refuse to CREATE or POST a journal under a key that has a live outcome 2 header (the guard of section 4.2 covers the record side; the journal side is the same code rule with the same locks and PLACEMENT, tested per named path; a ledger trigger stays not proposed, S4d3-5 OQ-C precedent).
* Reversal of a recognized zero-value event: not offered (OQ-3). A later correction of a zero-value event is a new accounting event owned by S4f / O-3, never an edit of the record.

## 7. Invariants (additions to design section 4)

| Invariant | Statement | Proven by |
|---|---|---|
| I9 explicit outcome | every header is exactly outcome 1 with a journal or outcome 2 without one; no header has an ambiguous state; outcome 2 implies total 0 and no live journal under its key | CHECK and deferred check tested by direct SQL (every forbidden combination refused), plus S4b report |
| I10 no hidden posting | an outcome 2 header exists only when the planner returned `NoJournalRequired`; a non-zero event is never recorded as outcome 2 | unit property over the planners (outcome 2 iff no lines) plus direct SQL refusal of non-zero amounts |
| I11 exactly one inventory movement | for every delivered line with quantity above 0 exactly one outbound movement exists, whatever its revenue value (zero, discounted, mixed) and whatever the record outcome; the revenue effect creates, suppresses, doubles or alters none; COGS and valuation effects are independent of the revenue outcome | PG: movement count per delivery line is 1 after approval, replay, concurrent approval, failed approval, invoice reconciliation and reversal attempts; record presence or outcome never changes it; cross-check query movement lines versus kind-1 lines |
| I2' cumulative integrity with zero links | cumulative quantity, cumulative amount and the final equality hold when links release 0; the quantity of a zero-release link is recorded | unit exhaustive split property incl. zero links; PG partial then final; direct SQL |
| I5' cancel guard counts outcome 2 | an Approved document with a live outcome 2 header keeps status and material fields | PG accept/refuse table extended |
| I6' late-link guard counts outcome 2 | no Invoices link into an invoice with a live outcome 2 reconciliation header | PG, both trigger orders |
| I7' S4b equals the carrier table | unchanged parity, plus the new satisfied-by rule | PG parity over the full cross product with outcome 1, outcome 2 and none |
| I8' atomicity and replay | forced failure after each step rolls back approval, links, record, audit; replay returns the existing result | PG |

## 8. Test plan (owner list, mandatory item 8; PostgreSQL only on the isolated 5433 cluster, hand-written expectations, no weakened or lowered counts)

1. Fully discounted lines: NET presentation (no journal, outcome 2, gross and discount stored, net 0); GROSS presentation (journal required, outcome 1: asserts the addendum does not suppress it); mixed document with one fully discounted line (journaled, zero line stored); on delivery and on invoice side.
2. Zero-net deliveries: single zero-net line, all-zero delivery, mixed delivery; the S4b item leaves the pending set only through the record; its invoice is accepted, releases 0 and reaches the final link; an unposted outcome 1 recognition is still refused.
3. Cumulative rounding: unit exhaustive splits of qty 1..6 over 1..3 invoices, minor units 0 and 2, including qty 5 / net 1 (zero release links), qty 5 / net 3 (1,0,1,0,1), qty 5 / net 3 four 1-unit links; each zero link recorded (outcome 2 when the whole event is zero, a zero line inside a journaled header otherwise); cumulative amount never above recognized net; final equality.
4. Partial invoicing: partial then final with zero partial; non-final zero-release link followed by a refused over-quantity link; the later invoice plans from the correct starting quantity (the defect of design 8(a)).
5. Final reconciliation: final flag exactly when cumulative quantity equals recognized quantity; residual lands on the final link; wrong final flag or amount refused by service AND direct SQL for outcome 2 as well.
6. Reversals: reverse an outcome 1 recognition then invoice (refused, unchanged); outcome 2 recognition has no reversal path (every journal path asserted by name, no-op); journal appearing under an outcome 2 key is refused at record insert, and forced by direct SQL it is reported `accounting_record_journal_conflict`; cancel of a document with a live outcome 2 header refused by direct SQL; cancel allowed once only for outcome 1 with a Cancelled journal.
7. Concurrent operations: two approvals of the same zero-value document; two invoices of one zero-net delivery line; invoice approval versus a draft journal creation under the delivery key; cancel versus approval; late link versus approval; each in both lock orders, real `AuditTrail`, statement timeout as the deadlock signal, exactly one winner, 100-interleaving no-deadlock run.
8. Inventory effects (I11): section 7 queries after each scenario above; additionally a zero-value delivery posts its COGS (0052) and stock movement exactly as a valued one; a zero-value separate invoice makes no physical event; no duplicate on replay; no missing movement after a rolled-back zero-value effect.
9. Identification and audit: every outcome 2 header names document, kind, reason, linked delivery and invoice documents, outbound event line, audit event; the S4b report and a read model list them as zero-value, distinct from missing, failed, pending, reversed, unauthorized rows (one assertion per row of the section 3 table).
10. Company isolation: record, guards and finding queries never read or write another company; runtime-role privilege test (SELECT, INSERT only); catalog test (only intended objects, no function replaced); apply on empty and populated database; generator `--check`; period boundaries; Final Closed refused.

## 9. Open questions for the independent reviewer (not decided here)

| # | Question | Why open | Proposed default |
|---|---|---|---|
| OQ-1 | Authorization of a no-journal event: the journal path normally requires an authorized poster; an outcome 2 record is written by the document approval and needs no posting permission. Is that acceptable for mandatory item 5 "unauthorized"? | the design is silent; touches RBAC | the record is attributable to the approving actor through the same-transaction audit event; no new permission; reviewer to confirm |
| OQ-2 | Is "amount exactly 0 after rounding" the whole meaning of "no financial posting genuinely required", including a zero-net line that carries a non-zero tax once S4d-7 posts tax? | tax is refused today (A8); S4d-7 may need a journal for tax on a zero-net line | outcome 2 requires zero tax too; S4d-7 revisits; refusal while tax is unsupported |
| OQ-3 | How is a recorded zero-value event undone or corrected (no journal to reverse; attempt n+1 impossible)? | the design defines reversal only through journals | not offered in Release 1; correction belongs to S4f / O-3; reviewer to confirm that is acceptable or specify a compensating record kind (additional migration) |
| OQ-4 | A zero-value separate invoice becomes uncancellable once its outcome 2 reconciliation exists. Intended? | consistent with D-051 and A6 but a visible behavior change for zero invoices | accept (an effected document is not cancellable) |
| OQ-5 | Reading of design OQ-3 ("delivery journal Posted") as "recognition live" for outcome 2 | the approved text says journal Posted; a zero recognition has none | accept the extension; it is the only reading under which option 2 can work |
| OQ-6 | Is a journal-side guard (ledger trigger) against a journal appearing under an outcome 2 key needed, or is the code rule plus the derived finding enough? | 3.5a option (b) precedent, a permanent ledger trigger | code rule plus finding, as 3.5a (a) |
| OQ-7 | Where exactly is "exactly one inventory movement per delivered line" enforced in the database today (constraint names), and does it hold for zero-value lines? | not re-verified in this addendum (NOT VERIFIED beyond the 0051/0052 references of design 3.4) | the 6c author reads and cites the constraints; any gap becomes a finding, not a workaround |
| OQ-8 | The parity test of R4 and the D-332 (6) / D-334 (c) wording: the pending set may now also be left via an outcome 2 header. Does the owner-recorded wording of those items need an editorial update? | recorded owner text must not be overwritten | leave as recorded; this addendum and the answer row are the update |

## 10. Impact on sub-slices

6c gains section 4 (outcome, zero_reason, outcome-aware checks and guards) before it can be written; 6d and 5b gain section 5; the S4b derived change of 6b gains the section 6 satisfied-by rule (6b parity test extended when it is revised; nothing is written before 6c exists). No change to the OPEN decisions of `docs/ROADMAP.md`; S4d-8 activation requirements, database-safety review and the pre-merge drill are unchanged.
