# ESC-1 and ESC-2: accounting design (shape-2 recognition at control; right of return)

Status: DESIGN ONLY (docs). No code, no migration drafted as SQL or numbered, nothing activated, no protected file touched, no owner decision changed. Written 2026-12-10 by a Claude design agent on the owner directive to resolve ESC-1 and ESC-2 of `docs/OWNER-DECISIONS-FINAL-2026-12-10.md` section 2a (branch `origin/docs/owner-package-delegation`). Agent design, NOT a professional, legal or human accounting sign-off; no IFRS compliance is claimed (D-550); IFRS is the design reference; Syrian applicability R-01 stays PENDING-EVIDENCE. An independent accounting review (separate agent, Opus, full document) is REQUIRED before any slice below starts; it is commissioned by the lead and is NOT done.

Classes (as section 2a): MAT mandatory treatment for an IFRS-applying entity; LAW Syrian legal requirement; POL configurable business policy; ENG engineering decision (D-048); AUTH protected authorization (migration, protected file, permission preset, owner-reserved decision).

## 0. Sources

Read for this document on 2026-12-10 (www.ifrs.org, IFRS Foundation, 2026 issued HTML edition, international, no sign-in): IFRS 15 https://www.ifrs.org/content/dam/ifrs/publications/html-standards/english/2026/issued/ifrs15.html, paras 38(a)-(e), 55, 56 (first sentences), 105, 106, 107, 108, 109, B20, B21, B22, B23, B24, B25, B26, B27. Effective date (para C1, as recorded in S-2): annual periods beginning on or after 2018-01-01. Only generic standard text was requested; no project data was sent.
Reused, not re-read (cite ids): S-2 and the OR-1 entry of `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md` (IFRS 15.22, 31, 38, 47, 73-74, 105-108, C1; IAS 2.10-11, 25-26, 34, 36, 40); playbook S01 (IAS 2 paras 9-11, 23-34, 36), S02 (IFRS 15 paras 50-59 targeted, B20-B27); AR-12, AR-13, AR-24 (ENG proposals, not authority); owner package section 2a P6, P7 (ESC-1, ESC-2 statements and journals).
NOT read, therefore NOT relied on: IFRS 15.24 (customary practice creating promises), 15.53 (estimation method; the S02 pointer covers 50-59 as a targeted review only), B28-B33 (warranties), IFRS 9 (impairment of receivables and contract assets, 15.107-108 refer to it; P14 gap), every Syrian text (R-01..R-08).

## 1. Protected decisions involved (restated, not re-opened)

| Ref | Text used |
| --- | --- |
| D-471 P1-1 A | "in separate mode with both document types invoice-based the INVOICE carries the revenue event at its approval and the delivery document carries none (shape 2; prevent duplicate revenue recognition ...)" |
| D-527 ODP-02 A | revenue follows transfer of control (15.31, 15.38), cost follows IAS 2.34; the carrying document must not dictate the date; no duplicate revenue; closed periods intact; cross-period without approved design stays Pending |
| D-537 Q-1..Q-3 | control date only from verified control evidence; per-amount classification receivable (unconditional) vs contract asset (conditional), never blanket; revenue and COGS at actual control dates; unsupported cases Pending (owner policy) |
| D-546 QE-1, QE-3, QE-5 | QE-1 A per-delivery append-only evidence record; QE-3 "no" (no cross-period posting); QE-5 no multi-date invoices |
| D-548 (O2) | cost held in KC while revenue genuinely Pending; revenue and COGS atomic at ck; inventory movements preserved |
| Shape-2 design (`docs/PHASE-3.13-SHAPE2-O2-DESIGN.md` 13) | OQ-1 cancel a HELD invoice and re-issue dated in p(ck); OQ-2 recommended B (conditional right Pending, no exit); OQ-3 P-2 blocker forcing an invoice dated inside p(ck) |
| D-350 Q1, Q10 | delivery-based: at invoicing "Dr receivable / Cr unbilled receivable ... Never recognize revenue twice. Refuse unreconciled differences"; accounts = invoice type's receivable, delivery type's unbilled receivable |
| D-327 | derived Pending: a document REQUIRES the revenue event only when its own approval is the declared trigger (1 invoice, 2 delivery); keys per document; a Reversed journal keeps its key |
| S4d-8 Q1, Q3 (recovery design, `origin/feature/3.13-s4d8-r2`) | class B resolution and post-reversal correction stay owner questions (unchanged here) |
| AR-24 (playbook) | "Do not book expected-return model outside approved scope without review" |

