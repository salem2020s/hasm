# Phase 3.13 S4d-5b: delivery revenue posting (design)

Status: DESIGN PROPOSAL (team, 2026-12-08), docs only. No code, no test, no migration file, nothing activated, no decision row. Backlog item A-3 (`docs/ROADMAP-BACKLOG-2026-12-08.md`); closes OR-17 of `docs/OWNER-DECISION-REPORT-3.13-2026-12-08.md` (class TECH, team). Nothing here is an owner decision; the few choices the sources leave open are in section 8 and marked OPEN.

Sources read: OR-17 in the owner decision report and in `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md`; `docs/PHASE-3.13-S4D-6-DESIGN.md` (sections 3.4, 5, row S4d-5b); `docs/PHASE-3.13-S4D-6-ZERO-VALUE-ADDENDUM.md`; D-204, D-353, D-471 (P1-3) in `docs/DECISIONS.md`; migration 0053 and `CompanySchema.RevenueRecognitionRecord.cs`; `RevenueRecognitionRecordStore.cs` and `CommercialRevenueAccountingEffect.cs`. `docs/ACCOUNTING-REFERENCE-PLAYBOOK.md` (delivery with unbilled receivable: Dr unbilled receivable, Cr sales, IFRS 15 paras 31 and 38, D-350 wording; the design adds no rule beyond it); `0045_company_execution_integrity.sql`, `CompanySchema.DocumentLink.cs`, `CompanySchema.CommercialDocumentSnapshot`, `CommercialDocumentService.Execution.cs` (`LockExecutionAsync`), `DocumentLinkService.cs` and `.InWork.cs`, `CommercialDocumentService.cs` (approval tail), and the independent review of PR 649 (the review record of PR 649, `docs/review-records/PR-649-review.md`, cited by PR number because it is not yet merged), whose findings this revision applies. Status marks: VERIFIED = read in the file named; NOT VERIFIED = not read or not run.

## 1. Conclusion (OR-17)

A 5b implementation fits WITHOUT a new migration; migration 0053 suffices for the record (see section 4 for the evidence and its limits). The work is code only: a kind-1 write path and an extended prior read in the record store, the delivery branch of the revenue effect, and tests. It stays inert (ClearingEnabled false, no production registration) until S4d-8. OPEN questions in section 8 do not change this conclusion; only Q-5b-3 could, and its default keeps it.

This is a design finding, not an accounting decision. It rests on reading 0053 and the code; the 5b implementation PR must re-run the table checks in section 4 against a real 5433 cluster (NOT VERIFIED here: nothing was run).

## 2. Scope

In: the delivery of a symmetric (2,2) separate-mode pair posts revenue and the unbilled receivable (Dr unbilled receivable U, Cr revenue, per the carrier matrix) in the approval transaction, and writes the kind-1 record (header per attempt and one line per delivery line) in the same transaction. Amounts are allocated from the approved ORIGINAL order-line terms (D-471 P1-3).

Out: the invoice-side reconciliation (S4d-6d, kind 2, already designed), returns and credit notes (S4f), the D-351 recovery path, the rounding method for partial events (OR-2, section 8 Q-5b-4), tax (the judge keeps Pending for taxed documents), activation (S4d-8). Direct-mode invoice revenue already posts today and is untouched.

## 3. Current state (VERIFIED by reading)

- The pure planner and judge exist (S4d-5a, D-353): proportional allocation from approved snapshots, residual on the final event, finality derived from `PriorQuantity + EventQuantity == Quantity`, over-allocation refused. The judge returns Ok for the delivery event of a symmetric (2,2) pair with no tax and the accounts present, else Pending `accounting_configuration_missing`.
- `CommercialRevenueAccountingEffect.ApplyAsync` returns Pending `accounting_delivery_revenue_disabled` for any role other than a direct-mode invoice, so a delivery posts nothing today. The comment there says the missing input is the cumulative recognised gross and discount per source line.
- Migration 0053 is merged and holds the kind-1 and kind-2 record (two append-only tables, deferred outcome-aware check, late-link and cancel guards). Nothing writes kind 1 yet: `RevenueRecognitionRecordStore` has `InsertHeaderAsync` (generic over kind) and `InsertReconciliationLineAsync` (kind 2 only), and no kind-1 line insert.
- D-353 recorded the open reading (OQ-1 of the S4d-6 design): allocate from the ORDER line, not the delivery's own sealed quote. D-471 P1-3 (owner) decided the order line's original terms. OQ-1's recommended default and P1-3 agree.

## 4. Does 0053 suffice? Evidence

Question (OR-17): must the order-line reference be stored beyond 0053?

What the planner needs per delivery line: the order line's approved gross, discount, net and quantity; the prior cumulative quantity, gross and discount recognised against that order line by earlier recognitions.

