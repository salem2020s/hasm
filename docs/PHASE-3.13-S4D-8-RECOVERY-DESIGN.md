# Phase 3.13 S4d-8: recovery path for Pending commercial documents (technical design)

Status: PROPOSAL (technical design, docs only, 2026-12-07). No code, no migration, no activation, no new permission is created by this document. It is the "concrete design still to be written" of D-348 gate (i) and of D-351 (the recovery path is APPROVED IN PRINCIPLE only; this design must be independently reviewed before any implementation). It is not an owner decision and decides none of the owner items P1-1..P1-4 (`docs/OWNER-DECISION-PACKAGE-LATEST.md`); the parts that depend on them are marked **[DEPENDS P1-n]**. Anything not read from the repository is marked NOT VERIFIED. No accounting rule is invented: where a rule would be needed, it is listed in section 12 as an owner question with options and a recommendation, and the behaviour stays fail closed until it is answered.

Sources read: D-348, D-351, D-353, D-354, D-419 (`docs/DECISIONS.md` via `hasm-query`); `docs/PHASE-3.13-S4D-IMPLEMENTATION-PLAN.md` (S4d-8 row); `docs/review-records/BRANCH-5h-effect-review.md` (N-1); `docs/OWNER-DECISION-PACKAGE-LATEST.md` (P1-1..P1-4); `docs/INTEGRATION-STATUS.md` (S4d3-5j and S4d3-5h follow-up bullets); source files `CommercialAccountingPending.cs`, `CommercialCogsReclassEffect.cs`, `CogsReclassProtection.cs`, `RevenueJournalProtection.cs`, `CommercialAccountingModel.cs`, `CommercialDocumentService.cs` (CancelAsync), `PermissionCatalog.cs`.

## 1. Problem statement (facts)

1. A commercial document is approved once. In the approval transaction the accounting seam (`ICommercialAccountingEffect`, D-348) either posts (creates a DRAFT journal under `commdoc:<id>:accounting:revenue`), REFUSES (the whole approval aborts and rolls back), or returns PENDING (writes nothing, does not abort).
2. A Pending document therefore stays `Approved`, with its stock already issued (physical effect, same transaction), and nothing ever re-runs the effect (D-348 6(i)). The S4b derived state (`CommercialAccountingPending`, no stored state, one SQL definition shared by the S4-R1 report and the period-close probe) reports it with a derived reason and it BLOCKS the period close.
3. `CancelAsync` refuses an Approved document that has effects (`document_has_effects`; `HasEffectsAsync` also sees a journal under an accounting key), links (`document_has_links`) or a short close. So an approved, stock-issuing, Pending invoice can be neither cancelled nor completed.
4. The Pending reasons are derived, not stored (D-348 3(f)). The reasons raised by the effect itself are the planner and judge codes (for example `accounting_snapshot_not_representable`, `accounting_zero_value_event`, `accounting_configuration_missing`, `accounting_trigger_unresolved`, `accounting_discount_account_missing` is a REFUSAL not a Pending); S4b derives `accounting_effect_missing`, `accounting_period_closed`, `accounting_period_missing`, `accounting_effect_pending` (journal not posted), `accounting_effect_failed` (journal Reversed or Cancelled), and the inconsistency codes (`accounting_cogs_inconsistent`, `accounting_unbilled_inconsistent`, `accounting_record_journal_conflict`, `accounting_journal_without_record`).
5. D-353 records a further permanent Pending class: a NON-FINAL partial delivery refused `accounting_residual_negative` by per-event rounding (physical quantity cannot be redrafted; open item (a) recovery path or (b) cumulative-rounding variant, the latter being a rounding-policy change that goes to the owner). That is part of P1-3.
6. Dormant today: production registers an EMPTY accounting effect registry (D-348), so no production document can be Pending in this sense yet. The recovery path must exist before S4d-8 registers any effect.

## 2. Scope and non-goals