## 2. ESC-1: the conflict, precisely

Terms as the shape-2 design: ck control date from evidence, i invoice date, p(x) period, KC commercial issue counter. D-471 makes the invoice the only carrier; QE-3 forbids a posting into p(ck) from a later period; so a delivery evidenced 28 Mar and invoiced 5 Apr has no permitted posting. Every designed exit is forbidden by this directive or is permanent Pending: OQ-1 re-dates the invoice; OQ-3 forces invoicing inside p(ck) (and leaves never-invoiced evidenced deliveries with no exit); OQ-2 B keeps a conditional right Pending forever. MAT (15.31, 15.38, IAS 2.34): revenue and cost belong to p(ck) whatever the invoice date. The conflict is between a carrier POL (D-471) plus a posting POL (QE-3) and MAT timing.

## 3. ESC-1 options

| Option | Mechanism | Accounting result | Verdict |
| --- | --- | --- | --- |
| R (recommended) | The verified, attested control evidence is the recognition trigger for shape 2: one recognition event per evidence record (per line where needed), dated ck, posted in p(ck) while it is Open; amount from the sealed original order-line terms (D-471 P1-3); right classified per amount (D-537 Q-2). The invoice never carries revenue: it only reclassifies and reconciles (D-350 Q1 pattern). | Correct period; no re-dating; no forced invoicing; conditional rights get the 15.107 path; P-2 unnecessary | Needs AP-1..AP-8 |
| B | Keep the invoice carrier; amend QE-3 to allow the later invoice to post at ck into an Open p(ck) (5i 15.4 design) plus OQ-3 P-2 | Correct only if p(ck) is still open when the invoice comes; close of p(ck) waits for invoicing; never-invoiced deliveries deadlock; conditional rights still need a path | Not recommended |
| C | Status quo (Pending, OQ-1/OQ-3 exits) | Re-dating or permanent Pending | Rejected by the directive |

## 4. ESC-1 design (option R)

4.1 Rules. (1) MAT: for a shape-2 line, revenue and its COGS are recognised once, dated ck, in p(ck) (15.31, 15.38, IAS 2.34). (2) MAT: an unconditional right (only the passage of time, 15.108) is a receivable even before invoicing; a conditional right is a contract asset (15.107); presented separately (15.105; other labels allowed with enough information, 15.109); never a blanket classification (D-537 Q-2). (3) ENG: recognition is created by the attestation act that completes the evidence record (QE-1 A, P-SOD D-553 unchanged), inside one transaction with the O2 pair (D-548 preserved: cost leaves KC only beside its revenue). (4) ENG: capture gate of shape-2 design 6.3 unchanged (ck >= issue date, ck <= entry date, p(ck) Open, FOR SHARE); a true control fact for a closed period needs the existing exceptional reopening, never a different date. (5) MAT/ENG: the invoice date is immutable once approved and is never chosen to make a period closable; invoice approval posts no revenue. (6) ENG: one recognition key per (evidence record, line); exactly one live recognition per evidenced quantity; the invoice reclass key per (invoice, line); unreconciled amount differences REFUSED (D-350 Q1). (7) POL/ENG: invoicing a quantity not yet recognised (billing before control) is REFUSED in Release 1 (`invoice_quantity_not_yet_recognised`, new) instead of HELD; the 15.106 contract-liability path is a recorded later slice (ESC1-12), not built. (8) Tax: amounts exclude tax (15.47); the tax point stays with the invoice under the gated S4d-7 design until Syrian law is read (LAW, PENDING-EVIDENCE); nothing here moves tax.