| Need | Where it is | Evidence |
|---|---|---|
| Recognised gross, discount, net, quantity, final flag of an earlier delivery line | kind-1 line columns Quantity, Gross (`c_355ab605`), Discount (`c_426d4996`), Amount (net), IsFinal (`c_2d976b12`) | `CompanySchema.RevenueRecognitionRecordLine`; 0053 header text. VERIFIED |
| Which delivery line, and its physical issue | `DocumentLineId`, EventId and EventLineNo (goods); LinkId NULL for kind 1 (0053 CHECK) | same file and 0053. VERIFIED |
| Which order line a delivery line executes | document link table `t_9551bdbe` (`CompanySchema.DocumentLink`): `FromLineId` = the order line (source), `ToLineId` = the delivery line, `Kind` = 1 (Fulfils; `CommercialLinkKind { Fulfils = 1, Invoices = 2, Returns = 3, Amends = 4 }`). Links are created from the stored sources after the status update and before the effects, so they exist when the 5b effect runs | VERIFIED by the independent review (L-1). The read must filter Kind = 1 and refuse (Pending) unless exactly one such link exists per delivery line |
| The order line's original approved terms | the commercial document LINE table `t_33fca2e4`: `PricingSnapshot` (`c_e9275526`, serialized pricing snapshot whose `Result` is `PricingResult`: ListUnitPrice, DiscountPercent, NetUnitPrice, LineNet), `PricingHash` (`c_7f4ef4e3`), `LineNet` (`c_75d6f071`), written by `WriteQuoteAsync` at SUBMIT only; the lines are locked afterwards | VERIFIED (L-2). Gross and discount amounts are NOT stored columns: 5b deserializes the snapshot (hash-checked against `PricingHash`) and reuses the existing exact derivation (list price times quantity), else Pending `accounting_snapshot_not_representable` |
| Prior cumulative per order line | derived: kind-1 lines whose delivery line links (Kind 1) to that order line, counted by the rule of 5.1 step 4 | no stored aggregate needed |
| One recognition per delivery line, whole quantity | 0053 line guard (whole quantity, one live line per document line and per event line) | 0053. VERIFIED |
| Idempotency and a stable key | header PK (document, kind, attempt), kind-1 key CHECK `commdoc:<document>:accounting:revenue`, journal UNIQUE | 0053. VERIFIED |

Result: the order-line reference is NOT stored in the record, and does not need to be: it is derivable through the Fulfils link and the order's sealed line pricing, and the prior gross, discount and net are stored on the kind-1 lines. A second copy would be redundant and could drift. D-354's list needs no new row for 5b and OR-9 is not engaged.

Limits (each fail-closed): (a) no Kind-1 link or more than one per delivery line: 5b stays Pending; (b) a snapshot that does not hash-check or derive exactly: Pending `accounting_snapshot_not_representable`; (c) if either proved structurally impossible, the fix would be an additive record column inside D-354's recognized-amount list, handled per OR-9 (Q-5b-3), and 5b stops there.

Unstated-before limit (L-4): no SQL guard bounds the sum of kind-1 quantity, gross or discount per ORDER line across deliveries, and the kind-1 `IsFinal` flag is not derived in SQL (the cumulative checks of 0053 are kind 2 only). Over-recognition across deliveries is prevented only by the service (planner plus the id-ordered lock of 5.3) and by the 0045 Fulfils link-quantity guards. This does not change the conclusion (no source requires a SQL guard; adding one would be a new migration under OR-9), but it makes the two-session test of section 6 mandatory.

## 5. Design

### 5.1 Flow (inside the delivery's approval transaction)
1. Locks: nothing new. Step 4 of `LockExecutionAsync` already locks, through `DocumentLinkService.LockLinesAsync` (`ORDER BY id ... FOR NO KEY UPDATE`), the approving document's lines and every source (order) line in ONE statement in id order, after the source documents FOR SHARE and before any sum is read, which is the 0045/0030 order. 5b REUSES it, takes no second lock and never locks in line-number order.
2. Judge the event (existing judge). The existing effect maps every planner refusal to Pending (nothing posts, the approval and the stock issue continue); only malformed input throws. 5b keeps that mapping: planner refusals (including `accounting_event_exceeds_document`) give Pending, never an aborted approval. An exceeded quantity cannot normally occur because the 0045 Fulfils link guards already bound the delivered quantity by the order line; the check is defence in depth.
3. Per delivery line: read the order line through its Kind-1 link, deserialize its sealed pricing (section 4), and read the prior recognitions of that order line (step 4).
4. Prior rule (two meanings of "live" kept apart). `StoredRecognition.IsLive` (outcome 2, or journal Posted and not reversed) is the test the kind-2 reconciliation needs and is NOT the prior test. The SQL guards use "outcome 2 or journal not Cancelled". For prior, 5b counts EVERY non-cancelled kind-1 line, including Draft and Reversed journals: a Draft recognition already consumed the quantity, and counting only Posted ones would let a second delivery recognise it again before the first posts; a Reversed one stays prior until the S4f or D-351 path decides. Fail closed. Code-only work this implies: extend the store read (`StoredRecognition` carries only Quantity and Net today) to Gross and Discount and to the order-line join, and add the kind-1 line insert.
5. Plan with the existing pure planner (lines, `NoJournalRequired`, or a refusal handled per step 2).
6. Outcome 1: create the journal through the existing journal service with the key `commdoc:<delivery>:accounting:revenue`, then insert the kind-1 header (attempt from `NextAttemptAsync`) and its lines. Outcome 2: header and lines, no journal, zero reason per the addendum section 3.
7. The deferred 0053 check validates at commit (balanced, key, amount equals the recorded amount); a mismatch aborts the approval.