In scope: the states and transitions of a Pending document, the operations a permitted user can perform on it, their invariants, audit, idempotency, concurrency, failure modes, tests and slices.
Out of scope / not decided here: a gross rounding or discount-adjustment rule (D-351: none exists, flexible rounding is a future enhancement); the cumulative-rounding variant of D-353 (owner, P1-3); any change to approved documents' sealed amounts; tax recognition (S4d-7); the shape-2 carrier (P1-1); the re-creation of a cancelled reclass journal as an operation (P1-2, a separate duty, see 5.4); frontend design (a UI slice would follow the shared-frontend rules and is only sketched in section 10).

## 3. States and transitions

The state of a document is DERIVED (nothing stored today). For recovery the relevant derived reasons are grouped by what can change them:

| Class | Derived reason(s) | Can a re-run succeed without new data? | What would make it succeed |
|---|---|---|---|
| A. Fixable by configuration or calendar | `accounting_configuration_missing`, `accounting_trigger_unresolved` (only if the mapping, not the document, is the cause), `accounting_period_closed`, `accounting_period_missing`, `accounting_effect_missing` | No (nothing changed) | an approved mapping version (permission `company.commercialaccounting.approve`/`configure`), a reopened or created period, then a re-run |
| B. Inherent to the sealed document | `accounting_snapshot_not_representable` (D-351), `accounting_zero_value_event` (owner answer: zero-value without journal exists for the S4d-6 recognition records only, OWNER-S4D-6-ZERO-VALUE option 2; NOT VERIFIED whether it extends to a direct invoice), `accounting_amount_out_of_range` is a refusal, `accounting_residual_negative` (delivery, D-353) | No, ever (same sealed snapshot, same planner) | only an owner-defined rule: see section 12 Q1, Q2 |
| C. Journal exists but not posted or dead | `accounting_effect_pending` (Draft, Pending approval, Approved), `accounting_effect_failed` (Reversed, Cancelled) | Draft: normal journal workflow posts it (not a recovery matter). Cancelled/Reversed: key freed (Cancelled) or kept (Reversed, D-327) | re-run for Cancelled; Reversed needs the owner rule of Q3 |
| D. Inconsistent | `accounting_cogs_inconsistent`, `accounting_unbilled_inconsistent`, `accounting_record_journal_conflict`, `accounting_journal_without_record` | No | out of scope of automatic recovery: reported, handled by the existing journal reversal path and accountant (OWNER-FIN-G: no automated repair of posted data, P1-12 recommended A) |

Recovery operations (section 5) move a document between these classes and the terminal states:

```
Approved + Pending(A) --recheck--> Pending(A) (unchanged, audited no-op)
Approved + Pending(A) --rerun(ok)--> Revenue draft journal exists (class C Draft) --normal posting--> satisfied
Approved + Pending(A or B) --rerun(Pending again)--> unchanged
Approved + Pending(B) --force-clear (only if Q1 allows)--> Approved + Resolved(by recorded decision)  [needs stored state]
Approved + Pending(B) --reverse and cancel (only if Q2 allows)--> Cancelled (stock reversed, number voided)
```

Terminal states reachable today without any new rule: "satisfied" (a posted journal under the key or an S4d-6 zero-value record). A "Resolved by recorded decision" state does NOT exist and would be new (Q1).

## 4. Who may recover (permissions)

Existing catalog (read in `PermissionCatalog.cs`): `company.commercialaccounting.view`, `.configure`, `.approve` (mapping versions), `company.journal.create/update/submit/approve/post/reverse`, `company.reconciliation.view`. The existing commercial-document permissions were not re-read for this design (NOT VERIFIED: names and what they gate beyond approve/cancel).