4.2 Accounts (POL, chart policy, owner): receivable (billed), unbilled receivable (receivable class, unconditional, not invoiced), contract asset (conditional). Option K1 (recommended): three account roles on the mapping line (the D-350 unbilled account is reused ONLY for the unconditional role; a new contract-asset role; mapping rule `unbilled_account_not_allowed` of 5i 15.2 lifted for shape 2); needs migration M-5 (Class B). Option K2: unconditional posts directly to the billed receivable account (no reclass at invoicing; party ledger derives "delivered, not invoiced" from the recognition link) and the D-350 account serves as contract asset; no new column, but changes the meaning of the D-350 account for shape 2. Consistency finding (AP-8): D-350 posts ALL delivery-based revenue to the unbilled account, which D-537 Q-2 forbids as a blanket classification if that account is a contract asset.

4.3 State machine (per evidenced line; derived where possible, recorded facts only in M-1/M-3):
`EVIDENCE_DRAFT` -attest (SoD)-> `RECOGNISED_U` (receivable unbilled) or `RECOGNISED_C` (contract asset) or `RECOGNITION_PENDING(reason)` (non-date reason: rounding, tax, configuration; nothing written; blocks p(ck); exit = S4d-8 recovery re-run at ck, ESC1-9). `RECOGNISED_C` -right-unconditional record (append-only evidence event, attested)-> `RECOGNISED_U` (reclass Dr unbilled / Cr contract asset, dated at that event). `RECOGNISED_U` -invoice approval (amount reconciled)-> `BILLED` (Dr receivable / Cr unbilled, dated i). `RECOGNISED_C` -invoice approval-> `BILLED` (Dr receivable / Cr contract asset, dated i: the invoice makes the right unconditional only if payment is then due by time alone; otherwise the invoice is REFUSED as billing a conditional right, ENG fail-closed). Reversal of a recognition journal keeps its key (D-327); correction per S4d-8 Q3 (unchanged, OPEN). Evidence void refused once referenced (5i 15.1 rule 2). Never-invoiced evidenced deliveries (sample, replacement, dispute) are already recognised at their sealed terms; a zero-consideration line takes the zero-value path (mandate (4)); disputes go through returns/credit notes (ESC-2), not through Pending.

4.4 Data model outline (no SQL). M-1 evidence record (shape-2 design 11.2) gains the event kind `right_unconditional` (append-only, ck_right, attestor, reference). M-3 recognition record: evidence id, line, ck, quantity, amount, classification U/C, revenue journal id, cogs journal id, reclass journal ids, invoice link. M-5 mapping-line account role for contract asset (K1 only). Derived probes (code): P-1' recognition pending or Draft blocks p(ck); P-3 pair consistency (unchanged); new report section "contract assets and unbilled receivables by party at date" (S4-R1). P-2 and the OQ-1 exit are withdrawn.

4.5 Journals (JOD, 3 decimals; tax excluded; units 40.000 price, 24.500 cost; delivery issue already posted Dr KC / Cr Inventory at the delivery, D-272).
E1 unconditional, invoice in a later period: 3 units delivered and control evidenced 2026-03-28, payment due 30 days after delivery; invoice 2026-04-05.
28 Mar: Dr Unbilled receivable 120.000 / Cr Revenue 120.000; Dr COGS 73.500 / Cr KC 73.500.
5 Apr: Dr Receivable 120.000 / Cr Unbilled receivable 120.000 (no revenue).
Balances 31 Mar: unbilled receivable 120.000, receivable 0, revenue 120.000, COGS 73.500, KC 0 for this line. 30 Apr: receivable 120.000, unbilled 0, April revenue 0. March can close at month end without waiting for the invoice.
E2 conditional right: order of 5 units, contract: "consideration due only when all 5 are delivered"; 3 delivered with control 2026-03-28 (evidence `conditional`), 2 delivered 2026-04-10, invoice 2026-04-12 for 200.000.
28 Mar: Dr Contract asset 120.000 / Cr Revenue 120.000; Dr COGS 73.500 / Cr KC 73.500.
10 Apr: Dr Contract asset 80.000 / Cr Revenue 80.000; Dr COGS 49.000 / Cr KC 49.000; right now unconditional (`right_unconditional` event): Dr Unbilled receivable 200.000 / Cr Contract asset 200.000.
12 Apr: Dr Receivable 200.000 / Cr Unbilled receivable 200.000.
Balances 31 Mar: contract asset 120.000, receivables 0, revenue 120.000, COGS 73.500. 30 Apr: contract asset 0, receivable 200.000, April revenue 80.000, April COGS 49.000; cumulative revenue 200.000 = 5 x 40.000, COGS 122.500 = 5 x 24.500.
Wrong (tests must make impossible): revenue 120.000 dated 5 Apr (March understated 120.000, April overstated); invoice re-dated to 31 Mar; a second Cr Revenue at invoicing; E2 posted to Receivable on 28 Mar (blanket classification). A second currency example is not needed: amounts are document-currency and IAS 21 rules (P10) are unchanged.