### 5.2 Idempotency and source key
- Event key `commdoc:<delivery>:accounting:revenue` (0053 CHECK); journal source key UNIQUE among non-cancelled journals; header PK allows one live attempt per document, a new one only after the previous journal is Cancelled.
- Replay: in the real approval a replayed effect result aborts the approval with `accounting_effect_inconsistent` ("a document is approved once"); the effect-level replay lookup (`FindJournalAsync` in the revenue effect) is a defence, not an idempotent success path. 5b does the same: a replay is detected and aborts; no second journal or header is ever written. A journal without a header, or an outcome-1 header without a journal, is the inconsistency the S4d-6 design maps to `accounting_effect_missing` and the derived finding; 5b never repairs it (recovery is D-351).

### 5.3 Concurrency
The id-ordered FOR NO KEY UPDATE of 5.1 step 1 is the only serialization point: two deliveries of one order line lock the same order line row, so the later transaction waits for the lock and then reads only the earlier one's committed rows under READ COMMITTED, as 0053 already requires. Because SQL does not bound the per-order-line cumulative (section 4, L-4), the two-session test on the 5433 cluster (section 6) is the proof and is mandatory.

### 5.4 Period gate and reversal
- Period: the approval already runs the fiscal period gate on the document date (period row held FOR SHARE before the effect) and the effect repeats it as defence in depth. A closed period therefore aborts the delivery together with its stock movement, exactly as for direct invoices. Leaving the delivery Pending instead would let stock move without revenue and is a workflow change, not a 5b option (former Q-5b-2 is moot).
- Reversal and cancellation: 0053's cancel guard blocks a delivery with a live kind-1 header or an uncancelled keyed journal from leaving Approved or changing party, currency, date or mode. A cancelled journal frees the key; attempt n+1 comes only through the recovery path (D-351, not pre-empted). 5b adds no reversal logic.

### 5.5 Inertness
No production registration of the delivery branch, `ClearingEnabled` stays false, and the judge's Pending `accounting_delivery_revenue_disabled` stays the production result; the 5b code runs only in a test composition, as 6d does for the invoice side. S4d-8 activates.

## 6. Tests required when implemented
Pure and unit: planner with record-derived prior; Pending paths (no or several Kind-1 links, source order line or order linked by Amends in either direction, hash mismatch, non-representable snapshot, exceeded quantity). PostgreSQL integration on the isolated 5433 cluster only: header and lines persisted with the journal; deferred check failure aborts; replay aborts with `accounting_effect_inconsistent` and writes no second journal or header; MANDATORY two-session test of two deliveries of one order line (id-ordered lock reuse, no duplicate or over-recognition); a Draft first journal counts as prior; a Reversed one counts as prior; closed period aborts and leaves no record; zero-value outcome 2; cancel guard blocks; a delivery after a cancelled attempt stays refused without recovery. Independent accounting and security review before merge.

## 7. Dependencies
S4d-6c (0053, merged), S4d-6a and 6d (planner and reconciliation), OQ-1 recorded (D-471 P1-3). Activation depends on OR-2 (partial rounding, DECIDED as owner direction D-472 P1-3 "cumulative allocation"; its pinned measurement and inert planner variant are backlog row A-1 of `docs/ROADMAP-BACKLOG-2026-12-08.md`, the "168 of 5,670" figure is NOT VERIFIED) and on S4d-8.

## 8. Questions for the owner and recorded items

Only Q-5b-3 and Q-5b-5 are genuine owner items (OPEN). The others are recorded so they are not asked again.