* Read-only inspection of the Pending list and reasons: `company.commercialaccounting.view` (already guards the S4b section).
* Re-run (class A): PROPOSAL, not created: a NEW catalog-only code `company.commercialaccounting.recover`, granted to no preset (the P1-2 pattern: a code-catalog entry needs no migration; a preset grant would). Rationale: re-running creates a draft revenue journal for a document the approver already approved, a distinct duty from approving a mapping version. Alternative, reuse `company.commercialaccounting.approve` (mixes duties). **[Q4]**
* Cancel / force-clear (class B): PROPOSAL, a second NEW code `company.commercialaccounting.resolve`, or the same `recover` code with a four-eyes rule. Not created here. **[Q4]**
* Separation of duties (proposal, any option): the actor who approved the document may not be the one who performs a class B resolution (the journal creator is the approver in the 3.7B pattern; the same-person rule is therefore consistent). NOT VERIFIED whether the framework offers an existing independent-approval mechanism for it (Phase 4.1 approval framework is named in the INTEGRATION-STATUS for restore only).
* Posting the resulting draft journal stays under `company.journal.post` and the existing journal workflow; recovery never posts.
* Server-side enforcement only; company scope by the existing company-scoped authorization; no branch or scope escalation; the UI never grants.

## 5. Operations

All operations: one company-database transaction through the audited-work wrapper (the pattern of `CompanyAuditedWork`), mandatory reason text (1 to 500 characters, no control characters, as `CancelAsync`), optimistic concurrency on the document revision, and an audit event.

### 5.1 Recheck (read only, no permission beyond view)
Runs the S4b derivation and the judge/planner dry (no write) and returns the reason and, for class B, the first failing line/amount. No audit event is written for a pure read (consistent with S4b "read only"). Never changes state.