## 5. ESC-1 amendment proposals needing the owner (none applied)

| AP | Decision | Old text | New text (proposed) | Rationale | Affected phases / code |
| --- | --- | --- | --- | --- | --- |
| AP-1 | D-471 P1-1 A | "the INVOICE carries the revenue event at its approval and the delivery document carries none (shape 2 ...)" | "In shape 2 the attested control evidence of the delivery carries the single revenue and COGS event, dated at the verified control date; the invoice carries no revenue and only reclassifies the recognised unbilled receivable or contract asset to the billed receivable, refusing unreconciled differences; duplicate revenue remains forbidden." | MAT 15.31/38, IAS 2.34; removes the only cause of cross-period deadlock | 3.13 5i/O2-4 carrier (`CommercialEventCarrier`, `CommercialRevenueAccountingEffect`, `CogsReclassWriter` dating), S4b, 3.16 |
| AP-2 | D-546 QE-3 "no" | "item 3 no" (no cross-period posting) | "No posting from a document into a period other than its own recognition date; a recognition dated ck is created only while p(ck) is Open; never moved to a later period and never back-dated by re-dating a document." (keeps the protection; clarifies that attestation at ck is not cross-period posting) | without it an attestation entered on 2 Apr for ck 28 Mar could be read as forbidden | O2-2 capture gate, O2-5 |
| AP-3 | OQ-1 (shape-2 design 13; package P6) | cancel a HELD invoice and re-issue it dated within p(ck) | "Cancel an approved shape-2 invoice ONLY to correct a genuinely wrong invoice, with reason, voided number (D-050), audit, separate permission and SoD; never to change its date so a period can close." | directive: no artificial re-dating | `CommercialDocumentService.CancelAsync`, D-075 interim restriction unchanged |
| AP-4 | OQ-2 | recommended B: conditional right Pending, no in-product exit | "A: the two-step contract-asset path (4.3, E2) is built and independently reviewed before Release 1 acceptance; Pending only as interim fail-closed." | MAT 15.105-108; Pending is not a permanent substitute | mapping validation 5i 15.2, M-5, ESC1-4/7 |
| AP-5 | OQ-3 (P-2) | adopt P-2: every evidenced delivery invoiced inside p(ck) or p(ck) stays open | "Withdrawn: under AP-1 an evidenced delivery is recognised at attestation, so no invoicing deadline exists; the blocker is P-1' (recognition pending or Draft in p(ck))." | removes a new business workflow and a forced-invoicing rule | O2-5 probes |
| AP-6 | D-537 Q-3 owner policy | "unsupported cases stay Pending" | add: "each Pending reason has a designed exit verified before Release 1 acceptance (new acceptance item V-16); no reason is permanent" | directive | `docs/VERIFICATION-BACKLOG.md`, S4d-8 activation checklist |
| AP-7 | D-327 (team rule, protected by its activation role) | a document requires the event only when its OWN approval is the declared trigger (1 invoice, 2 delivery); key `commdoc:<id>:accounting:revenue` | add trigger 3 "attested control evidence" for shape-2 types; key per (evidence record, line); item dated ck; "a Reversed journal keeps its key" unchanged | the derived Pending and the probe must see the new carrier, one SQL definition kept | `CommercialAccountingPending.Derived`, `HasPendingAsync`, close probe, S4-R1 |
| AP-8 | D-350 Q10 (consistency) | "Use ... delivery type's unbilled receivable account" for all delivery revenue | "unconditional right: unbilled receivable (receivable class); conditional right: contract asset; per amount" (applies to delivery-based types too, D-537 Q-2) | blanket classification forbidden | shape-1 delivery-based mapping, section 10 reassessment of the shape-2 design |
| AP-9 | 4.1 rule 7 (new POL) | approval of an invoice without evidence is HELD (row 10) | "REFUSED until recognised (billing before control); contract-liability path later" | avoids a receivable-less approved invoice; follows the D-549 refusal pattern | O2-1 classifier row 10 |
Unchanged and confirmed: D-548 O2 (atomic revenue and COGS at ck), D-553 P-SOD, D-554, D-050, D-075, S4d-8 Q1-Q4, Q9, Q10, QE-1, QE-2, QE-5.