| # | Item | Status and recommended default | Owner needed |
|---|---|---|---|
| Q-5b-3 | If the Fulfils link or sealed pricing cannot be read exactly (section 4 limits), may a record column be added? | OPEN. Default: no; 5b stays Pending and the need is reported. A column is a recognized-amount change inside D-354's list, handled per OR-9 (OPEN, backlog row 5). | Per OR-9 |
| Q-5b-5 | Tax recognition on deliveries; non-base currency; fractional minor units. | OPEN. Default: stay Pending (judge keeps tax Pending; `accounting_snapshot_not_representable`); no new capability in 5b. | Yes for tax on deliveries (S4d0 matrix) |
| Q-5b-1 (narrowed) | Terms for later deliveries after an approved order is amended. | Largely answered by code: pricing is written only while a document is a draft, an approved order's terms never change, and an amendment is a separate non-executing document (`Amends` link, kind 4). Remaining case: a delivery whose source is an Amends-linked replacement order after a partial delivery of the original; no code path for it was read (NOT VERIFIED). Default (fail-closed, M-6): Pending when the source order line has any Amends link in either direction, or its order is itself an Amends target. Otherwise a replacement order after a partial delivery would post the replacement's terms with zero prior recognition, a silent reprice and double recognition contrary to D-471 P1-3. Outside that case 5b reads only the Kind-1 (Fulfils) source line and stays Pending when it finds none or several. The earlier default "refuse if terms differ from a prior kind-1 line" is dropped: kind-1 lines store gross, discount and net, not terms, so it cannot be evaluated. | No, unless a replacement-order workflow is wanted |
| Q-5b-2 | Closed period | MOOT: existing behaviour aborts the approval (5.4). | No |
| Q-5b-4 | Rounding of partial events | DECIDED by D-472 P1-3 (OR-2 OWNER-DIRECTION): cumulative allocation. Recorded as dependency (section 7), not a 5b choice. | No |

## 9. Risks
The shared id-ordered lock (5.3) is the one concurrency point and, with no SQL cumulative guard, must be proven by the mandatory two-session test. The prior-recognition join adds a read per delivery line, bounded by the kind-1 lines of one order line. Acceptance of 5b alone proves nothing about activation (OR-2, S4d-8, V-12).

## 10. Implementation notes (S4d-5b code, PR 675; inert, no migration, no decision row)

Recorded so the reviewer and the S4d-8 activation can see where the code goes beyond or differs from the sections above. Nothing here is an owner decision; every item is fail closed.

1. Switch: `CommercialRevenueAccountingEffect(..., recognizeSeparateDeliveries: false)`; only a test composition passes true (a unit test scans that no production source does, and that the production registry is empty). The judge and the default stay `accounting_delivery_revenue_disabled`.
2. Code: `CommercialDeliveryRevenueDecision` (pure: planner variant A default only, every open point Pending), `CommercialDeliveryRevenueEffect` (reads, journal, record, audit), the kind 1 line insert, the Fulfils-link read and the prior read in `RevenueRecognitionRecordStore`. No second lock: the effect runs after the approval's own locks.
3. Pending codes reuse the existing ones (`accounting_snapshot_not_representable`, `accounting_tax_not_supported`, `accounting_currency_not_supported`, the planner codes); no new code, no new text.
4. Beyond the design (all refusals, never a new rule): (a) an order line that is also executed through a DIRECT-mode invoice (Fulfils or Invoices link into a role 1 document in mode 1) keeps the delivery Pending, because that recognition happens at the invoice and is not in the kind 1 prior; (b) two lines of one delivery on one order line stay Pending (each prior would ignore the other); (c) an order document or line that is ANY end of an Amends link (either document end, either line end) stays Pending (a superset of the M-6 default); (d) a prior that cannot be attributed to one Fulfils link per delivery line, or that disagrees with the order terms, stays Pending instead of throwing; (e) an earlier cancelled attempt is refused as `accounting_effect_inconsistent` in the replay step (only attempt 1 is written; recovery is D-351); (f) the order must be approved, non-executing, in the delivery's currency and untaxed (document tax total 0), and its snapshot must hash-check, pass the pricing verifier, carry the stored line net and have been priced for the stored line quantity.
5. Correction of section 5.3 and 6 ("the id-ordered lock is the only serialization point"): the approval transaction is serialized by SEVERAL independent layers (the company advisory lock of step 1, the id-ordered line lock of step 4, the order line locks of the 0030, 0045 and 0052 link triggers at link insert, and the audit chain lock taken at the Approved event, before the effect). A full-approval race cannot isolate the line-lock reuse: removing it, or the advisory lock and the trigger locks as well, leaves that test green (measured). The mandatory proof is therefore the EFFECT-level two-session test (`CommercialDeliveryRevenueConcurrencyTests`): it drives the effect from two real transactions that take the lock through the SAME production method as step 4 (`DocumentLinkService.LockLinesAsync`) and shows the second cannot enter before the first commits and reads it as prior; a control without the lock shows the second does enter; making `LockLinesAsync` a no-op fails the test (measured). The prior read is proven separately: removing it fails five tests.