### 5.2 Re-run (class A; the "re-run planner" operation)
Re-enters the SAME `ICommercialAccountingEffect` (the registered revenue effect), not a copy of its logic, with the document as it is (Approved, number, approver) and the typed sealed quote. Preconditions, checked in this order, each a stable refusal code:
1. document `Approved` and of a registered executing type (else `recovery_not_applicable`);
2. the derived state is Pending class A or C-Cancelled (else `recovery_not_applicable`; class B returns `recovery_requires_resolution` pointing to 5.3, class D `recovery_inconsistent`);
3. replay lookup: a journal under the revenue key in any state but Cancelled returns the existing result and changes nothing (the effect's own idempotency; `accounting_effect_inconsistent` stays the REFUSAL for a replay inside an approval, but a recovery re-run maps "already exists" to a no-op success `recovery_already_satisfied`, see section 7);
4. effect run: judge on facts read in the transaction, planner, period gate repeated, DRAFT journal dated the DOCUMENT date (same date rule as the approval, D-348), branch of the document, creator = the recovering actor (NOT the approver: recorded in the audit detail together with the original approver). A planner/judge Pending outcome writes nothing and is returned as the new reason (no abort).
5. D-348 3(h) race: the effect judges against the inventory accounting version visible at run time. At re-run time the issue was posted earlier, so the issue counter K may differ from the version the stock posting used: the re-run MUST judge against the version the stock posting used (the recorded per-issued-line records of migration 0051/0052, NOT VERIFIED which field holds the version) or refuse `recovery_issue_version_changed`. This closes the OPEN race of D-348 3(h) for the recovery path; for the approval path it remains an S4d-8 item.

### 5.3 Cancel (class B or unrecoverable A; the "cancel" operation)
Cancelling an Approved document that has issued stock is not permitted by `CancelAsync` (`document_has_effects`) and this design does not relax that guard for ordinary users. A recovery-cancel would have to reverse the physical issue and any accounting journals, void the official number (D-050) and leave an audit trail. Facts: a stock reversal path exists (`StockReversalTests.cs` references it; D-465 mentions mis-dated stock reversals), but its semantics for a commercial document with a posted issue journal and its interaction with `document_has_links` and `document_short_closed` were NOT read (NOT VERIFIED). Whether such a cancellation is allowed at all, and what accounting it produces, is an accounting policy question: **Q2**. Until answered the operation does not exist (fail closed): a class B document stays Pending and blocks the close, which is the documented and safe current behaviour.

### 5.4 Force-clear / resolve without posting (class B; the "force-clear" operation)
Marks a Pending document as resolved by a recorded, audited decision WITHOUT creating a journal (revenue left unrecognised, or recognised by a manual journal the accountant posts and links). This contradicts the derived-state model (nothing stored) and creates a company-state fact that excludes a document from the period-close block. It is an accounting policy (what happens to the revenue of an issued, invoiced sale that cannot be represented exactly) and D-351 forbids silently inventing it. Therefore: **not designed beyond the interface**; two candidate shapes are listed in Q1. Nothing here lets a user make the close pass without a recorded accountant decision, and no automatic repair exists (OWNER-FIN-G, P1-12).
Related but distinct: the re-creation of a cancelled reclass journal (P1-2) is the same pattern for the COGS key and uses whatever permission P1-2 settles; this design treats it as the COGS instance of the re-run (5.2) and does not decide its permission **[DEPENDS P1-2]**.

## 6. Accounting invariants (must hold for every operation; each to be tested)

1. No double revenue: at most one non-Cancelled journal under `commdoc:<id>:accounting:revenue` ever (the unique source key plus the replay lookup; a Reversed journal keeps the key, D-327, so a re-run after a reversal creates nothing).
2. No double COGS: at most one non-Cancelled journal under `commdoc:<id>:accounting:cogs` and one event record per (document, kind, attempt) (the 0052 guards and `CogsReclassProtection`).
3. Journal drafts: a re-run never edits an existing draft; a Draft journal under the key is class C and is posted or cancelled through the normal journal workflow. A recovery never silently deletes or rewrites history (D-354: historical accounting data is never deleted or silently rewritten); correction of a posted journal is by reversal only, through the existing reverse path.
4. Same planner, same amounts: the re-run uses the sealed snapshot of the approved revision; it never re-prices, re-rounds or adjusts (D-351). A re-run on an unchanged document with an unchanged configuration yields the identical Pending outcome.
5. Period gate: the document-date period must be Open at write time (the effect repeats the gate); a Final Closed period is never posted into (`accounting_period_closed` stays Pending class A; reopening a period is a separate existing control, not part of recovery).
6. The close block is only lifted by the derived state becoming satisfied (a posted journal, or a recorded zero-value record where S4d-6 allows) or by a decision of Q1/Q2; never by hiding the document.
7. Actor and approver are both recorded; the recovering actor is not silently replaced by the approver.

### 6.1 N-1 resolved (review item of PR "5h", `BRANCH-5h-effect-review.md`)
Fact (D-419): the COGS decorator drafts the COGS journal and its event record in the approval transaction even when the revenue outcome is Pending (H-1 fix: a zero or Pending revenue never suppresses cost reclassification, because the goods are physically issued). Consequence: a document whose revenue is Pending already holds the COGS journal (Draft, key `:cogs`) and attempt 1 record. Design:
* The recovery re-run (5.2) runs the REVENUE effect ONLY. It must NOT invoke the `CommercialCogsReclassEffect` decorator, whose replay check would refuse `accounting_effect_inconsistent`. Implementation shape: the recovery service calls the inner revenue effect obtained from the registry (or a factory exposing the un-decorated effect); a source test pins that the recovery path never references the COGS decorator, and a PostgreSQL test pins that a Pending-revenue document with a COGS draft is recovered with exactly one COGS journal and one record afterwards.
* The COGS leg is treated as DONE if a non-Cancelled journal exists under the `:cogs` key; DONE-but-inconsistent is class D (existing derived finding); a Cancelled COGS journal with an attempt-1 record is the L-4 case (raw guard exception today, unreachable in shape 1, a stable code is an S4d3-5j follow-up that must precede activation) and the re-creation operation of P1-2 **[DEPENDS P1-2]**.
* Stage key interplay: S4b picks the revenue key until the revenue is Posted and only then the cogs key (stage key `sk`); a recovered revenue journal being posted therefore moves the document to the cogs stage naturally. No change to the SQL is needed by this design (NOT VERIFIED by a test of the S4b SQL for this exact sequence; to be added in slice R2).
* The second consequence of N-1(b) (a configuration Pending of the revenue whose cause also leaves C unresolvable now REFUSES the whole approval `cogs_account_changed`) is not recoverable by this path: the document does not exist as approved. Recording it here as an S4d-8 activation input only: the operator fixes the mapping and approves again. The consequence is fail closed and stays; whether it should instead degrade to Pending is a policy choice (Q5), not made here.

## 7. Idempotency

* Each recovery request carries a client idempotency key (the existing idempotency-key pattern of the commercial service, NOT VERIFIED which header/field) plus the expected document revision. The same key replays the stored outcome (no second journal, no second audit event); a different key against a satisfied document yields `recovery_already_satisfied` with no write.
* Natural idempotency by data: the journal source key (unique, D-348) makes a concurrent double re-run safe: the second sees the first's journal at the replay lookup (5.2 step 3) or fails the unique key and is mapped to `recovery_already_satisfied` (never to a raw database error: a test pins the code mapping).
* A re-run that returns Pending again writes nothing, and writes no audit event (no noise); a "recovery attempted" event is only written when something is created or a decision is recorded.

## 8. Concurrency and locking

Existing facts: `ApproveAsync` holds the fiscal period FOR SHARE, appends the commercial audit event (stream lock) before the effect, and takes in-work stock row locks (PHASE-3.13 activation condition, D-271 reading 9); `RevenueJournalProtection` takes the delivery row FOR SHARE and all its lines FOR NO KEY UPDATE in id order because FOR SHARE alone would not conflict with the approval's share lock; `CogsReclassProtection.GuardPostAsync` locks the referenced issue journals FOR SHARE in id order BEFORE reading them (S4d3-5j); its concurrency test is a recorded activation prerequisite (INTEGRATION-STATUS, 5j deferred item (b)) because no test or mutation covers it today.
Design for recovery, following the same discipline (lock order fixed, never reversed):
1. document row `FOR NO KEY UPDATE` (conflicts with another recovery, an approval, a cancel and a link write);
2. fiscal period of the document date `FOR SHARE` (as the approval);
3. business audit stream lock when the audit event is appended (the approval's order: audit append before the effect, then stock/journal rows); NOT VERIFIED whether the same order can be kept because the effect creates the journal (which has its own audit event) after; the review must confirm the single audit stream lock rule (no path holds the stream lock while taking a conflicting row lock);
4. the issue journals referenced by the document's per-issued-line records `FOR SHARE` in id order (the 5j guard's order) when the COGS leg is checked or the issue version is read;
5. then the effect (journal creation).
Rules: a concurrent cancel or reversal of an issue journal must wait or fail with a stable code, never produce a journal posted on a stale read; deadlock detection is mapped to a retryable `recovery_busy`; a lock timeout fails closed (no partial write; the whole transaction rolls back).
Tests required: two concurrent re-runs of one document (exactly one journal); re-run against a concurrent approval-time effect for a different document sharing items (no deadlock); re-run against a concurrent cancel/reversal of an issue journal; re-run against a concurrent period close of the document-date period (close wins or the re-run refuses `accounting_period_closed`, never posts into a closed period).

## 9. Failure modes and fail-closed defaults

| Situation | Behaviour |
|---|---|
| No permission, wrong company, document not found | refused, no write, no information leak beyond the standard authorization result |
| Document not Approved, type not registered, class D | `recovery_not_applicable` / `recovery_inconsistent`, no write |
| Effect registry empty (current production) | the operation reports `recovery_effect_not_registered`; nothing can be recovered before S4d-8 registers an effect |
| Planner or judge Pending again | unchanged, the new reason returned, no write |
| Judge or planner REFUSAL (for example `accounting_amount_out_of_range`, `accounting_discount_account_missing`) | transaction rolled back with the stable code; the document stays Pending (a recovery never aborts an approval, there is none) |
| Malformed planner input | propagates and rolls back (D-346); never swallowed |
| Period closed or missing | Pending class A, unchanged |
| Issue version changed (5.2 step 5) | `recovery_issue_version_changed`, no write |
| Audit write fails | the whole transaction rolls back (audit and effect are atomic, as the approval) |
| Lock timeout or deadlock | `recovery_busy`, rolled back, safe to retry |
| Any unclassified exception | rolled back; the S4d recovery never partially posts; no silent retry |
| Class B resolution (5.3, 5.4) before Q1/Q2 are answered | operations not available; document stays Pending and blocks the close (the safe default today) |

## 10. Audit trail

Reuse the commercial accounting audit stream. The existing events: 2310..2317 (Drafted ... CogsReclassed). PROPOSAL (not created; a new event id is a code constant, no migration, NOT VERIFIED whether the event catalog has other registration points): `AccountingRecoveryRerun` (revenue journal created by a re-run; detail: document, previous reason, approver, recovering actor, journal id, reason text) and, only if Q1/Q2 allow, `AccountingRecoveryResolved` / `AccountingRecoveryCancelled`. Every detail names the document, the derived reason before and after, the actor and the original approver, and the reason text; no amounts beyond what the journal carries. The journal's own creation event stays (D-348 3(g)). The UI (a later slice, shared frontend, AR/EN, both locales, `Pagination`/`DataTable` for the Pending list, the report section already exists in S4-R1) only invokes the server operations.

## 11. Test plan

PostgreSQL integration tests on the isolated 5433 cluster ONLY (never 5432; destructive tests only there), table-driven where the space is finite, unit tests for pure parts; every slice below lists mutation proofs that must FAIL the new tests (a mutant that is not caught is a finding, as in the S4d3 reviews: a combined mutation that fails some tests does not show each guard is covered, so mutants are run individually):
1. Re-run happy path per Pending class A cause (mapping approved later, period reopened/created later): exactly one draft revenue journal, correct date/branch/creator, audit event, derived state moves from Pending to effect-pending, then satisfied after posting. Mutants: skip replay lookup; skip period gate; use the approver as creator; skip the issue-version check; call the COGS decorator.
2. N-1: Pending-revenue document with COGS draft and record: re-run leaves exactly one COGS journal and one record; the decorator is never invoked (source scan).
3. Idempotency: same key twice; different key after satisfied; concurrent double submit (two connections) leaves one journal; unique-key violation mapped to the stable code.
4. Class B stays Pending after a re-run (no write, same reason); mutants: a rounding fix-up (must be caught by the inexact fixtures).
5. Fail closed: empty registry, wrong type, wrong status, class D, cross-company id (company isolation), missing permission, wrong revision (optimistic concurrency).
6. Rollback at every step of the operation (the fault-injection seams of the S4d3-5h M-1 deferred tests are shared: that list is an activation prerequisite and these tests reuse it).
7. Concurrency tests of section 8 (the 5j issue-journal FOR SHARE test is a prerequisite and is delivered with slice R2, closing INTEGRATION-STATUS 5j item (b)).
8. S4b agreement: the S4-R1 report section and the period-close probe agree before and after recovery (no change to the SQL; a single definition is kept).
9. Authorization adversarial tests: the approver cannot perform a class B resolution on their own document (if Q4 adopts the rule); a user with only `.view` cannot recover; no permission is added to any preset (a catalog test pins "granted to no preset").
Reporting rule: only tests actually executed are reported; source, mock and real-backend evidence stay separate. Counts in the PostgreSQL registry and pinned migration counts are re-reconciled per slice.

## 12. Slices (each independently reviewable; one migration PR at a time)

| Slice | Content | Migration | Depends on |
|---|---|---|---|
| R0 | This design reviewed independently (docs). | none | none |
| R1 | Pure part: recovery classifier (maps a derived reason to class A/B/C/D) and the refusal-code set with AR/EN texts; unit tests incl. exhaustive reason-to-class table (every code in `CommercialAccountingPendingReasons.All` and the effect codes must map; unmapped fails closed to D). | none | R0 |
| R2 | Recheck (5.1) plus the 5j concurrency test (activation prerequisite (b)) and the L-4 stable code; read only. | none | R1 |
| R3 | Re-run operation (5.2) for the revenue event with the N-1 handling (6.1), audit event, idempotency, locks (section 8), permission `recover`. Test-composition registry only; production registry stays empty until S4d-8. | none expected (catalog-only code; audit event id is a code constant; NOT VERIFIED that the event registration needs no schema change, to be confirmed in R3 review) | R2, Q4, Q6 |
| R4 | Re-run for the COGS key / re-creation of a cancelled reclass journal. | none expected; whether a cancelled reclass needs a new attempt record uses the existing attempt column (NOT VERIFIED) | R3, **[DEPENDS P1-2]**, S4d3-5k for the end-to-end path (blocked on OQ-A, P1-4) |
| R5 | Class B resolution (cancel with reversal, and/or force-clear). | A stored resolution record and its guards would be a NEW migration. It is NOT in the list D-354 authorizes (recognized-amount and invoice-link records, cancellation and late-link guards, clearing account config, per-issued-line cost-holder and accounting-event records, mapping/account validation); the nearest item is "required cancellation and late-link database guards", but a recovery decision record is not obviously covered: NOT VERIFIED, so a separate owner authorization is requested (Q7). If implemented, it goes in the ledger of `docs/OWNER-DECISIONS-2026-12-02.md` Addendum 2 B1 individually, one migration PR at a time, with the database-safety review, migration tests, concurrency tests and rollback planning D-354 requires; historical data never deleted or rewritten. | Q1, Q2, Q7 |
| R6 | Shared frontend (Pending list actions, reason texts in AR and EN, dialogs, screenshots in both locales at the three sizes, Web and Tauri), built once. Assigned per `docs/COORDINATION.md` (NOT VERIFIED which track). | none | R3 contract |
| R7 | Activation prerequisites check (S4d-8): wiring tests of the production registration that include the recovery (the inert/empty registry assertion is replaced consciously, not weakened). | none | all above, P1-1, P1-3 |

## 13. Dependencies on open owner decisions

* **P1-1** (which document carries the revenue in separate mode with both types invoice-based; slice 5i): shape 2 stays `accounting_trigger_unresolved`, a fail-closed class A/B hybrid. The recovery of a shape-2 document is undefined until P1-1 is answered; this design treats `accounting_trigger_unresolved` as class A only when the cause is a mapping that can be approved, and otherwise as not recoverable. **[DEPENDS P1-1]**
* **P1-2** (permission for the manual re-creation of a cancelled reclass journal): R4 and the permission naming of section 4. Recommended there: new catalog-only `company.commercialaccounting.recreate`. If A is accepted, a separate `recover` (re-run of revenue) code should be considered consistent with it. **[DEPENDS P1-2]**
* **P1-3** (which snapshot allocates delivery revenue; partial-delivery rounding Pending, with "an audited operator override" among the options): the delivery Pending class (`accounting_residual_negative`) and any operator override are exactly the force-clear/resolve of 5.4. The recovery design here supplies the mechanism but takes no side on whether accept-and-document, change the allocation, or an override is chosen. **[DEPENDS P1-3]**
* **P1-4** (D-354 L5, scope of the guard-function approval for 5k): the end-to-end COGS path and R4 testing with a real differing C. **[DEPENDS P1-4]**
* D-351: exact representability stays; no rounding rule; migration needs its own approval.

## 14. Open questions for the owner (options and recommendation; NOTHING here is decided)

* **Q1. What may be done with a class B document (inexact or zero-value revenue) that is approved and has issued stock?**
  A. Nothing: it stays Pending, blocks the close; the accountant posts a manual journal under the normal journal workflow and, because the derived state only recognises the keyed journal, no manual journal clears it (the document blocks the close permanently). B. Allow an audited, permissioned "resolve with a linked manual journal": a journal the accountant creates under the document's key through a controlled operation and posts normally (no new rounding rule: the accountant decides the amounts). C. Allow "resolve without revenue" (recorded decision, no journal): an accounting policy that leaves an issued sale unrecognised.
  Recommendation: B, because it keeps the amounts in the accountant's hands, uses the existing ledger and key, and needs no stored resolution state; C only with an explicit accounting rationale. Needs the owner because it is an accounting policy (D-351).
* **Q2. May an Approved document with issued stock be cancelled by recovery (reversing the stock issue and journals, voiding the number)?**
  A. No (cancel stays blocked by `document_has_effects`; correction is by a return/credit document, a business workflow outside this design). B. Yes, for class B only, through the existing stock reversal and journal reversal paths with mandatory reason and separation of duties. Recommendation: A for Release 1 (smaller, no new business workflow), B as a follow-up after the stock-reversal semantics for commercial documents are read and reviewed.
* **Q3. After a Reversed revenue journal (key kept, D-327), may a corrected revenue be created?** A. No; the correction is a separate manual entry (as Q1 B). B. Allow a new attempt with a new key suffix (changes D-327 and the key scheme). Recommendation: A.
* **Q4. Permissions and separation of duties.** A. New catalog-only `company.commercialaccounting.recover` (re-run) granted to no preset, plus `...resolve` for class B, approver may not resolve their own document. B. Reuse `...approve` for both. C. One `recover` code, four-eyes via the approval framework. Recommendation: A (the OQ-7/P1-2 pattern); the owner confirms the names.
* **Q5. N-1(b): should a configuration Pending of the revenue that also leaves the COGS account unresolvable refuse the approval (today, fail closed) or degrade to Pending?** Recommendation: keep refusing; the approver fixes the mapping and approves again. Technical choice recorded for confirmation, not an accounting rule.
* **Q6. Zero-value revenue of a direct invoice.** The owner answered option 2 (record without journal) for the S4d-6 recognition and reconciliation records only (OWNER-S4D-6-ZERO-VALUE); D-348 3(c) leaves a zero-value direct invoice Pending `accounting_zero_value_event` (OPEN, listed for S4d-8). Extend option 2 to the direct invoice (then class B zero-value disappears and no recovery is needed), or keep Pending? Recommendation: extend, because the same rationale applies and it removes a permanent close blocker; the owner decides.
* **Q7. Migration for a stored resolution record (R5 only).** Is it covered by D-354 or does it need its own authorization? Recommendation: treat as NOT covered and request authorization only if Q1 or Q2 chooses a stored-state option; with Q1 B and Q2 A no migration is needed.
* **Q8. Display of the pending reason (D-348 3(f), plan note L7).** Reasons are derived and not stored; recovery needs them in the UI. Recommendation: derive on demand (no storage), already how S4b works.

## 15. NOT VERIFIED list

The existing commercial-document permission names; the idempotency-key mechanism of the commercial service; whether the audit event catalog needs registration beyond a constant; the stock-reversal semantics for a commercial document with a posted issue journal; which field records the inventory accounting version used by a stock posting; whether the framework has a reusable four-eyes approval for this duty; the exact S4b sequence (revenue recovered then posted then cogs stage) by a test; the extension of the zero-value answer to a direct invoice; hosted CI at the exact head of this document (docs only; see the PR).