## 6. ESC-2: right of return (IFRS 15 B20-B27)

6.1 Interpretation (MAT for an IFRS-applying entity, where a contract grants a return right). B20: control still transfers. B21: at control recognise revenue only for consideration the entity expects to be entitled to, a refund liability, and an asset (with a cost-of-sales adjustment) for the right to recover products. B22: standing ready is not a separate obligation. B23: amount via the variable-consideration and constraint guidance (paras 50-58 via S02; 56 constraint); refund liability for amounts not expected to be kept; updated each reporting date. B24: remeasure the refund liability each reporting date, changes to revenue. B25: recovery asset at the former carrying amount less expected recovery costs (including potential decreases in value), updated each reporting date, presented separately from the refund liability. B26: like-for-like exchanges are not returns. B27: defective-product exchanges follow the warranty guidance (B28-B33 not read: OUT of this design; such returns stay on the ordinary path with review). IAS 2 interplay: returned goods re-enter inventory at the recovered carrying amount and are subject to NRV write-down (IAS 2.28-34, S01); cost of sold inventory follows revenue (2.34).
6.2 Three distinct paths (never merged): (P) expected-return model, only for sales under an active return-right policy; (O) ordinary actual return or credit note without a return right (dispute, goodwill, error): AR-24 path, dated at the return, no estimate; (T) Syrian statutory tax treatment of returns and credit notes: LAW, PENDING-EVIDENCE, INACTIVE; the tax report shows invoices and returns separately, labelled NON-STATUTORY (package P7); the estimate never adjusts tax.
6.3 Journals (JOD, tax excluded). Sale under a 30-day return right, control 2026-03-20: 10 units x 25.000 = 250.000, cost 10 x 15.000 = 150.000, approved estimate 1 unit (10%), expected recovery cost 0.
20 Mar: Dr Receivable 250.000 / Cr Revenue 225.000 / Cr Refund liability 25.000; Dr COGS 135.000, Dr Right-to-recover asset 15.000 / Cr KC (or Inventory) 150.000.
31 Mar remeasurement (estimate now 2 units): Dr Revenue 25.000 / Cr Refund liability 25.000; Dr Right-to-recover asset 15.000 / Cr COGS 15.000.
Balances 31 Mar: receivable 250.000, revenue 200.000, refund liability 50.000, COGS 120.000, right-to-recover 30.000 (250 - 50 = 200; 150 - 30 = 120).
5 Apr actual return of 1 unit (credit note 25.000): Dr Refund liability 25.000 / Cr Receivable 25.000; Dr Inventory 15.000 / Cr Right-to-recover asset 15.000.
19 Apr window expires, no further return: Dr Refund liability 25.000 / Cr Revenue 25.000; Dr COGS 15.000 / Cr Right-to-recover asset 15.000.
End: receivable 225.000, revenue 225.000 (9 x 25.000; April +25.000), COGS 135.000, refund liability 0, recovery asset 0, inventory +15.000.
Variant B25: expected recovery cost 0.400 per unit: asset 14.600 per expected unit, COGS 0.400 higher per expected unit; returned goods below cost: write-down per IAS 2 NRV.
Returns above the liability: the excess follows path (O). Path (O), 1 unit, no return right: Dr Sales returns 25.000 / Cr Receivable 25.000; Dr Inventory 15.000 / Cr COGS 15.000 (if recoverable at carrying amount). Exchange (B26): stock swap only, no revenue or receivable entry.
6.4 Data model outline (no SQL): M-6 `return_right_policy` (versioned, approved with SoD: scope sales type/customer group, window days, refund form cash/credit/exchange, active flag default OFF) and `expected_return_estimate` (version, policy, item category, rate or quantity, basis text, approver, effective date; 100% allowed as an explicit fully constrained choice; activation refused without an approved estimate). M-7 `return_right_position` (per recognised line: quantity under right, window end, expected quantity, status OPEN/EXPIRED/EXHAUSTED) and `return_remeasurement_run` (company, period, estimate versions, journal id, idempotency key per company and period). State: position OPEN -remeasure*-> OPEN -actual return-> OPEN or EXHAUSTED -window end-> EXPIRED (release journal). Run: DRAFT -post-> POSTED; a period with OPEN positions and no posted run at its end date cannot close (new derived blocker `return_right_remeasurement_missing`).

## 7. Classification (what is whose)

| Item | Class |
| --- | --- |
| Recognition at ck; unconditional vs conditional; separate presentation; B21 split; B23-B25 remeasurement; IAS 2.34 | MAT |
| Carrier (AP-1), QE-3 wording (AP-2), cancel scope (AP-3), OQ-2/OQ-3 answers, billing-before-control refusal (AP-9), chart roles K1/K2, return-right policy scope, estimation basis and approver, Release 1 inclusion of ESC-2 | POL (owner) |
| Keys, idempotency, lock order, derived probes, refusal codes, report sections, flags default off, one SQL definition | ENG |
| M-1, M-3, M-5, M-6, M-7 (accounting objects, ODP-01 B Class B), any preset grant, protected guard changes, AP-1..AP-9 | AUTH |
| Tax point, invoice dating rules, delivery/ownership law, tax on returns and credit notes, IFRS applicability | LAW, PENDING-EVIDENCE |

## 8. Regression-test requirements (each with an individually run mutation proof; PostgreSQL tests only on the isolated 5433 cluster)
ESC-1: `Shape2_RecognitionAtAttestation_DatedCk_PairAtomic`; `Shape2_InvoiceLaterPeriod_ReclassOnly_NoRevenue` (mutation: invoice posts revenue); `Shape2_InvoiceDateImmutable_NeverRewrittenToClosePeriod`; `Shape2_ConditionalRight_ContractAssetThenReclass_NoSecondRevenue`; `Shape2_NoBlanketClassification_PerAmount`; `Shape2_UnreconciledInvoiceAmount_Refused`; `Shape2_InvoiceBeforeRecognition_Refused`; `Shape2_AttestationIntoClosedPeriod_Refused`; `Shape2_ExactlyOneLiveRecognitionPerEvidencedQuantity` (concurrency: two attestations, attestation vs close); `Shape2_PendingReason_HasExit` (exhaustive table: every reason maps to an exit, mutation: remove one); `Shape2_PeriodClosesWithoutInvoice_WhenRecognised`; existing OR-1, O2-T1..T13 and D-419 shape-1 tests stay green.
ESC-2: `ReturnRight_AtControl_RevenueNetOfExpected_RefundLiabilityAndRecoveryAsset`; `ReturnRight_RemeasuredAtPeriodEnd_ChangesToRevenueAndCogs`; `ReturnRight_ActualReturn_ConsumesLiability_RevenueUnchanged`; `ReturnRight_WindowExpiry_ReleasesToRevenue`; `ReturnRight_RecoveryAsset_FormerCarryingLessRecoveryCost`; `ReturnRight_ExcessReturn_OrdinaryPath`; `OrdinaryReturn_NoEstimate_NoRefundLiability`; `Exchange_LikeForLike_NoRevenueEffect`; `ReturnRight_ActivationRefused_WithoutApprovedEstimate`; `ReturnRight_CloseBlocked_WithoutRemeasurementRun`; `ReturnRight_RemeasurementIdempotentPerPeriod`; `TaxReport_InvoicesAndReturnsSeparate_LabelledNonStatutory`; `ReturnRight_EstimateNeverAdjustsTax`.

## 9. Slices

| Slice | Content | Migration | Review | Depends on |
| --- | --- | --- | --- | --- |
| ESC-0 | This design | none (docs) | independent accounting review, Opus | - |
| ESC1-1 | Owner answers AP-1..AP-9, K1/K2 recorded (`docs/DECISIONS.md`, register) | none | owner | ESC-0 |
| ESC1-2 | Pure classifier and state table (4.3), codes, AR/EN texts, unwired | none | Sonnet + accounting delta | ESC1-1 |
| ESC1-3 | M-1 evidence record incl. `right_unconditional` event, M-2 guards (shape-2 O2-2/O2-3) | B (individual) | DB-safety + Opus | ESC1-2 |
| ESC1-4 | M-5 contract-asset account role and mapping validation (K1) | B | DB-safety + Opus | ESC1-1 |
| ESC1-5 | Recognition writer at attestation (pair at ck, keys, locks), flag OFF | none | Opus | ESC1-3, ESC1-4, O2-4 parts |
| ESC1-6 | Invoice reconciliation reclass, refusals (unreconciled, before recognition) | none | Opus | ESC1-5 |
| ESC1-7 | Conditional to unconditional reclass operation | none | Opus | ESC1-5 |
| ESC1-8 | AP-7 derivation (trigger 3), P-1', P-3, contract-asset report section | none | Opus | ESC1-5 |
| ESC1-9 | Recovery re-run for recognition Pending (S4d-8 R3/O2-6 retargeted) | none | Opus | S4d-8 R3, ESC1-8 |
| ESC1-10 | M-3 recognition record and pair guards | B | DB-safety + Opus | ESC1-5 |
| ESC1-11 | Shared frontend (attest, right change, contract assets, AR/EN, Web and Tauri, QA gates) | none | Sonnet + design fidelity | ESC1-5..8 contracts |
| ESC1-12 | Billing before control (15.106 contract liability) | TBD | Opus | later, owner scope |
| ESC2-1 | Ordinary returns path (O) in 3.16 (S4d3-6 prerequisite) | per 3.16 | Opus | 3.16 S1 (S3) |
| ESC2-2 | Pure calculators: B21 split, B23 remeasurement delta, B25 asset | none | Sonnet + accounting delta | ESC-0, owner ESC-2 scope |
| ESC2-3 | M-6 policy and estimate (versioned, SoD) | B | DB-safety + Opus | ESC2-2 |
| ESC2-4 | M-7 positions and remeasurement runs | B | DB-safety + Opus | ESC2-3 |
| ESC2-5 | Posting at recognition (shape 1 and ESC1-5 paths), actual return consumption, expiry | none | Opus | ESC2-4, ESC1-5, ESC2-1 |
| ESC2-6 | Period-end run and close blocker | none | Opus | ESC2-5 |
| ESC2-7 | Tax report separation, NON-STATUTORY label (P7) | none | Sonnet | 3.23 |
| ESC2-8 | Shared frontend (policy, estimates, run, positions) | none | Sonnet + design fidelity | ESC2-3..6 contracts |
Activation (each flag): all slices merged, every B migration individually authorized, independent review recorded, AP answers recorded, V-16 met; no flag is a user setting before that.

## 10. Fail-closed meanwhile
Shape 2 stays inactive (no production registration, flag off); cross-period, conditional and control-after-invoice cases stay HELD and their periods unclosable, as built; OQ-1 re-dating and P-2 are NOT built. No return-right model is booked (AR-24); ordinary returns wait for 3.16; the tax report stays non-statutory and refuses statutory use; S4d-7 tax stays gated; no estimate, refund liability or recovery asset is ever posted without an active approved policy and estimate.

## 11. PENDING-EVIDENCE and NOT VERIFIED
PENDING-EVIDENCE: R-01 IFRS applicability to unlisted Syrian entities (D-550); Syrian Civil Code delivery and transfer of ownership; Syrian invoice-dating and tax-point rules; Syrian indirect-tax and consumption-fee treatment of returns and credit notes (S16 announcement only); any Syrian rule on refund obligations to consumers. NOT read: IFRS 15.24, 15.53, B28-B33; IFRS 9 (contract-asset and receivable impairment). NOT VERIFIED: the shape-2 design inputs on open PRs (723, 726, 727) as that design records them; whether the S4b SQL can take a third trigger without schema change; arithmetic hand-checked only (E1, E2, 6.3); no product test run (docs only).
