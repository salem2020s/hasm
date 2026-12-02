# Independent review record

* **Pull request:** #371 (docs only: `docs/PHASE-3.13-S4D3-COGS-CLEARING-DESIGN.md`, branch `docs/phase-3-13-s4d3-cogs-clearing-design`)
* **Head SHA reviewed (full 40 characters):** e8fc6ec184797d5e91601173785c8bc6ba44c01d
* **Reviewer context:** separate agent (Claude Code subagent), not the author's context. Model family: Claude Opus (claude-opus-5-5). Prompt summary: "Independent CRITICAL accounting-design review of PR 371; read-only; full diff `git diff origin/main...origin/docs/phase-3-13-s4d3-cogs-clearing-design`; read CLAUDE.md, S4 design, D-322/D-325/D-327/D-203/D-204; verify Part B claims against code on origin/main (b2b4a9cf); resolve NOT VERIFIED items; hunt invented rules, unbalanced/contradictory journals, period/date, fail-open, idempotency, S4b interaction, 0049 guard claims, untestable tests, owner questions needing a second round; classify Critical/High/Medium/Low."
* **Scope read:** the FULL diff against `origin/main` (1 file, +88). `docs/PHASE-3.13-S4-ACCOUNTING-DESIGN.md`; DECISIONS D-203, D-204, D-320, D-322, D-323, D-325, D-327. Code at origin/main b2b4a9cf: `Inventory/StockPosting.cs` (ExecuteAsync, KeyOf, EnsureConfiguredAsync, PlanJournal), `Inventory/StockPosting.Reversal.cs`, `Inventory/StockPosting.Negative.cs` (PrepareNegativeIssueAsync, settlements), `Inventory/InventoryAccounting.cs` (version validation), `Commercial/CommercialDirectOutboundEffect.cs`, `CommercialSeparateOutboundEffect.cs`, `PhysicalEventKey.cs`, `DocumentLinkService.cs` / `.InWork.cs`, `Ledger/JournalService.cs` (automatic path, source key), `Migrations/0008_company_general_ledger.sql` (source-key index), `tools/schema/company-0049-commercial-accounting.cjs` (COGS guard), `CommercialAccounting/CommercialAccountingPending.cs`.
* **Checks run (commands and results):** `git fetch` + `git diff --stat origin/main...<branch>` (1 file, 88 insertions, head e8fc6ec1 confirmed); `git grep` / `grep` over origin/main sources (results quoted below). No build or tests (docs-only PR). Note: the reviewer briefly detached HEAD of the local checkout to origin/main and immediately restored branch `claude/quirky-thompson-ft4dp5` (clean tree, nothing written); all code was then read from a `git archive` copy in the scratchpad.

## Part B verification

| Claim | Result |
|---|---|
| B1 issue journal Dr K / Cr inventory per group, one draft through the automatic path, key `stock_document:<id>` | VERIFIED (`PlanJournal`, `CreateInWorkAsync(..., DocumentSource.Automatic, key)`, `KeyOf`). |
| B2 dated the stock document date, period gate before costing, version stored | VERIFIED. |
| B3 counter per version, `issue_counter_account_not_configured`, validated FOR SHARE | VERIFIED. |
| B4 created/submitted/approved/executed inside the commercial approval, refusal aborts, keys, mode split, document date | VERIFIED. (Also: production registers no physical effect; inert.) |
| B5 nothing writes `commdoc:<id>:accounting:*` | VERIFIED (only `CommercialAccountingPending.cs` reads it). |
| B6 reversal dating (was NOT VERIFIED) | RESOLVED: user-supplied effective date, not before the posting date, open period; an unposted journal is cancelled and must then stay in the posting's period; a posted one gets a draft reversal entry on that date. A journal cancelled/reversed OUTSIDE the stock reversal is accepted (so journals can be cancelled independently). |
| B7a any path reversing/returning a commercial physical effect | RESOLVED: none. The generic stock reversal refuses `stock_document_owned_by_commercial_document`; no inbound/return `ICommercialPhysicalEffect` exists. |
| B7b 3.7A class rule on counter accounts | RESOLVED: NO class rule for the issue counter (only found, postable, active, base currency, not an inventory account). K may already be an asset account; OQ-2 needs a service rule, not necessarily a migration. |
| B7c invoice-to-delivery linkage | RESOLVED: `DocumentLink` kind 2 (`Invoices`) from a delivery line to an invoice line with a quantity; separate-mode invoices must source from executing documents (`invoice_source_must_be_executing`); G4 caps invoiced + returned at the executed quantity. Links are written either in the approval transaction after the status update (S3h `CreateInWorkAsync`) OR later through the public route between two APPROVED documents. |
| B7d source-key uniqueness | RESOLVED: partial unique index `k_f559dc87` (0008) on the source key among NON-CANCELLED entries (status <> 6); the automatic path maps the violation to `duplicate_source`. A CANCELLED journal frees the key. |
| 0049 guard claim (OQ-6) | VERIFIED: the version-line trigger raises `cogs_issue_counter_unknown` / `cogs_clearing_not_supported` against the latest inventory accounting version's issue counter; changing it needs a new company migration. |

## Findings

| # | Severity | Location | Problem | Required resolution |
|---|---|---|---|---|
| H1 | High | C2 shape 2, OQ-2 | K is ONE company-wide issue counter used by EVERY stock Issue document (manual issues, internal consumption, any non-sales issue: `ExecuteAsync`/`PlanJournal` for any `StockDocType.Issue`), not only sales issues. Making K a balance-sheet clearing account (OQ-2 recommendation) parks the cost of all non-sales issues in an asset account that no revenue event ever clears: a balance-sheet misstatement. The recommended answer would need a second owner round. | Either a separate commercial/sales issue counter (3.7A change, possibly migration, its own approval) or a stated restriction; put the consequence into OQ-2 so the owner answers once. |
| H2 | High (fail-open) | C2 shape 2, C3 partial, B7 | The reclass is computed at invoice approval from the invoice's links, but an `Invoices` link can be added AFTER approval through the public route (both documents approved). Such a link invoices quantity whose cost is never reclassified: K never clears, COGS is understated, and the "final invoice takes the residual" rule never fires. An invoice approved with no delivery source is also not handled explicitly. | Pin that attribution uses only links written in the approval transaction (and the reclass runs after them), and refuse later `Invoices` links to a shape-2 invoice (or give each later link its own keyed reclass, which changes the one-key-per-document model); refuse an invoice with no executing source in shape 2. Add tests. |
| H3 | High | C2 return row, OQ-4 | The return reclass "Dr K / Cr C" does not clear: a stock-in through `StockPostingService` (Receipt) books Dr inventory / Cr the RECEIPT counter R, not K. Sale Dr K/Cr Inv, reclass Dr C/Cr K, return Dr Inv/Cr R, return reclass Dr K/Cr C leaves K +cost and R -cost stranded. A return of goods delivered but NOT yet invoiced (shape 2) has no reclass row at all and leaves K uncleared. The OQ-4 recommendation, if answered as written, needs a second round. | State the return reclass in terms of the account the return's stock-in journal actually credits (blocked on O-3/S3f), cover the return-before-invoice case, and mark the journal shape as dependent on the S3f return effect. |
| M1 | Medium | C3 bullet 3 | "A Reversed or Cancelled journal keeps the key" is wrong: the 0008 index and D-327 say only Reversed keeps it, Cancelled frees it. Consequence: a cancelled reclass draft is `accounting_effect_failed` and nothing re-creates it, blocking the period close indefinitely; or a recovery path may re-create under the same key. | Correct the statement and decide the recovery path (re-create under the same key after a cancel, or a reviewed correction). |
| M2 | Medium | C1/C3 atomicity, shape 1 | The issue journal and the reclass are independent drafts; either can be cancelled/rejected/posted separately (the stock reversal code accepts journals cancelled outside it). "K is pass-through" is not guaranteed: a posted reclass with a cancelled issue journal credits K and debits C with no inventory credit. | Add an invariant: the reclass may be posted only after (or together with) a Posted issue journal, and/or a derived per-document clearing check in the S4b query; add a test. |
| M3 | Medium | C4 S4b interaction, E | Under D-327 a DELIVERY of an invoice-based type is permanently `accounting_trigger_unresolved` (its own approval is not the trigger), which blocks the close of the delivery's period. Shape 2 (and its test "issue in period 1, revenue in period 2") cannot work until the S4d pairing rule exists. The `cogs` derivation must also use the mapping version and K recorded at the event, not the highest version (D-327 open item 4). | Make S4d pairing an explicit dependency of shape 2 (S4d3-3/-4) and of the test; record the version and K used per reclass and derive from them. |
| M4 | Medium | OQ-1, OQ-2, D table | The K-class rule is placed only "at inventory accounting approval", but the coupling is two-sided (a commercial version enabling shape 2; a new inventory version changing K) and must also be re-judged at effect. "Which shapes a company may use" implies a stored policy that the 0049 wide row has no column for, while S4d3-3 claims "no migration". | Say whether the shape is derived (mode + trigger) or a stored policy (then a migration); check the K rule on both approvals and at effect. |
| M5 | Medium | C3 partial, OQ-3 | The attribution formula is per invoice line; cost lives per delivery line and an invoice line may be linked from several delivery lines with different costs. "Final invoice" is undefined when part of a delivery line is returned or never invoiced. | Attribute per link (delivery line -> invoice line); define "final" as invoiced + returned = executed for the delivery line; say what happens to the residual otherwise. |
| L1 | Low | B6, B7 | NOT VERIFIED items are resolvable (see table above). | Replace with the verified facts. |
| L2 | Low | C1, C4 | Amount source "cost per line of the posted cost operation" differs from the K debit when the negative-stock variant applies (K is debited by covered cost + provisional value). Today unreachable from a commercial issue (a fresh stock document cannot carry an approved exception: `negative_exception_approval_required`). | Read the amount from the issue journal's K debit / posting lines, or refuse a negative-variant issue explicitly. |
| L3 | Low | C4 periods | "Revenue before issue refused" should be judged by DATE too (invoice document date earlier than the delivery date would credit K before it is debited). | State the date comparison and its refusal code. |
| L4 | Low | C2, OQ-1 | In shape 2 the reclass is atomic with the revenue event, not with the issue; D-322 says "atomic reclassification". Shape 2 also means a deferred-cost asset between delivery and invoice (a policy implication). | Say both explicitly in OQ-1 so the owner answers once. |
| L5 | Low | C4 locks | In shape 2 the invoice approval takes no physical pre-lock (other mode), so the reclass needs its own pre-lock of K and C in the approval lock order. | Specify. |

No Critical finding. No invented rule presented as decided: Part C is consistently labelled PROPOSAL, Part A matches D-322/D-325/D-327 (except M1).

* **Blocker or High findings open:** H1, H2, H3.
* **NOT VERIFIED:** whether a public link route is actually registered in production for sales pairs (`types.IsLinkAllowed`; the code comment says production registers no link pair, so H2 is latent today); the exact commercial-document cancellation path after approval; the S3f return effect's journal shape (not built).
* **Verdict:** request changes (fix H1-H3 and M1-M5 in the document before the owner questions are sent; docs-only, no code risk).

---

# Re-review of f077a631

* **PR / head:** #371, head f077a6313a139fc890dd5ab8119ad49dd07cf415 (confirmed by `git fetch` + `git rev-parse`). FULL diff `git diff origin/main...origin/docs/phase-3-13-s4d3-cogs-clearing-design`: 2 files, +166 (design doc +99, review record +67). origin/main now cde94482 (design cites b2b4a9cf; the facts re-checked below hold on cde94482).
* **Reviewer:** separate agent (Claude Code subagent), not the author's context. Model family: Claude Opus (claude-opus-5-5). Prompt: "Independent CRITICAL re-review (accounting design) of PR 371 ... verify H1-H3 / M1-M5 / L1-L5 resolved; build journals for shape 1, shape 2 with partial deliveries/invoices and per-link attribution, returns of invoiced and of delivered-not-invoiced goods, cancelled/reversed reclass; verify against origin/main (stock-in return credit R, sales issue counter vs 3.7A, 0008 source-key index, DocumentLink kind 2 write paths, invoice_link_after_accounting, S4b D-327, migration claims S4d3-3/-5); OQ-1..OQ-7 one round; classify."
* **Code read on origin/main:** `StockPosting.cs` 378/411/424 (receipt doc credits ReceiptCounter, issue debits IssueCounter); `InventoryAccounting.cs` 177-225 (counter rules: no class rule); 0008 line 437 `k_f559dc87 ... WHERE ... AND c_4e4c6448 <> 6`; `CommercialDocumentModel.cs` (`CommercialLinkKind` Invoices=2, Returns=3; `CommercialStatus`); `DocumentLinkService.cs` 120-175 (public route, both APPROVED; Returns only from an executing line to a Return-role doc; G4 comment); `company-0045` G4 ("not fired by a return, so a return of goods already invoiced stays allowed"); `CommercialDocumentService.cs` 635-652 (CancelAsync).

## Journals built

(a) Shape 1 (same approval, x = issued cost): Dr K x / Cr Inv x; Dr C x / Cr K x. Balanced; K nets 0; one inventory credit. OK.
(b) Shape 2: D1 line 10 units, cost 100: Dr K 100 / Cr Inv 100. I1 links 4: Dr C 40 / Cr K 40. I2 links 6 (invoiced 10 = executed, final): residual 60. K = 0. Two deliveries of different cost into one invoice line: per-link lines, aggregated per (C,K). OK. Period split: K carries 100 at end of P1, cleared in P2. OK (requires K asset: OQ-2).
(c) Return of invoiced goods: Dr Inv y / Cr R y (R = receipt counter, verified: a stock Receipt credits `ReceiptCounterAccountId`); Dr R / Cr C. K, R, C, Inv all net to 0 over the full cycle ONLY when the return reclass amount equals y. Delivered-not-invoiced: Dr Inv y / Cr R y; Dr R / Cr K. Nets to 0 under the same condition. The C2 "Net: Dr Inventory / Cr C" sentence is the net of the return pair only (wording).
(d) Cancelled reclass: key freed (0008 verified), pending `accounting_effect_failed`, OQ-7 re-create. OK. Reversed reclass: key kept; correction is a future op (fail closed: close blocked). OK. Issue journal cancelled/reversed independently after a posted reclass: K negative, caught by the C4 derived check. OK.
All proposed journals balance (Dr = Cr). Stranding possible in the cases of RR-H1, RR-M1, RR-M2 below.

## Previous findings

| # | Status |
|---|---|
| H1 | RESOLVED (OQ-2 separate commercial issue counter; single-K asset rejected with its consequence). Residual consequence see RR-M3. |
| H2 | RESOLVED. Public route verified (both docs APPROVED, `types.IsLinkAllowed`); refusing kind 2 to an approved shape-2 invoice closes the fail-open; shape-1 delivery-revenue + later invoice link has no COGS effect. Note RR-L2. |
| H3 | RESOLVED in principle (R verified as the receipt counter if S3f uses 3.7B receipts; Dr R/Cr C and Dr R/Cr K balance). Amount source see RR-M1. |
| M1 | RESOLVED (Cancelled frees, Reversed keeps; OQ-7). |
| M2 | RESOLVED (invariant, posting precondition + derived finding, test). |
| M3 | RESOLVED (pairing dependency explicit; recorded version and K). |
| M4 | RESOLVED (shape derived; K rule both sides and at effect; migrations listed in S4d3-5). |
| M5 | PARTLY: per-link attribution fixed; the "final" definition rests on a wrong G4 fact, see RR-H1. |
| L1-L5 | RESOLVED. |

## New findings

| # | Severity | Location | Problem | Required resolution |
|---|---|---|---|---|
| RR-H1 | High | B7d, C3 link-based attribution, OQ-3, OQ-4 | Part B says "invoiced plus returned is capped at the executed quantity (G4)". FALSE as a cap: G4 is an insert-time rule fired only by INVOICING links; 0045 and `DocumentLinkService` say it is "not fired by a return, so a return of goods already invoiced stays allowed". Returns (kind 3) can only come from the EXECUTING line (the delivery), never from the invoice, so a return against a partly invoiced delivery line does not say whether it returns invoiced or uninvoiced goods. Consequences: (1) "final when invoiced + returned = executed" may never be hit (invoice 6, return 6 of 10 gives 12) or be hit by a RETURN, while the residual rule gives it only to "the last link"; rounding residual or a whole quantity's cost strands in K; (2) whether the return reclass credits C or K (and hence the amounts of later invoice reclasses: e.g. D 10/100, I1 6 = 60, return 3, I2 1 final: residual 10 if the return was uninvoiced, 40 if it was invoiced) is undetermined, so D-322 "returns deterministic" fails and OQ-3/OQ-4 answers need a second round. | Correct B7d. Pin ONE deterministic classification in the OQ-3/OQ-4 recommendation (e.g. a return consumes the uninvoiced quantity first, executed − invoiced − earlier returns, consistent with G4 counting returns against invoiceable quantity; only the excess is a return of invoiced goods), define finality as invoiced + returned >= executed, and let the finalizing EVENT (invoice link or return) take the residual. Add the order-permutation tests (invoice-then-return, return-then-invoice, return finalizes). |
| RR-M1 | Medium | C2 return rows, C4 reversal bullet, OQ-4 | The return reclass is specified "at the ORIGINAL attributed unit cost, never recomputed" AND "clear whatever the return's stock-in credited (R)". These coincide only if O-3/D-323 values the stock-in at exactly that amount; D-323 option A has its own "final return takes the residual" rule (per return quantity), which can differ by rounding from this design's per-link residual. Any difference strands R. | State the amount source like C1: the return reclass amount is READ from the return stock-in journal's credit to R (not recomputed), and refuse when it differs from the attributed cost by more than the defined rounding; align the residual rule with D-323. |
| RR-M2 | Medium | C4 "Reversal" bullet | "Reversing the revenue event reverses the reclass in the same transaction": no such path exists. Verified: `CancelAsync` refuses an APPROVED document with effects (`document_has_effects`, D-051) or links (`document_has_links`, D-075), and the stock reversal refuses commercial-owned stock documents. If a future revenue reversal reversed the reclass without the physical effect, K (an ASSET under OQ-2) would hold cost no event can clear (shape 1: a new direct invoice issues new stock). The NOT VERIFIED "cancellation path" can be replaced by this fact. Also `HasEffectsAsync` must count the new COGS event record. | Replace the bullet: no reversal of a revenue event exists (D-051); any future one reverses the reclass only together with the physical effect / return path, or is refused; the COGS event record is an effect for `HasEffectsAsync`. |
| RR-M3 | Medium | OQ-2, C1, S4d3-5 | The separate commercial counter changes 3.7B `PlanJournal`'s account selection (it must know the stock document is commercial-owned); C1 says the issue journal is "never changed". Also, once the column is set, every S4a-approved mapping with C = company K becomes "differing" against the commercial counter at effect, so all existing equal-account configurations are re-judged (refused or become reclasses). Neither consequence is in OQ-2's answer or S4d3-5's content. | Add both to OQ-2's stated consequences and to S4d3-5 (StockPosting change, transition rule for existing versions) so OQ-2 is answered once. |
| RR-M4 | Medium | OQ-1 recommended answer, C1, C4 | "Equal-account and unproven-timing configurations stay refused" / "C = K: no journal, the timing refusal applies" reads as refusing ALL equal-account configurations, including shape 1 (same event, same date, timing proven), which S4a allows today and D-322 explicitly permits (equal account: no journal). An owner "yes" would approve a new refusal. | Reword: equal account allowed where issue and revenue are the same approval (shape 1); refused (`cogs_revenue_timing_unproven`) only where they differ (shape-2 timing with equal account). |
| RR-L1 | Low | C2 balance check | "Net: Dr Inventory / Cr C" is the net of the return pair only; over the full cycle all of Inv, K, R, C net to zero. | Say "net of the return pair". |
| RR-L2 | Low | C3 late-link refusal | `invoice_link_after_accounting` is a service-only check; the 0045 PostgreSQL guards are the stated authority for every other link rule. | Note whether S4d3-5 adds the DB guard (it would be in the company migration) or why service-only suffices (only path). |
| RR-L3 | Low | C3/OQ-7 | A Reversed reclass with no revenue reversal blocks the close until an un-designed "separate reviewed operation". Fail closed, acceptable; name it as a follow-up item, not an owner question. | Record as follow-up. |

Accounting balance: every proposed journal balances; K and R net to zero in shapes 1 and 2 and in both return rows PROVIDED RR-H1 (classification/finality) and RR-M1 (amount source) are fixed. No invented rule presented as decided; Part C stays PROPOSAL; migration claims per slice are truthful (S4d3-3/-4 none; S4d3-5 three company migrations, each separately approved; 0049 guard verified). OQ-1..OQ-7 are one-round EXCEPT OQ-3/OQ-4 (RR-H1) and OQ-1 wording (RR-M4).

* **Critical:** 0. **High:** 1 (RR-H1). **Medium:** 4. **Low:** 3.
* **Verdict:** request changes (docs only): fix RR-H1 and RR-M1..M4 before the owner questions are sent; H1-H3, M1-M4, L1-L5 of review 1 are resolved; M5 partly (via RR-H1).

# Final confirmation of 6c42ce5f

* **PR / head:** #371, head 6c42ce5f48847e2521cc047cac0e782e46a227b8 (confirmed by `git fetch` + `git rev-parse`). FULL diff `git diff origin/main...origin/docs/phase-3-13-s4d3-cogs-clearing-design`: 2 files, +225 (design doc +99, review record +126). Read only; nothing pushed or merged.
* **Reviewer:** separate agent (Claude Code subagent), not the author's context. Model family: Claude Opus (claude-opus-5-5). Prompt: "Independent final CRITICAL confirmation (accounting design) of PR 371 ... verify RR-H1, RR-M1..M4, RR-L1..L3 resolved; re-check the pinned return/invoice rule with every permutation; return amount from the R credit and `cogs_return_value_mismatch`; OQ-2 consequences; OQ-1 wording vs S4a/D-322; HasEffectsAsync; late-link refusal; proposal status; OQ-1..OQ-7 one round; classify."
* **Code re-read on origin/main:** `tools/schema/company-0045-execution-integrity.cjs` G4 (lines 169-176: on an INVOICING link insert, `invoiced + new + returned <= executed`; returns (kind 3) are not capped by any guard); D-325 (COGS account OPTIONAL per type; equality with the latest issue counter); D-323 (O-3 option A: original cost, within returnable quantity, final return takes the residual).

## Permutations (delivery line executed 10, issued cost 100, K debited 100)

| Case | Journals | K | Result |
|---|---|---|---|
| invoice then return (I1 6, R 3, I2 1) | Dr C 60/Cr K 60; Dr R 30/Cr K 30; I2 final: Dr C 10/Cr K 10 | 0 | OK |
| return then invoice (R 3, I1 6, I2 1) | Dr R 30/Cr K 30; Dr C 60/Cr K 60; I2 final residual 10 | 0 | OK (G4 counts returns, so invoicing is capped at 7: consistent with "uninvoiced first") |
| return exceeding uninvoiced (I1 8, R 5) | Dr C 80/Cr K 80; return: uninvoiced 2 Dr R/Cr K 20 (final, residual 20), invoiced 3 Dr R 30/Cr C 30 | 0 | OK |
| return of everything (before or after invoicing) | Dr R 100/Cr K 100, or Dr C 100/Cr K 100 then Dr R 100/Cr C 100 | 0 | OK |
| SHAPE 1 return (direct invoice, or delivery-based revenue): reclass Dr C 100/Cr K 100 at the issue; return 3 | invoiced by kind-2 links = 0 (direct) or < executed, so the rule classifies the return as UNINVOICED: Dr R 30/Cr K 30 | -30 | WRONG: see F-H1 |
| final return with a rounding difference (executed 3, cost 100; I1 1 = 33.33, I2 1 = 33.33; return 1 final; stock-in credit to R 33.33 under D-323 per-return valuation) | K residual 33.34 must be credited, the amount READ from R is 33.33 | 0.01 stranded in K or R, or an unbalanced journal | see F-M1 |

Shape 2 permutations net K, R and C correctly; nothing is double-reclassed (late links refused; one key per document; finality fires once because the residual is taken once and the line is then final).

## Previous findings

| # | Status |
|---|---|
| RR-H1 | RESOLVED for shape 2 (B7 d corrected and VERIFIED against 0045 G4; one rule pinned; finality >=; finalizing event takes the residual; permutation tests). The rule's basis ("uninvoiced") is wrong outside shape 2: new F-H1. |
| RR-M1 | RESOLVED in principle (amount read from the R credit; `cogs_return_value_mismatch` beyond currency rounding; D-323 alignment). Interaction with the K residual: F-M1. Minor: C2 row 3 still says "by the returned attributed cost" (F-L1). |
| RR-M2 | RESOLVED (B7 g, C4 reversal bullet, `HasEffectsAsync` counts the event record; S4d3-5 carries it). |
| RR-M3 | RESOLVED (OQ-2 consequences (1) PlanJournal selection and (2) transition rule; S4d3-5 lists both). New gap in the same answer: F-H2. |
| RR-M4 | RESOLVED (OQ-1: equal account allowed in shape 1, refused only where issue and revenue events differ; consistent with S4a/D-325 and D-322). See F-L2. |
| RR-L1..L3 | RESOLVED. |
| Late-link refusal | RESOLVED (service check, DB guard recommended in S4d3-5). |
| Proposal status | Part C consistently PROPOSAL; no decision row; migrations truthful. |

## New findings

| # | Severity | Location | Problem | Required resolution |
|---|---|---|---|---|
| F-H1 | High | C3 classification, OQ-3, OQ-4 (and C2 rows 3/4) | The pinned rule classifies a return by UNINVOICED quantity (executed - invoiced links - earlier returns). The account that actually holds the cost is decided by RECOGNITION, not invoicing. In shape 1 the reclass clears K at the issue: a direct-mode invoice has no kind-2 links (invoiced = 0), and a separate-mode delivery-based-revenue delivery is recognised before any invoice link. Applying the OQ-3 answer as written, every shape-1 return is "uninvoiced" and posts Dr R / Cr K, driving K negative and leaving C overstated (only the derived inconsistency check catches it). C2 row 4 says "(shape 2)", but the OQ-3/OQ-4 recommended answers the owner approves carry no shape qualifier, so the owner would approve a wrong rule (second round). | Restate the rule on the NOT-YET-RECOGNISED quantity (cost still in K): shape 1 = 0 (every return is Dr R / Cr C); shape 2 = executed - invoiced - earlier unrecognised returns (equal to "uninvoiced" because late links are refused). Put this in C3, OQ-3 and OQ-4; add a shape-1 return test (direct invoice, and delivery-based revenue with a later invoice link). |
| F-H2 | High | OQ-2 recommended answer, C4, S4d3-5 | The COGS account is OPTIONAL per type (D-325). Under OQ-2 every commercial-owned issue debits the asset-class commercial counter KC, but a reclass (and the S4b `cogs` event) exists only for types whose line has a C. A sales type with no C (or no mapping line) parks its issued cost in the asset KC with no event, no pending item and no clearing: the H1 balance-sheet defect returns silently (fail open). | Pin in OQ-2 one of: (a) PlanJournal selects KC only when the effective mapping of the document's type has a C differing from the company K (otherwise the company K, as today), recorded in the event record; or (b) once KC is set, an approved commercial version must carry a C for every executing sales type, refused otherwise, and the derived check reports any KC balance per document without a reclass. Recommended (a). Add a test: type without C after KC is set posts nothing to KC (or is refused). |
| F-M1 | Medium | C3 finality, OQ-4 | Two exact constraints collide on a final return: the K part must equal the K residual (C3: "rounding never strands cost in K") and the total must equal the R credit READ from the stock-in (OQ-4). They differ by up to the rounding tolerance (D-323 values a non-final return proportionally), so within tolerance the mismatch refusal does not fire and the journal either does not balance or strands the difference in K or R; the claim "full cycle nets to zero" then fails. | Pin the split: K part = proportional, or the K residual when final; R amount = the stock-in credit; the difference (within tolerance) goes to C (state it as the proposal in OQ-4, so it is answered in the same round), or require exact equality and say a rounding difference refuses the return. Add a test. |
| F-L1 | Low | C2 row 3 | "Dr R / Cr C by the returned attributed cost" contradicts OQ-4 (amount read from the R credit). | Align the row text. |
| F-L2 | Low | OQ-1 vs OQ-2 | Once KC (asset) is set, C (expense class) can never equal it, so "equal account allowed in shape 1" no longer applies to that company (every shape-1 type with C reclasses). Transition rule: re-approving mappings requires an intermediate version without C (S4a refuses a differing C until S4d3-5); not stated. | State both as consequences in OQ-2. |
| F-L3 | Low | C3, OQ-3 | Returns are not capped by any 0045 guard; an "invoiced part" could exceed invoiced minus earlier invoiced returns (credits C for cost never reclassed). D-323 A "within returnable quantity" would refuse it at the stock-in, but that is undecided. | Add the COGS-side refusal (returned > executed cumulative) to the failure modes. |

* **Critical:** 0. **High:** 2 (F-H1, F-H2). **Medium:** 1 (F-M1). **Low:** 3.
* **OQ one round:** OQ-1, OQ-5, OQ-6, OQ-7 yes; OQ-2, OQ-3, OQ-4 not yet (F-H1, F-H2, F-M1). All proposed journals balance; shape-2 permutations net K, R and C to zero; nothing double-reclassed.
* **Verdict:** NOT confirmed: request changes (docs only). All earlier findings (H1-H3, M1-M5, L1-L5, RR-*) are resolved; fix F-H1, F-H2 and F-M1 (Lows fixed or recorded) and obtain a delta confirmation before the merge gates are judged.

# Delta confirmation of 476446ba

* **PR / head:** #371, head 476446ba6d3ad668af6c0fb75beaf40b184f6e2d (confirmed by `git fetch` + `git rev-parse`). FULL diff `git diff origin/main...origin/docs/phase-3-13-s4d3-cogs-clearing-design`: 2 files, +283 (design doc +99, review record +184); delta vs 6c42ce5f read line by line. Read only; nothing pushed or merged.
* **Reviewer:** separate agent (Claude Code subagent), not the author's context. Model family: Claude Opus (claude-opus-5-5). Prompt: "Independent CRITICAL delta confirmation (accounting design) of PR 371 ... re-check the accounting end to end for BOTH shapes and every permutation (delivery, partial invoices, returns before/after invoicing, return larger than the not-yet-recognised quantity, final return rounding 33.34 vs 33.33, a type without COGS account, a company that switches mapping versions mid-life with the re-approval sequence) ... verify against code on origin/main ... OQ-1..OQ-7 one round; classify."
* **Code re-read on origin/main:** 0045 G4 (kind 2 from an executing line: invoiced + new + returned <= executed; kind 3 uncapped; executed = physical event kinds 1,2) VERIFIED; `StockPosting.PlanJournal` (StockPosting.cs:324) VERIFIED; `CommercialAccountingPending.Derived`: the mapping is read PER DocType of the document itself (delivery role 2 and invoice role 1 are DIFFERENT types with their own line, trigger and COGS account) from the LATEST version.

## Permutations re-run (delivery line executed 10, cost 100)

| Case | Journals | K / R / C | Result |
|---|---|---|---|
| Shape 1 direct invoice, return 3 (nyr = 0) | Dr C 100/Cr K 100 at issue; return Dr R 30/Cr C 30 | K 0, R 0 | OK (F-H1 fixed) |
| Shape 1 delivery revenue, later invoice link, return 3 | same; invoice carries no COGS key, no late-link refusal (it has no reclass) | K 0 | OK |
| Shape 2 I6, R3, I1 / R3, I6, I1 / I8, R5 / all returned | as round 3 (nyr formula = executed - invoiced - earlier nyr returns) | 0 / 0 | OK; `cogs_return_exceeds_executed` also caps the recognised part at invoiced - earlier recognised returns (derived) |
| Final return rounding (exec 3, cost 100, I1 33.33, I2 33.33, return 1 final, T 33.33) | Dr R 33.33, Dr C 0.01 / Cr K 33.34 | K 0, R 0, C 66.67 = inventory -66.67 | OK (F-M1 fixed, balances) |
| Type without C (static) | issue on company K, no reclass | KC untouched | OK (F-H2 static case) |
| Delivery type has differing C (issue -> KC), invoice type has no C, or a later version removes C before invoicing | issue Dr KC; invoice: no differing C, no `cogs` event, no reclass | KC stranded, no finding | FAIL: D-H1 |
| Delivery type no C (issue -> company K), invoice type differing C | reclass Cr company K, or refused by the K-class re-check forever | not stranded; undetermined | D-H1 |
| Re-approval sequence, re-approved C = company K | selection keeps company K (equal, no journal) | - | contradicts OQ-2 consequence (2) and the F-L2 sentence: D-M1 |

## Previous findings

| # | Status |
|---|---|
| F-H1 | RESOLVED (recognition-based rule, shape 1 = 0, in C2, C3, OQ-3, OQ-4; tests). |
| F-H2 | RESOLVED for the static case only; the selection is judged at the ISSUE on the issuing document's type/version while the reclass is judged at the REVENUE event on the invoice's type/version: D-H1. |
| F-M1 | RESOLVED (R = T as read, K part proportional/residual, C = T - K part; balances; stated inside OQ-4). Tolerance wording: D-L1. |
| F-L1, F-L3 | RESOLVED. |
| F-L2 | Text added, but now contradicts the F-H2 selection rule: D-M1. |

## New findings

| # | Severity | Location | Problem | Required resolution |
|---|---|---|---|---|
| D-H1 | High | OQ-2 selection rule, C4 S4b interaction, C4 "Mapping change between issue and revenue event", S4d3-5 | Shape 2: the stock posting chooses KC from "the effective mapping of the document's type" at the DELIVERY (the delivery type's line, that version), but the reclass and the S4b `cogs` event are required only "for a type whose effective line has a COGS account differing from K" at the INVOICE (invoice type, version at the revenue event). Delivery and invoice are different DocTypes with independent lines (verified in `CommercialAccountingPending`). If the delivery type has a differing C and the invoice type has none, or a new commercial version removes C before invoicing, the issued cost is parked in the asset KC, no reclass runs, no `cogs` event is required and no finding is raised: the round-1 H1 balance-sheet defect returns silently (fail open). The reverse mismatch (delivery on company K, invoice with differing C) either reclasses out of company K across periods or is refused forever by the K-class re-check; neither is stated. | Pin in OQ-2/C4 that the obligation follows the ISSUE JOURNAL, not the current mapping: a delivery line whose issue journal debited KC REQUIRES the reclass at its revenue event; the revenue-event approval is refused (`cogs_account_changed`) when no differing C is effective for it; the S4b `cogs` event is required by "an attributed issue journal debited KC" and any KC balance on a final line is `accounting_effect_inconsistent`; name which type's line drives the selection in shape 2 (tie it to the S4d pairing rule) and state the reverse case (company-K issue + differing C at the invoice: refused, or no reclass). Tests: delivery-type C / invoice-type no C; C removed by a later version before invoicing; reverse case. |
| D-M1 | Medium | OQ-2 consequence (2), transition rule, F-L2 sentence | With the new selection rule a C equal to the company K keeps the issue on the company K (equal, no journal), so "every S4a-approved mapping with C = company K counts as DIFFERING", the transition refusal, the intermediate version without C and "the equal-account allowance of OQ-1 no longer applies (every shape-1 type with a C reclasses)" no longer follow and contradict the rule the owner is asked to approve; an owner "yes" approves contradictory consequences (second round). | Rewrite consequence (2) consistently: C = company K stays equal (shape 1 no journal; shape 2 `cogs_revenue_timing_unproven`); keep the transition rule only if still needed (it is not, with the selection rule) and drop the re-approval sequence or say why it remains; align the D-325 equality sentence and the E test "existing equal-account mappings at the commercial-counter transition". |
| D-L1 | Low | OQ-4 tolerance | "K part differs from its proportional value beyond the tolerance -> refused" can refuse a legitimate FINAL return whose K residual has accumulated per-link rounding over many partial invoices (up to n x half a unit), blocking the return. | Exempt the final-return residual from that comparison (the residual is correct by construction) or define the tolerance per attributed link; keep the T-vs-attributed-cost check. |
| D-L2 | Low | OQ-2 selection rule vs OQ-1 order (shape 1 first) | Behaviour when the commercial counter column is NOT set and C differs (shape 1 built before OQ-2): fallback to company K as a pass-through, with shape 2 refused, is implied but not stated. | State it in OQ-2. |

* **Critical:** 0. **High:** 1 (D-H1). **Medium:** 1 (D-M1). **Low:** 2.
* **Accounting:** every proposed journal balances; K, R and C net to zero in shape 1, all shape-2 permutations and the final-return rounding case; nothing double-reclassed (one key per revenue document, late links refused, residual taken once). Code citations (G4, PlanJournal, 0008 partial index, DocumentLink kinds 2/3, per-DocType mapping) correct. Part C remains PROPOSAL; no decision row; migration claims truthful.
* **OQ one round:** OQ-1, OQ-3, OQ-4, OQ-5, OQ-6, OQ-7 yes; OQ-2 not yet (D-H1, D-M1).
* **Verdict:** NOT confirmed: request changes (docs only). F-H1, F-M1, F-L1, F-L3 resolved; F-H2 only for the static case. Fix D-H1 and D-M1 (Lows fixed or recorded), then a further delta confirmation.

# Delta confirmation of ec7936d1

Reviewer: independent agent (separate session, not the author's context), model family Claude Opus (claude-opus-5-5). Read-only. Input: FULL diff `origin/main...origin/docs/phase-3-13-s4d3-cogs-clearing-design` at ec7936d1 (2 files, +335), plus the delta 476446ba..ec7936d1. Accounting re-derived end to end for both shapes, return permutations, cross-type and version-change cases.

## Re-derivation (delta-relevant rows)

| Case | Journals | Net | Result |
|---|---|---|---|
| Shape 1, differing C, KC set (direct invoice / delivery-based revenue) | Dr KC / Cr Inv; Dr C / Cr KC (same tx, same date) | KC 0, C = cost | OK |
| Shape 1, differing C, KC not set | Dr K / Cr Inv; Dr C / Cr K pass-through | K 0 | OK (D-L2 fixed) |
| Shape 2, (differing, differing) pairing | Dr KC at delivery; Dr C / Cr KC at invoice per link, residual on final event | KC 0 on final lines | OK |
| Shape 2, delivery C differs, invoice type none (static) | refused at commercial version approval (pairing consistency) | - | OK (D-H1 static) |
| Shape 2, KC deliveries outstanding, later version removes C | invoice refused `cogs_account_changed`; KC stays, line not final, reported by clearing check; remedy: re-approve a differing C | not silent | OK (fail closed, remedy exists) |
| Shape 2, company-K deliveries outstanding (approved under a no-C version or before KC set), later version gives (differing, differing) | invoice refused `cogs_revenue_timing_unproven` (reverse case) with NO remedy; reverting the version dead-ends the new KC deliveries instead (mixed population under one invoice type cannot all be invoiced) | not stranded in GL, but deliveries permanently uninvoiceable | E-H1 |
| Shape 2, return 10 (all nyr, final, Dr R 100 / Cr KC 100), then I1 links 10 (G4 allows: invoiced <= executed, returns not counted) | per-link formula Dr C 100 / Cr KC 100 -> KC -100; or residual 0 -> no journal: unspecified | M2 invariant violated if per-link | E-M2 |
| Final-return rounding (exec 3, cost 100, I1 33.33, I2 33.33, return final, T 33.33) | Dr R 33.33, Dr C 0.01 / Cr KC 33.34 | KC 0, R 0 | OK; proportional K comparison exempt on final return (D-L1 fixed) |
| Return beyond uninvoiced (exec 10 cost 100, I1 8, return 4) | Dr R 40 / Cr KC 20, Cr C 20 (KC part = residual 20) | KC 0, C 60 | OK |

All proposed journals balance; no double reclass (one key per revenue document, late links refused, residual taken once).

## Previous findings

| # | Status |
|---|---|
| D-H1 | Largely RESOLVED in OQ-2 (selection by the issue-carrying type, obligation follows the issue journal, `cogs_account_changed`, pairing consistency, reverse case named, KC on final line = `accounting_effect_inconsistent`; C4 mapping-change bullet, S4d3-5, tests). Residual: C4 "S4b interaction" bullet not aligned (E-M1); reverse-case remedy missing (E-H1). |
| D-M1 | RESOLVED (equal C stays equal per S4a/D-322/D-325; no re-approval sequence; E test aligned). The new claim "NO transition rule ... needed" is however false for in-flight deliveries (E-H1). |
| D-L1 | RESOLVED. |
| D-L2 | RESOLVED. |

## New findings

| # | Severity | Location | Problem | Required resolution |
|---|---|---|---|---|
| E-H1 | High | OQ-2 REVERSE CASE and consequence (2); E tests | The reverse-case refusal (`cogs_revenue_timing_unproven`) is permanent and has no remedy. It is reached on the ordinary activation path: a company with uninvoiced deliveries posted to the company K (types without C, or before KC was set) approves a version giving the paired types a differing C; those deliveries can never be invoiced. Reverting the version instead dead-ends every KC delivery made meanwhile (`cogs_account_changed`). Consequence (2) tells the owner "NO transition rule ... is needed", so a one-round "yes" approves a workflow deadlock unknowingly. Also the pairing consistency is checked only at commercial version approval, not when a new inventory accounting version changes K (which flips equal/differing). | Make the obligation symmetric with "follows the issue journal": an attributed link whose issue debited the company K requires NO reclass (cost recognised at issue under the configuration then effective; recorded in the event record), with the mixed invoice handled per link; OR state an explicit transition rule (no differing-C version for a type pair while approved deliveries of it are not final; refusal code named) as an accepted consequence. Run the pairing consistency also on inventory accounting version approval. Tests: open company-K deliveries then differing C; mixed-link invoice; K change flips the pairing. |
| E-M1 | Medium | C4 "S4b interaction" bullet; S4d3-4 row | Still says the `cogs` event is required "for a type whose effective line has a COGS account differing from K" (the fail-open wording D-H1 asked to replace); OQ-2 now says "whenever an attributed issue journal debited KC". S4d3-4 implements from C4. | Align C4 and the S4d3-4 row with OQ-2 (trigger = attributed issue journal debited KC, recorded K). |
| E-M2 | Medium | C3 attribution/finality; OQ-3; E tests | G4 caps invoiced <= executed without counting returns, so an invoice link can arrive after the line is already final (e.g. full uninvoiced return, then invoice of the same quantity). The per-link formula then credits KC beyond what remains (KC negative, invariant M2), and the rule for events after finality (residual 0? refuse?) is not stated. Same gap when an invoice makes invoiced + returned > executed (residual < proportional: stated rule gives the residual, which is correct, but only implicitly). | State: any attribution to a final line, or beyond the line's remaining KC, takes min(proportional, remaining residual), i.e. 0 after finality (or refuse with a named code); test the "return all, then invoice" order. |
| E-L1 | Low | OQ-2 consequence (3) vs selection rule | (3) says a differing C in shape 1 is judged against "the company K pass-through", but the selection rule puts a shape-1 issue on KC whenever KC is set. | Say "KC when set, otherwise the company K pass-through (shape 1 only)". |
| E-L2 | Low | C4 effect-time re-check | Lists `cogs_timing_unproven`; everywhere else `cogs_revenue_timing_unproven`. | Use one code. |

Refusal reachability: `cogs_account_changed` (mapping/chart change; KC obligation without differing C), `cogs_revenue_timing_unproven` (equal C shape 2; KC not set shape 2; reverse case), `accounting_effect_inconsistent` (derived: KC on final line, non-Posted issue, negative K), `cogs_return_value_mismatch` (T vs attributed beyond tolerance), `cogs_return_exceeds_executed` (cumulative returns) are all reachable and consistent across OQs, S4d3-5 and E, except E-M1 (C4/S4d3-4) and E-L2.

* **Critical:** 0. **High:** 1 (E-H1). **Medium:** 2 (E-M1, E-M2). **Low:** 2.
* **Status:** Part C remains PROPOSAL; no decision row, no migration, nothing activated. OQ-2 consistent with S4a/D-322/D-325. OQ one round: OQ-1, OQ-3 (after E-M2), OQ-4..OQ-7 yes; OQ-2 not yet (E-H1).
* **Verdict:** NOT confirmed: request changes (docs only). D-H1 mostly, D-M1, D-L1, D-L2 resolved. Fix E-H1, E-M1, E-M2 (Lows fixed or recorded), then a further delta confirmation.

# Delta confirmation of 86118e8f

Reviewer: independent agent (separate session, not the author's context), model family Claude Opus (claude-opus-5-5). Read-only. Input: FULL diff `origin/main...origin/docs/phase-3-13-s4d3-cogs-clearing-design` at 86118e8fc73ed57f24ebe0541bd49e504ae5d785 (2 files, +390), plus the delta ec7936d1..86118e8f. Part B spot-checked on origin/main (0049 guard codes, `CommercialAccountingEventKey` revenue-only read path in `CommercialAccountingPending`, `document_has_effects`/`document_has_links` in `CancelAsync`, `KeyOf` = `stock_document:<id>`, `invoice_source_must_be_executing`): still correct.

## Re-derivation

| Case | Journals | Net | Result |
|---|---|---|---|
| Shape 1, KC set | Dr KC / Cr Inv; Dr C / Cr KC same tx | KC 0 | OK |
| Shape 1, KC not set (pass-through) | Dr K / Cr Inv; Dr C / Cr K same tx | K 0 while the reclass lives | OK; but see G-M2 (cancelled reclass undetected) |
| Shape 2, KC deliveries, invoice per link + final residual | Dr C / Cr KC | KC 0 on final lines | OK (G-L2 rounding edge) |
| Mixed invoice line: link A from KC delivery, link B from legacy company-K delivery | Dr C / Cr KC for A only; B recorded `issue_on_company_k` | KC 0, company K keeps B's cost (stated exposure) | OK, balanced |
| Legacy company-K deliveries, then version with differing C | invoices accepted, no reclass for those links | no deadlock | E-H1 RESOLVED in OQ-2/C4 |
| Return all (uninvoiced), then invoice same qty | refused `cogs_invoice_exceeds_unrecognised` | KC never negative | E-M2 RESOLVED |
| KC deliveries open, later version removes C / K change makes C equal | invoice refused `cogs_account_changed`; remedy = new version | not permanent | OK (G-L3) |
| Legacy company-K link invoiced, then returned (after S3f) | rule: invoiced qty is "recognised" -> Dr R / Cr C | C credited for cost never debited to C; company K never cleared | G-M3 |
| Shape 1 delivery-based revenue, later invoice link | literal C3 guard: link qty > NYR (= 0 in shape 1) -> refused | would block every invoice | G-L1 (scope wording) |

All proposed journals balance; no double reclass; KC non-negative except the rounding edge G-L2.

## Previous findings

| # | Status |
|---|---|
| E-H1 | RESOLVED in OQ-2, C4 S4b bullet, OQ-2 consequence (2) and the review record; exposure honestly stated as an owner-accepted consequence with a derived report. Residual stale text: G-M1. |
| E-M1 | RESOLVED (C4, S4d3-4). Side effect: G-M2. |
| E-M2 | RESOLVED (C3 guard, test). Scope wording: G-L1. |
| E-L1, E-L2 | RESOLVED. |

## New findings

| # | Severity | Location | Problem | Required resolution |
|---|---|---|---|---|
| G-M1 | Medium | S4d3-5 row ("`cogs_revenue_timing_unproven` for the reverse case"); E "Review-driven additions" ("delivery on company K with an invoice type that has a differing C: refused (`cogs_revenue_timing_unproven`)") | Both still state the OLD reverse-case refusal that OQ-2 now replaces by `issue_on_company_k` (no refusal); the same E bullet also says the deadlock sequence "invoices without refusal": a direct contradiction the implementing slices follow. Also no slice owns the new items: the `cogs_pairing_inconsistent` re-check on INVENTORY accounting version approval (S4d3-5 only names the commercial-version check), the `cogs_invoice_exceeds_unrecognised` guard, the per-link `issue_on_company_k` record and the derived legacy-exposure report (S4d3-4). | Replace both stale sentences by the per-link rule; add the four items to S4d3-4/S4d3-5. |
| G-M2 | Medium | C4 S4b interaction, OQ-2 ("`cogs` event required whenever an attributed issue journal debited KC"), S4d3-4, OQ-7 | The trigger misses the shape-1 KC-NOT-SET pass-through (issue on company K under a differing C, reclass Dr C / Cr K required). If that draft reclass is cancelled (journals are cancellable independently, B6; key freed, B7e) nothing is pending, the close is not blocked and the cost stays on company K (possibly asset class, B7b): fail open; OQ-7's premise "a cancelled reclass would sit as accounting_effect_failed" is false for it. | Require the `cogs` event whenever the RECORDED per-link choice says a reclass is required (issue debited KC, OR company-K pass-through under a differing C); `issue_on_company_k` only for links whose type had no differing C at the issue; derive from the record, not from the journal account alone. Test: cancel a shape-1 pass-through reclass -> pending, close blocked. |
| G-M3 | Medium | C2 return rows, C3 return rule, OQ-3, OQ-4 | The return rule classifies by quantity (not-yet-recognised first, the excess is "recognised" -> Dr R / Cr C). For an `issue_on_company_k` link the invoiced quantity's cost is in company K, never in C, so its return credits C for cost never debited to C and leaves company K uncleared (K and C do not net; if K is asset class, asset overstated). OQ-3/OQ-4 would be approved with a rule that is wrong for the links OQ-2 introduces (second round). | State in C2/C3 and OQ-3/OQ-4: the return reclass credits the account where THAT link's cost sits per the per-link record (KC/C as today; company K for `issue_on_company_k` links, i.e. Dr R / Cr company K, or no journal when R = company K). Test after S3f. |
| G-L1 | Low | C3 remaining-quantity guard | Not scoped: read literally it refuses every invoice link in shape-1 delivery-based revenue (NYR is always 0 there), a permanent refusal of ordinary invoicing. | Scope it to links whose invoice is the revenue event (shape 2); in shape 1 an invoice link adds no COGS step. |
| G-L2 | Low | C3 per-link attribution, C1 invariant | Independently rounded non-final links can exceed the remaining cost (e.g. cost 0.02, executed 4, three links of 1 at 0.005 rounded half-up = 0.03): KC transiently negative and a negative final residual, contrary to "KC never negative". | Attribute cumulatively (round(cost x cumulative qty / executed) - already attributed) or min(proportional, remaining); planner test. |
| G-L3 | Low | OQ-2 inventory-version re-check | `cogs_pairing_inconsistent` covers only pairing consistency; an inventory version that makes both paired C equal to the new K, or unsets KC, while a shape-2 differing-C version is effective is accepted, then new deliveries refuse `cogs_revenue_timing_unproven` and open KC links refuse `cogs_account_changed` at effect (recoverable by a new version, so not permanent). | Either also refuse such inventory versions (same check) or state the effect-time behavior as accepted; test. |

Refusal codes: `cogs_account_changed`, `cogs_revenue_timing_unproven`, `cogs_pairing_inconsistent`, `cogs_invoice_exceeds_unrecognised`, `cogs_issue_source_unreadable`, `cogs_revenue_before_issue`, `cogs_return_exceeds_executed`, `cogs_return_value_mismatch`, `invoice_link_after_accounting`, `accounting_effect_inconsistent` are all reachable; none permanent (each has a version/configuration remedy) except as noted in G-L1 wording; usage consistent across C, OQ and E except G-M1.

* **Critical:** 0. **High:** 0. **Medium:** 3 (G-M1, G-M2, G-M3). **Low:** 3.
* **Status:** Part C remains PROPOSAL; no decision row, no migration, nothing activated. OQ one round: OQ-1, OQ-5, OQ-6, OQ-7 (after G-M2) yes; OQ-2 yes after G-M1/G-M2 text alignment; OQ-3/OQ-4 after G-M3.
* **Verdict:** NOT confirmed: request changes (docs only). E-H1, E-M1, E-M2, E-L1, E-L2 resolved. Fix G-M1..G-M3 (Lows fixed or recorded), then a further delta confirmation.

# Delta confirmation of 84a32b26

Reviewer: independent agent, separate context, model family Claude Opus (claude-opus-5-5). Input: FULL diff `origin/main...origin/docs/phase-3-13-s4d3-cogs-clearing-design` at 84a32b262e5f8bd3380269b060a56072010999ec (2 files, docs only: design + review record). Read-only.

## Re-derivation (end to end)

| Scenario | Journals | Result |
|---|---|---|
| Shape 1, KC set | Dr KC / Cr Inv; Dr C / Cr KC (same tx) | balanced, KC 0, reclass_required |
| Shape 1, KC unset (pass-through) | Dr K / Cr Inv; Dr C / Cr K | balanced, K 0; cancelled reclass -> pending via recorded reclass_required (G-M2) - but see H-M1 (record key) |
| Shape 2 per link, partial + final residual (cumulative, capped) | Dr C / Cr KC per link | KC never negative for invoice links; residual on final event |
| Mixed legacy company-K + KC links on one invoice | reclass only for KC links | correct; legacy link no journal, reported |
| Return shape 2 uninvoiced / invoiced / legacy | Dr R / Cr KC; Dr R / Cr C; Dr R / Cr company K | nets (G-M3 fixed in C3, OQ-3, OQ-4); R = H/C zero journal unstated (H-L2) |
| Return all, then invoice | invoice refused `cogs_invoice_exceeds_unrecognised` (shape 2 only, G-L1 fixed) | OK |
| Invoice link after final / late link | G4 or unrecognised guard; `invoice_link_after_accounting` | OK |
| Inventory version unsets KC while a never-final KC line is open | refused (G-L3 fix) with no remedy: lines may stay never-final by design, no write-off | H-M3 |
| Direct mode | shape 1, no links | per-"link" record undefined (H-M1) |

All journals balance; no double reclass; K/KC/R/C net to zero over full cycles.

## Previous findings

G-M1 RESOLVED (S4d3-5 and E text aligned; items owned by S4d3-4/-5). G-M2 RESOLVED in C4, C3, S4d3-4 and E, but OQ-2 still carries the old trigger (H-M2) and the record it relies on has no valid key (H-M1). G-M3 RESOLVED. G-L1, G-L2 RESOLVED (G-L2 not extended to returns: H-L1). G-L3 fixed but over-broad (H-M3).

## New findings

| # | Severity | Location | Problem | Required resolution |
|---|---|---|---|---|
| H-M1 | Medium | C3 "PER-LINK RECORD", C4 S4b interaction, S4d3-5 ("per-link record ... in the event record") | The record is stored "at the issue, for every link", but no link exists at the issue: in shape 2 the kind-2 link is written at the INVOICE approval, in direct mode there is none at all, in delivery-based revenue the invoice link comes later. S4d3-5 also puts it "in the event record", which C3 RECORD (M3) writes with the RECLASS, not the issue (shape 2: different transactions). G-M2's guarantee (pass-through reclass cancelled -> pending) depends on this record being keyed and written correctly. | Key the record per ISSUED LINE (delivery line, or the direct-mode invoice line), written in the issue's transaction (H, reclass_required, mapping version); links and the reclass record reference it. Align C3, C4, S4d3-4/-5, E. |
| H-M2 | Medium | OQ-2 ("the S4b `cogs` event is required whenever an attributed issue journal debited KC") | Stale trigger left in the owner question; contradicts C4/C3 (recorded reclass_required, including the shape-1 pass-through). Owner would approve the fail-open version. | Replace by the recorded reclass_required rule. |
| H-M3 | Medium | OQ-2 G-L3 clause, E ("a K change that would make C equal K or unset KC while links are open is refused"), C4 ("no differing C") | Refusing an inventory version that unsets KC (or makes C equal the new company K) "while reclass_required links are still open" can be PERMANENT: C3 accepts never-final lines (residual stays in K, never forced) and no write-off exists. It is also unnecessary: the reclass credits the K READ FROM THE ISSUE JOURNAL, so a later KC/K change affects only new issues (which fail closed); open links are only endangered because "differing C" at the revenue event is not defined relative to the recorded holder H. | Define the effect-time obligation check as "C effective, expense class, C != recorded H" (not != current company K); then drop the open-links refusal (or keep only the class/active checks on the still-recorded KC). Keep `cogs_pairing_inconsistent` for pairing only. Update E. |
| H-L1 | Low | OQ-4 ("K part = proportional") vs C3 cumulative rule | Not-yet-recognised return K parts are rounded independently, so the G-L2 overrun can recur via returns (e.g. cost 0.02, executed 4, return 1, link 1, return 1). | Apply the cumulative, capped attribution to every K-consuming event (links and not-yet-recognised returns). |
| H-L2 | Low | C2/C3 return rows | Dr R / Cr H (or Cr C) when R equals H (or C) is a self-cancelling journal; G-M3 asked for "no journal". | State: same account -> no journal. |
| H-L3 | Low | D table; OQ-2 | Cumulative attribution listed under S4d3-3 (judgements) though it is planner arithmetic (S4d3-2 says "proportional plus residual"); S4d3-5 KC selection omits "and KC set"; garbled double parenthetical in OQ-2 G-L3 sentence. | Editorial. |

Refusal codes: all reachable and slice-owned; none permanent except H-M3. OQ-1, OQ-3..OQ-7 answerable in one round; OQ-2 after H-M2/H-M3. Status stays PROPOSAL: no decision row, no migration, nothing activated (diff is two docs files).

* **Critical:** 0. **High:** 0. **Medium:** 3 (H-M1, H-M2, H-M3). **Low:** 3.
* **Verdict:** NOT confirmed: request changes (docs only). Fix H-M1..H-M3 (Lows fixed or recorded), then a further delta confirmation.

## Delta confirmation of c9525b33

Reviewer: independent subagent (separate context from the author), model family Claude Opus (claude-opus-5-5). Input: FULL diff `origin/main...origin/docs/phase-3-13-s4d3-cogs-clearing-design` at head c9525b332f0472291d755631035266dd48c0ac07 (2 docs files), plus `docs/PHASE-3.13-S4-ACCOUNTING-DESIGN.md` row (d) and D-325 for cross-check. Read only.

### Re-derivation (both shapes, KC set/unset)
| Case | Journals | Result |
|---|---|---|
| Shape 1 direct, C differs, KC set | Dr KC / Cr Inv; Dr C / Cr KC same txn, same date | KC 0; record reclass_required, H=KC |
| Shape 1 direct, C differs, KC unset | Dr K / Cr Inv; Dr C / Cr K (pass-through) | K 0; reclass_required=true, cancelled reclass -> pending (OQ-7) |
| Shape 1 equal C / no C | Dr K / Cr Inv only | issue_on_company_k; return credits H=K (=C if equal) -> R=H/C no journal rule OK |
| Shape 2, C differs, KC set | issue Dr KC; at invoice Dr C / Cr KC per link, cumulative capped | KC 0 on final lines; guard cogs_invoice_exceeds_unrecognised keeps KC >= 0 |
| Shape 2, KC unset / equal C / no C | refused cogs_revenue_timing_unproven | consistent with S4 design row (d) "WHATEVER the COGS account" (config-time refusal) |
| Partial invoices + returns (10 units/100: 6, return 3, 1) | 60 / 30 / residual 10 | K 0 in both orders; cumulative rule incl. K part of returns (H-L1) OK |
| Shape 2 return recognised / not recognised / legacy | Dr R / Cr C; Dr R / Cr KC; Dr R / Cr company K | nets to zero; R = H or C -> no journal (H-L2) OK |
| K/KC change after issue | reclass credits recorded H; check "C effective, expense, C != H" | no permanent refusal (H-M3 OK); pairing check only for pairing |
| Cancelled / reversed reclass | key freed -> OQ-7 re-create; reversed keeps key, blocks close | consistent with B7e and D-327 |
| Late invoice link | refused invoice_link_after_accounting (service; DB guard recommended in S4d3-5) | consistent |

Round-7 fixes: H-M1 FIXED (per-issued-line record, issue's transaction, S4d3-5). H-M2 FIXED (OQ-2 trigger = recorded reclass_required). H-M3 FIXED. H-L1, H-L2 FIXED. H-L3 PARTLY (see I-L2, I-L3).

### Findings
| ID | Severity | Where | Finding | Fix |
|---|---|---|---|---|
| I-M1 | Medium | C3 per-issued-line record; OQ-2 (reverse case, consequence (2) "NO transition rule"); S4d3-5; E | The record is written in the issue's own transaction, so every commercial issue line posted BEFORE the record migration (all S3d separate-mode deliveries and direct-mode invoices already approved) has NO row. The design calls such deliveries "recorded `issue_on_company_k`" and promises they are always invoiceable, but never says how they get that record. A fail-closed implementation reading a missing row as unreadable (`cogs_issue_source_unreadable`) re-creates the permanent deadlock E-H1 removed; the S4b `cogs` derivation and the return rule also read this record. | One rule: the S4d3-5 migration backfills (or the reader treats an absent row as) `issue_on_company_k` with H = the counter account read from that line's issue journal (always the company K: KC did not exist), mapping version none; drop "NO transition rule" wording to "no re-approval/transition sequence"; add a test (pre-migration delivery invoiced under a differing C: no reclass, no refusal; return credits company K). |
| I-L1 | Low | OQ-2, C4, S4d3-4, E | Mixed terminology "recorded per link" / "per-link reclass_required" next to the per-issued-line record (links only reference it). | Say "per issued line (inherited by its links)". |
| I-L2 | Low | D table S4d3-3 | "cumulative attribution" still listed under S4d3-3 although moved to S4d3-2 (H-L3). | Remove from S4d3-3. |
| I-L3 | Low | OQ-2 | Garbled double parenthetical in the pairing-check sentence remains (H-L3 claimed fixed). | Editorial. |
| I-L4 | Low | D table Migration column; OQ-6 | Migration lists omit the per-issued-line record migration (owned in C3 and the S4d3-5 content column) and the K-class rule on inventory versions (S4d3-3 says it is part of S4d3-5's migration). Each still needs its own approval, so no approval is pre-empted. | Add both to the column and to OQ-6. |
| I-L5 | Low | C3 "ONLY LINKS written ... (before the reclass runs, after them in the same transaction)" | Garbled phrase. | Editorial. |

Refusal codes: all reachable (cogs_issue_source_unreadable defensive, stated), each owned by a slice; none permanent once I-M1 is fixed. OQ-1..OQ-7 answerable in one round (OQ-4 as principle, blocked on O-3/S3f as stated). Status remains PROPOSAL: no code, migration, decision row or activation in the diff.

### Verdict
Critical 0, High 0, Medium 1 (I-M1), Low 5. NOT yet confirmed: fix I-M1 (one sentence plus one test line; Lows fixed or recorded), then the document is good enough to merge as a DESIGN PROPOSAL; a delta check of the I-M1 text only is sufficient.

# Final delta confirmation of 603b870c

Reviewer: independent subagent (separate context from the author), model family Claude Opus (claude-opus-5-5). Input: FULL diff `origin/main...origin/docs/phase-3-13-s4d3-cogs-clearing-design` at head 603b870cc592c792c1906d206612a22c84b9dcbd (2 docs files: design + review record), delta c9525b33..603b870c re-read. Read only; no push, no merge.

## I-M1 (pre-migration issue lines without a row): RESOLVED
* OQ-2 consequence (2) and D table S4d3-5 now state one reader rule: a missing per-issued-line row for a line posted BEFORE the issue-line record migration is read as `issue_on_company_k` with H taken from that line's issue journal (company K; KC did not exist), never `cogs_issue_source_unreadable`; no backfill, no production-data write; a missing row for a line issued AFTER the migration is an inconsistency and refused. "NO transition rule" now reads as no transition/re-approval sequence. E adds the test (pre-migration delivery invoiced under a differing C: no reclass, no refusal; its return credits company K).
* Deadlock: none. Old deliveries are always invoiceable; the S4b `cogs` derivation yields reclass_required = false for them, so no retroactive pending flood or close block.
* Fail-open: needs a prior integrity defect. The row is written in the issue's own transaction, so a post-migration line can lack its row only through a bug or tampering; the design refuses that case (fail closed). Refusal there is not a design deadlock (it is an inconsistency to repair, like `accounting_effect_inconsistent`).
* Residual gap (Low, J-L1): the document does not say HOW "before" vs "after" the migration is told apart, does not name the refusal code for the post-migration missing row, and E has no test for it. An implementer using a backdatable business date (document/posting date) as the discriminator would misread a post-migration line whose row was lost as legacy `issue_on_company_k` (fail open, cost left in K, no pending). Recommended for S4d3-5: the migration records a non-backdatable per-company cutover marker (e.g. the highest issue-line / stock-movement id existing at application, or equivalent monotonic sequence), never a business date; additionally any issue journal debiting KC is post-migration by construction; refusal code named (`accounting_effect_inconsistent` or `cogs_issue_source_unreadable`) and S4b reports it; test: delete the row of a post-migration line in a test DB (5433) -> invoice/return refused, close blocked. Belongs to the implementation slice; does not change any OQ answer.

## Lows of round 8
* I-L1 RESOLVED: the record and obligation are per issued line; remaining "per-link" uses concern cost attribution only.
* I-L2 RESOLVED: S4d3-3 row no longer lists cumulative attribution (it is in S4d3-2).
* I-L3 RESOLVED: no nested/garbled double parenthetical remains in OQ-2.
* I-L4 RESOLVED: D table migration column and OQ-6 list the per-issued-line record and the K-class rule on inventory versions, each with own approval.
* I-L5 RESOLVED: C3 "ONLY LINKS written in the approval transaction (before the reclass runs, in the same transaction)".

## Whole-document re-skim
* Status line, Part C, OQ-6 and D table consistently PROPOSAL: no code, no migration, no decision row, nothing activated; S4a refusal stays until S4d3-5; every migration needs separate approval.
* Refusal codes reachable and slice-owned; none permanent (J-L1 inconsistency case aside, by design fail closed).
* Journals re-derived for shape 1 (KC set / pass-through / equal C), shape 2 per-link cumulative capped attribution, partial invoices + returns, legacy and pre-migration lines: all balance and net to zero; no double reclass.
* OQ-1..OQ-7 answerable in ONE owner round (OQ-4 as a principle, blocked on O-3/S3f as stated).

## Verdict
* Critical 0, High 0, Medium 0, Low 1 (J-L1, may be recorded as an S4d3-5 implementation follow-up).
* MERGE AS DESIGN PROPOSAL: yes (subject to the exact-head CI and other merge gates).

## Author response (2026-12-02; design document revised, docs only)

| # | Response |
|---|---|
| H1 | Fixed. OQ-2 reworked: the recommendation is a SEPARATE commercial (sales) issue counter (asset-class clearing, 3.7A change, own migration approval); the company counter for non-sales issues is unchanged; making the single K an asset clearing account is recorded as rejected with its consequence; answerable in one round. |
| H2 | Fixed. Attribution uses only links written in the approval transaction; later `Invoices` links to a reclassed or approved shape-2 invoice are refused (`invoice_link_after_accounting`, a small link-service change in S4d3-5); a keyed reclass per late link is recorded as rejected; a shape-2 invoice without an executing source is refused. Tests added. |
| H3 | Fixed. Return reclass restated as Dr R / Cr C (invoiced) and Dr R / Cr K (delivered, not invoiced), R = the account the return's stock-in journal credits; balance shown; marked dependent on O-3 and S3f. |
| M1 | Fixed. Cancelled frees the key, Reversed keeps it; new OQ-7 with a permissioned manual re-create operation. |
| M2 | Fixed. Invariant stated; enforcement by a posting precondition (code change in S4d3-5) plus a derived inconsistency finding in S4b; test added. |
| M3 | Fixed. The S4d pairing rule is an explicit dependency of shape 2 and its test; version and K are recorded per reclass in an event record and the cogs check reads them. |
| M4 | Fixed. Shape is derived (mode and trigger), not stored; K-class rule checked from both sides and at effect; migrations stated truthfully (S4d3-3 none; S4d3-5 carries the migrations, each separately approved). |
| M5 | Fixed. Attribution per link; "final" = invoiced + returned = executed for the delivery line; otherwise the residual stays in K and is reported. |
| L1 | Fixed. NOT VERIFIED items replaced by the verified facts (B6, B7); the two items the record lists stay NOT VERIFIED. |
| L2 | Fixed. Amount read from the issue journal's K debit; negative-variant issue refused. |
| L3 | Fixed. Revenue-before-issue judged by date (`cogs_revenue_before_issue`). |
| L4 | Fixed. Stated in C2 and OQ-1. |
| L5 | Fixed. Own pre-lock of K, C and the issue journal accounts in C4. |

A re-review of these fixes is expected before activation (S4d3-1).

# Re-review of f077a631

* **PR / head:** #371, head f077a6313a139fc890dd5ab8119ad49dd07cf415 (confirmed by `git fetch` + `git rev-parse`). FULL diff `git diff origin/main...origin/docs/phase-3-13-s4d3-cogs-clearing-design`: 2 files, +166 (design doc +99, review record +67). origin/main now cde94482 (design cites b2b4a9cf; the facts re-checked below hold on cde94482).
* **Reviewer:** separate agent (Claude Code subagent), not the author's context. Model family: Claude Opus (claude-opus-5-5). Prompt: "Independent CRITICAL re-review (accounting design) of PR 371 ... verify H1-H3 / M1-M5 / L1-L5 resolved; build journals for shape 1, shape 2 with partial deliveries/invoices and per-link attribution, returns of invoiced and of delivered-not-invoiced goods, cancelled/reversed reclass; verify against origin/main (stock-in return credit R, sales issue counter vs 3.7A, 0008 source-key index, DocumentLink kind 2 write paths, invoice_link_after_accounting, S4b D-327, migration claims S4d3-3/-5); OQ-1..OQ-7 one round; classify."
* **Code read on origin/main:** `StockPosting.cs` 378/411/424 (receipt doc credits ReceiptCounter, issue debits IssueCounter); `InventoryAccounting.cs` 177-225 (counter rules: no class rule); 0008 line 437 `k_f559dc87 ... WHERE ... AND c_4e4c6448 <> 6`; `CommercialDocumentModel.cs` (`CommercialLinkKind` Invoices=2, Returns=3; `CommercialStatus`); `DocumentLinkService.cs` 120-175 (public route, both APPROVED; Returns only from an executing line to a Return-role doc; G4 comment); `company-0045` G4 ("not fired by a return, so a return of goods already invoiced stays allowed"); `CommercialDocumentService.cs` 635-652 (CancelAsync).

## Journals built

(a) Shape 1 (same approval, x = issued cost): Dr K x / Cr Inv x; Dr C x / Cr K x. Balanced; K nets 0; one inventory credit. OK.
(b) Shape 2: D1 line 10 units, cost 100: Dr K 100 / Cr Inv 100. I1 links 4: Dr C 40 / Cr K 40. I2 links 6 (invoiced 10 = executed, final): residual 60. K = 0. Two deliveries of different cost into one invoice line: per-link lines, aggregated per (C,K). OK. Period split: K carries 100 at end of P1, cleared in P2. OK (requires K asset: OQ-2).
(c) Return of invoiced goods: Dr Inv y / Cr R y (R = receipt counter, verified: a stock Receipt credits `ReceiptCounterAccountId`); Dr R / Cr C. K, R, C, Inv all net to 0 over the full cycle ONLY when the return reclass amount equals y. Delivered-not-invoiced: Dr Inv y / Cr R y; Dr R / Cr K. Nets to 0 under the same condition. The C2 "Net: Dr Inventory / Cr C" sentence is the net of the return pair only (wording).
(d) Cancelled reclass: key freed (0008 verified), pending `accounting_effect_failed`, OQ-7 re-create. OK. Reversed reclass: key kept; correction is a future op (fail closed: close blocked). OK. Issue journal cancelled/reversed independently after a posted reclass: K negative, caught by the C4 derived check. OK.
All proposed journals balance (Dr = Cr). Stranding possible in the cases of RR-H1, RR-M1, RR-M2 below.

## Previous findings

| # | Status |
|---|---|
| H1 | RESOLVED (OQ-2 separate commercial issue counter; single-K asset rejected with its consequence). Residual consequence see RR-M3. |
| H2 | RESOLVED. Public route verified (both docs APPROVED, `types.IsLinkAllowed`); refusing kind 2 to an approved shape-2 invoice closes the fail-open; shape-1 delivery-revenue + later invoice link has no COGS effect. Note RR-L2. |
| H3 | RESOLVED in principle (R verified as the receipt counter if S3f uses 3.7B receipts; Dr R/Cr C and Dr R/Cr K balance). Amount source see RR-M1. |
| M1 | RESOLVED (Cancelled frees, Reversed keeps; OQ-7). |
| M2 | RESOLVED (invariant, posting precondition + derived finding, test). |
| M3 | RESOLVED (pairing dependency explicit; recorded version and K). |
| M4 | RESOLVED (shape derived; K rule both sides and at effect; migrations listed in S4d3-5). |
| M5 | PARTLY: per-link attribution fixed; the "final" definition rests on a wrong G4 fact, see RR-H1. |
| L1-L5 | RESOLVED. |

## New findings

| # | Severity | Location | Problem | Required resolution |
|---|---|---|---|---|
| RR-H1 | High | B7d, C3 link-based attribution, OQ-3, OQ-4 | Part B says "invoiced plus returned is capped at the executed quantity (G4)". FALSE as a cap: G4 is an insert-time rule fired only by INVOICING links; 0045 and `DocumentLinkService` say it is "not fired by a return, so a return of goods already invoiced stays allowed". Returns (kind 3) can only come from the EXECUTING line (the delivery), never from the invoice, so a return against a partly invoiced delivery line does not say whether it returns invoiced or uninvoiced goods. Consequences: (1) "final when invoiced + returned = executed" may never be hit (invoice 6, return 6 of 10 gives 12) or be hit by a RETURN, while the residual rule gives it only to "the last link"; rounding residual or a whole quantity's cost strands in K; (2) whether the return reclass credits C or K (and hence the amounts of later invoice reclasses: e.g. D 10/100, I1 6 = 60, return 3, I2 1 final: residual 10 if the return was uninvoiced, 40 if it was invoiced) is undetermined, so D-322 "returns deterministic" fails and OQ-3/OQ-4 answers need a second round. | Correct B7d. Pin ONE deterministic classification in the OQ-3/OQ-4 recommendation (e.g. a return consumes the uninvoiced quantity first, executed − invoiced − earlier returns, consistent with G4 counting returns against invoiceable quantity; only the excess is a return of invoiced goods), define finality as invoiced + returned >= executed, and let the finalizing EVENT (invoice link or return) take the residual. Add the order-permutation tests (invoice-then-return, return-then-invoice, return finalizes). |
| RR-M1 | Medium | C2 return rows, C4 reversal bullet, OQ-4 | The return reclass is specified "at the ORIGINAL attributed unit cost, never recomputed" AND "clear whatever the return's stock-in credited (R)". These coincide only if O-3/D-323 values the stock-in at exactly that amount; D-323 option A has its own "final return takes the residual" rule (per return quantity), which can differ by rounding from this design's per-link residual. Any difference strands R. | State the amount source like C1: the return reclass amount is READ from the return stock-in journal's credit to R (not recomputed), and refuse when it differs from the attributed cost by more than the defined rounding; align the residual rule with D-323. |
| RR-M2 | Medium | C4 "Reversal" bullet | "Reversing the revenue event reverses the reclass in the same transaction": no such path exists. Verified: `CancelAsync` refuses an APPROVED document with effects (`document_has_effects`, D-051) or links (`document_has_links`, D-075), and the stock reversal refuses commercial-owned stock documents. If a future revenue reversal reversed the reclass without the physical effect, K (an ASSET under OQ-2) would hold cost no event can clear (shape 1: a new direct invoice issues new stock). The NOT VERIFIED "cancellation path" can be replaced by this fact. Also `HasEffectsAsync` must count the new COGS event record. | Replace the bullet: no reversal of a revenue event exists (D-051); any future one reverses the reclass only together with the physical effect / return path, or is refused; the COGS event record is an effect for `HasEffectsAsync`. |
| RR-M3 | Medium | OQ-2, C1, S4d3-5 | The separate commercial counter changes 3.7B `PlanJournal`'s account selection (it must know the stock document is commercial-owned); C1 says the issue journal is "never changed". Also, once the column is set, every S4a-approved mapping with C = company K becomes "differing" against the commercial counter at effect, so all existing equal-account configurations are re-judged (refused or become reclasses). Neither consequence is in OQ-2's answer or S4d3-5's content. | Add both to OQ-2's stated consequences and to S4d3-5 (StockPosting change, transition rule for existing versions) so OQ-2 is answered once. |
| RR-M4 | Medium | OQ-1 recommended answer, C1, C4 | "Equal-account and unproven-timing configurations stay refused" / "C = K: no journal, the timing refusal applies" reads as refusing ALL equal-account configurations, including shape 1 (same event, same date, timing proven), which S4a allows today and D-322 explicitly permits (equal account: no journal). An owner "yes" would approve a new refusal. | Reword: equal account allowed where issue and revenue are the same approval (shape 1); refused (`cogs_revenue_timing_unproven`) only where they differ (shape-2 timing with equal account). |
| RR-L1 | Low | C2 balance check | "Net: Dr Inventory / Cr C" is the net of the return pair only; over the full cycle all of Inv, K, R, C net to zero. | Say "net of the return pair". |
| RR-L2 | Low | C3 late-link refusal | `invoice_link_after_accounting` is a service-only check; the 0045 PostgreSQL guards are the stated authority for every other link rule. | Note whether S4d3-5 adds the DB guard (it would be in the company migration) or why service-only suffices (only path). |
| RR-L3 | Low | C3/OQ-7 | A Reversed reclass with no revenue reversal blocks the close until an un-designed "separate reviewed operation". Fail closed, acceptable; name it as a follow-up item, not an owner question. | Record as follow-up. |

Accounting balance: every proposed journal balances; K and R net to zero in shapes 1 and 2 and in both return rows PROVIDED RR-H1 (classification/finality) and RR-M1 (amount source) are fixed. No invented rule presented as decided; Part C stays PROPOSAL; migration claims per slice are truthful (S4d3-3/-4 none; S4d3-5 three company migrations, each separately approved; 0049 guard verified). OQ-1..OQ-7 are one-round EXCEPT OQ-3/OQ-4 (RR-H1) and OQ-1 wording (RR-M4).

* **Critical:** 0. **High:** 1 (RR-H1). **Medium:** 4. **Low:** 3.
* **Verdict:** request changes (docs only): fix RR-H1 and RR-M1..M4 before the owner questions are sent; H1-H3, M1-M4, L1-L5 of review 1 are resolved; M5 partly (via RR-H1).

## Author response to the re-review (2026-12-02; design document revised, docs only)

| # | Response |
|---|---|
| RR-H1 | Fixed. B7 (d) corrected (G4 is an insert-time cap on invoicing links only; returns are not capped and link from the delivery line). ONE rule pinned in C3, OQ-3 and OQ-4: a return consumes the uninvoiced quantity first; finality is invoiced + returned >= executed; the finalizing event takes the residual; worked example and order-permutation tests added. |
| RR-M1 | Fixed. The return reclass amount is READ from the return stock-in journal's credit to R, refused (`cogs_return_value_mismatch`) beyond currency rounding; alignment with D-323's residual rule when O-3 is answered. |
| RR-M2 | Fixed. The reversal bullet now states that no reversal of a revenue event exists (D-051, D-075), ties any future one to the physical effect and return path, and counts the COGS event record in `HasEffectsAsync`; the cancellation NOT VERIFIED item is resolved (B7 g). |
| RR-M3 | Fixed. OQ-2 now states both consequences (StockPosting account selection for commercial-owned issues; existing equal-account mappings become differing, with a transition rule) and S4d3-5 carries them. |
| RR-M4 | Fixed. OQ-1 reworded: equal account stays allowed in shape 1; refused only where issue and revenue events differ. |
| RR-L1 | Fixed ("net of the return pair"; full cycle nets to zero if the amount equals the stock-in credit). |
| RR-L2 | Fixed. The late-link refusal is a service check; the DB link guard is recommended for S4d3-5 in the same migration. |
| RR-L3 | Fixed. A reversed reclass's correction is a follow-up item, not an owner question. |

# Final confirmation of 6c42ce5f

* **PR / head:** #371, head 6c42ce5f48847e2521cc047cac0e782e46a227b8 (confirmed by `git fetch` + `git rev-parse`). FULL diff `git diff origin/main...origin/docs/phase-3-13-s4d3-cogs-clearing-design`: 2 files, +225 (design doc +99, review record +126). Read only; nothing pushed or merged.
* **Reviewer:** separate agent (Claude Code subagent), not the author's context. Model family: Claude Opus (claude-opus-5-5). Prompt: "Independent final CRITICAL confirmation (accounting design) of PR 371 ... verify RR-H1, RR-M1..M4, RR-L1..L3 resolved; re-check the pinned return/invoice rule with every permutation; return amount from the R credit and `cogs_return_value_mismatch`; OQ-2 consequences; OQ-1 wording vs S4a/D-322; HasEffectsAsync; late-link refusal; proposal status; OQ-1..OQ-7 one round; classify."
* **Code re-read on origin/main:** `tools/schema/company-0045-execution-integrity.cjs` G4 (lines 169-176: on an INVOICING link insert, `invoiced + new + returned <= executed`; returns (kind 3) are not capped by any guard); D-325 (COGS account OPTIONAL per type; equality with the latest issue counter); D-323 (O-3 option A: original cost, within returnable quantity, final return takes the residual).

## Permutations (delivery line executed 10, issued cost 100, K debited 100)

| Case | Journals | K | Result |
|---|---|---|---|
| invoice then return (I1 6, R 3, I2 1) | Dr C 60/Cr K 60; Dr R 30/Cr K 30; I2 final: Dr C 10/Cr K 10 | 0 | OK |
| return then invoice (R 3, I1 6, I2 1) | Dr R 30/Cr K 30; Dr C 60/Cr K 60; I2 final residual 10 | 0 | OK (G4 counts returns, so invoicing is capped at 7: consistent with "uninvoiced first") |
| return exceeding uninvoiced (I1 8, R 5) | Dr C 80/Cr K 80; return: uninvoiced 2 Dr R/Cr K 20 (final, residual 20), invoiced 3 Dr R 30/Cr C 30 | 0 | OK |
| return of everything (before or after invoicing) | Dr R 100/Cr K 100, or Dr C 100/Cr K 100 then Dr R 100/Cr C 100 | 0 | OK |
| SHAPE 1 return (direct invoice, or delivery-based revenue): reclass Dr C 100/Cr K 100 at the issue; return 3 | invoiced by kind-2 links = 0 (direct) or < executed, so the rule classifies the return as UNINVOICED: Dr R 30/Cr K 30 | -30 | WRONG: see F-H1 |
| final return with a rounding difference (executed 3, cost 100; I1 1 = 33.33, I2 1 = 33.33; return 1 final; stock-in credit to R 33.33 under D-323 per-return valuation) | K residual 33.34 must be credited, the amount READ from R is 33.33 | 0.01 stranded in K or R, or an unbalanced journal | see F-M1 |

Shape 2 permutations net K, R and C correctly; nothing is double-reclassed (late links refused; one key per document; finality fires once because the residual is taken once and the line is then final).

## Previous findings

| # | Status |
|---|---|
| RR-H1 | RESOLVED for shape 2 (B7 d corrected and VERIFIED against 0045 G4; one rule pinned; finality >=; finalizing event takes the residual; permutation tests). The rule's basis ("uninvoiced") is wrong outside shape 2: new F-H1. |
| RR-M1 | RESOLVED in principle (amount read from the R credit; `cogs_return_value_mismatch` beyond currency rounding; D-323 alignment). Interaction with the K residual: F-M1. Minor: C2 row 3 still says "by the returned attributed cost" (F-L1). |
| RR-M2 | RESOLVED (B7 g, C4 reversal bullet, `HasEffectsAsync` counts the event record; S4d3-5 carries it). |
| RR-M3 | RESOLVED (OQ-2 consequences (1) PlanJournal selection and (2) transition rule; S4d3-5 lists both). New gap in the same answer: F-H2. |
| RR-M4 | RESOLVED (OQ-1: equal account allowed in shape 1, refused only where issue and revenue events differ; consistent with S4a/D-325 and D-322). See F-L2. |
| RR-L1..L3 | RESOLVED. |
| Late-link refusal | RESOLVED (service check, DB guard recommended in S4d3-5). |
| Proposal status | Part C consistently PROPOSAL; no decision row; migrations truthful. |

## New findings

| # | Severity | Location | Problem | Required resolution |
|---|---|---|---|---|
| F-H1 | High | C3 classification, OQ-3, OQ-4 (and C2 rows 3/4) | The pinned rule classifies a return by UNINVOICED quantity (executed - invoiced links - earlier returns). The account that actually holds the cost is decided by RECOGNITION, not invoicing. In shape 1 the reclass clears K at the issue: a direct-mode invoice has no kind-2 links (invoiced = 0), and a separate-mode delivery-based-revenue delivery is recognised before any invoice link. Applying the OQ-3 answer as written, every shape-1 return is "uninvoiced" and posts Dr R / Cr K, driving K negative and leaving C overstated (only the derived inconsistency check catches it). C2 row 4 says "(shape 2)", but the OQ-3/OQ-4 recommended answers the owner approves carry no shape qualifier, so the owner would approve a wrong rule (second round). | Restate the rule on the NOT-YET-RECOGNISED quantity (cost still in K): shape 1 = 0 (every return is Dr R / Cr C); shape 2 = executed - invoiced - earlier unrecognised returns (equal to "uninvoiced" because late links are refused). Put this in C3, OQ-3 and OQ-4; add a shape-1 return test (direct invoice, and delivery-based revenue with a later invoice link). |
| F-H2 | High | OQ-2 recommended answer, C4, S4d3-5 | The COGS account is OPTIONAL per type (D-325). Under OQ-2 every commercial-owned issue debits the asset-class commercial counter KC, but a reclass (and the S4b `cogs` event) exists only for types whose line has a C. A sales type with no C (or no mapping line) parks its issued cost in the asset KC with no event, no pending item and no clearing: the H1 balance-sheet defect returns silently (fail open). | Pin in OQ-2 one of: (a) PlanJournal selects KC only when the effective mapping of the document's type has a C differing from the company K (otherwise the company K, as today), recorded in the event record; or (b) once KC is set, an approved commercial version must carry a C for every executing sales type, refused otherwise, and the derived check reports any KC balance per document without a reclass. Recommended (a). Add a test: type without C after KC is set posts nothing to KC (or is refused). |
| F-M1 | Medium | C3 finality, OQ-4 | Two exact constraints collide on a final return: the K part must equal the K residual (C3: "rounding never strands cost in K") and the total must equal the R credit READ from the stock-in (OQ-4). They differ by up to the rounding tolerance (D-323 values a non-final return proportionally), so within tolerance the mismatch refusal does not fire and the journal either does not balance or strands the difference in K or R; the claim "full cycle nets to zero" then fails. | Pin the split: K part = proportional, or the K residual when final; R amount = the stock-in credit; the difference (within tolerance) goes to C (state it as the proposal in OQ-4, so it is answered in the same round), or require exact equality and say a rounding difference refuses the return. Add a test. |
| F-L1 | Low | C2 row 3 | "Dr R / Cr C by the returned attributed cost" contradicts OQ-4 (amount read from the R credit). | Align the row text. |
| F-L2 | Low | OQ-1 vs OQ-2 | Once KC (asset) is set, C (expense class) can never equal it, so "equal account allowed in shape 1" no longer applies to that company (every shape-1 type with C reclasses). Transition rule: re-approving mappings requires an intermediate version without C (S4a refuses a differing C until S4d3-5); not stated. | State both as consequences in OQ-2. |
| F-L3 | Low | C3, OQ-3 | Returns are not capped by any 0045 guard; an "invoiced part" could exceed invoiced minus earlier invoiced returns (credits C for cost never reclassed). D-323 A "within returnable quantity" would refuse it at the stock-in, but that is undecided. | Add the COGS-side refusal (returned > executed cumulative) to the failure modes. |

* **Critical:** 0. **High:** 2 (F-H1, F-H2). **Medium:** 1 (F-M1). **Low:** 3.
* **OQ one round:** OQ-1, OQ-5, OQ-6, OQ-7 yes; OQ-2, OQ-3, OQ-4 not yet (F-H1, F-H2, F-M1). All proposed journals balance; shape-2 permutations net K, R and C to zero; nothing double-reclassed.
* **Verdict:** NOT confirmed: request changes (docs only). All earlier findings (H1-H3, M1-M5, L1-L5, RR-*) are resolved; fix F-H1, F-H2 and F-M1 (Lows fixed or recorded) and obtain a delta confirmation before the merge gates are judged.

## Author response to the final confirmation (2026-12-02; design document revised, docs only)

| # | Response |
|---|---|
| F-H1 | Fixed. The return rule is based on the NOT-YET-RECOGNISED quantity (cost still in K): zero in shape 1 (every return Dr R / Cr C), executed - invoiced - earlier not-yet-recognised returns in shape 2. Updated in C2 (rows 3 and 4), C3, OQ-3, OQ-4; tests added for shape-1 returns. |
| F-H2 | Fixed (recommended option a). The stock posting selects the commercial counter only when the type's effective mapping has a differing COGS account, otherwise the company K, recorded in the event record; the alternative (a C for every executing type) is recorded as not recommended. Test added. |
| F-M1 | Fixed. R amount = stock-in credit as read; K part proportional (K residual when final); C part = the difference, so the reclass balances and a rounding difference lands in C; beyond tolerance refused. Stated inside OQ-4. Test added. |
| F-L1 | Fixed (row text aligned with OQ-4). |
| F-L2 | Fixed. The re-approval sequence and the end of the equal-account allowance for such a company are stated in OQ-2. |
| F-L3 | Fixed. `cogs_return_exceeds_executed` COGS-side refusal added (C3) with a test. |

# Delta confirmation of 476446ba

* **PR / head:** #371, head 476446ba6d3ad668af6c0fb75beaf40b184f6e2d (confirmed by `git fetch` + `git rev-parse`). FULL diff `git diff origin/main...origin/docs/phase-3-13-s4d3-cogs-clearing-design`: 2 files, +283 (design doc +99, review record +184); delta vs 6c42ce5f read line by line. Read only; nothing pushed or merged.
* **Reviewer:** separate agent (Claude Code subagent), not the author's context. Model family: Claude Opus (claude-opus-5-5). Prompt: "Independent CRITICAL delta confirmation (accounting design) of PR 371 ... re-check the accounting end to end for BOTH shapes and every permutation (delivery, partial invoices, returns before/after invoicing, return larger than the not-yet-recognised quantity, final return rounding 33.34 vs 33.33, a type without COGS account, a company that switches mapping versions mid-life with the re-approval sequence) ... verify against code on origin/main ... OQ-1..OQ-7 one round; classify."
* **Code re-read on origin/main:** 0045 G4 (kind 2 from an executing line: invoiced + new + returned <= executed; kind 3 uncapped; executed = physical event kinds 1,2) VERIFIED; `StockPosting.PlanJournal` (StockPosting.cs:324) VERIFIED; `CommercialAccountingPending.Derived`: the mapping is read PER DocType of the document itself (delivery role 2 and invoice role 1 are DIFFERENT types with their own line, trigger and COGS account) from the LATEST version.

## Permutations re-run (delivery line executed 10, cost 100)

| Case | Journals | K / R / C | Result |
|---|---|---|---|
| Shape 1 direct invoice, return 3 (nyr = 0) | Dr C 100/Cr K 100 at issue; return Dr R 30/Cr C 30 | K 0, R 0 | OK (F-H1 fixed) |
| Shape 1 delivery revenue, later invoice link, return 3 | same; invoice carries no COGS key, no late-link refusal (it has no reclass) | K 0 | OK |
| Shape 2 I6, R3, I1 / R3, I6, I1 / I8, R5 / all returned | as round 3 (nyr formula = executed - invoiced - earlier nyr returns) | 0 / 0 | OK; `cogs_return_exceeds_executed` also caps the recognised part at invoiced - earlier recognised returns (derived) |
| Final return rounding (exec 3, cost 100, I1 33.33, I2 33.33, return 1 final, T 33.33) | Dr R 33.33, Dr C 0.01 / Cr K 33.34 | K 0, R 0, C 66.67 = inventory -66.67 | OK (F-M1 fixed, balances) |
| Type without C (static) | issue on company K, no reclass | KC untouched | OK (F-H2 static case) |
| Delivery type has differing C (issue -> KC), invoice type has no C, or a later version removes C before invoicing | issue Dr KC; invoice: no differing C, no `cogs` event, no reclass | KC stranded, no finding | FAIL: D-H1 |
| Delivery type no C (issue -> company K), invoice type differing C | reclass Cr company K, or refused by the K-class re-check forever | not stranded; undetermined | D-H1 |
| Re-approval sequence, re-approved C = company K | selection keeps company K (equal, no journal) | - | contradicts OQ-2 consequence (2) and the F-L2 sentence: D-M1 |

## Previous findings

| # | Status |
|---|---|
| F-H1 | RESOLVED (recognition-based rule, shape 1 = 0, in C2, C3, OQ-3, OQ-4; tests). |
| F-H2 | RESOLVED for the static case only; the selection is judged at the ISSUE on the issuing document's type/version while the reclass is judged at the REVENUE event on the invoice's type/version: D-H1. |
| F-M1 | RESOLVED (R = T as read, K part proportional/residual, C = T - K part; balances; stated inside OQ-4). Tolerance wording: D-L1. |
| F-L1, F-L3 | RESOLVED. |
| F-L2 | Text added, but now contradicts the F-H2 selection rule: D-M1. |

## New findings

| # | Severity | Location | Problem | Required resolution |
|---|---|---|---|---|
| D-H1 | High | OQ-2 selection rule, C4 S4b interaction, C4 "Mapping change between issue and revenue event", S4d3-5 | Shape 2: the stock posting chooses KC from "the effective mapping of the document's type" at the DELIVERY (the delivery type's line, that version), but the reclass and the S4b `cogs` event are required only "for a type whose effective line has a COGS account differing from K" at the INVOICE (invoice type, version at the revenue event). Delivery and invoice are different DocTypes with independent lines (verified in `CommercialAccountingPending`). If the delivery type has a differing C and the invoice type has none, or a new commercial version removes C before invoicing, the issued cost is parked in the asset KC, no reclass runs, no `cogs` event is required and no finding is raised: the round-1 H1 balance-sheet defect returns silently (fail open). The reverse mismatch (delivery on company K, invoice with differing C) either reclasses out of company K across periods or is refused forever by the K-class re-check; neither is stated. | Pin in OQ-2/C4 that the obligation follows the ISSUE JOURNAL, not the current mapping: a delivery line whose issue journal debited KC REQUIRES the reclass at its revenue event; the revenue-event approval is refused (`cogs_account_changed`) when no differing C is effective for it; the S4b `cogs` event is required by "an attributed issue journal debited KC" and any KC balance on a final line is `accounting_effect_inconsistent`; name which type's line drives the selection in shape 2 (tie it to the S4d pairing rule) and state the reverse case (company-K issue + differing C at the invoice: refused, or no reclass). Tests: delivery-type C / invoice-type no C; C removed by a later version before invoicing; reverse case. |
| D-M1 | Medium | OQ-2 consequence (2), transition rule, F-L2 sentence | With the new selection rule a C equal to the company K keeps the issue on the company K (equal, no journal), so "every S4a-approved mapping with C = company K counts as DIFFERING", the transition refusal, the intermediate version without C and "the equal-account allowance of OQ-1 no longer applies (every shape-1 type with a C reclasses)" no longer follow and contradict the rule the owner is asked to approve; an owner "yes" approves contradictory consequences (second round). | Rewrite consequence (2) consistently: C = company K stays equal (shape 1 no journal; shape 2 `cogs_revenue_timing_unproven`); keep the transition rule only if still needed (it is not, with the selection rule) and drop the re-approval sequence or say why it remains; align the D-325 equality sentence and the E test "existing equal-account mappings at the commercial-counter transition". |
| D-L1 | Low | OQ-4 tolerance | "K part differs from its proportional value beyond the tolerance -> refused" can refuse a legitimate FINAL return whose K residual has accumulated per-link rounding over many partial invoices (up to n x half a unit), blocking the return. | Exempt the final-return residual from that comparison (the residual is correct by construction) or define the tolerance per attributed link; keep the T-vs-attributed-cost check. |
| D-L2 | Low | OQ-2 selection rule vs OQ-1 order (shape 1 first) | Behaviour when the commercial counter column is NOT set and C differs (shape 1 built before OQ-2): fallback to company K as a pass-through, with shape 2 refused, is implied but not stated. | State it in OQ-2. |

* **Critical:** 0. **High:** 1 (D-H1). **Medium:** 1 (D-M1). **Low:** 2.
* **Accounting:** every proposed journal balances; K, R and C net to zero in shape 1, all shape-2 permutations and the final-return rounding case; nothing double-reclassed (one key per revenue document, late links refused, residual taken once). Code citations (G4, PlanJournal, 0008 partial index, DocumentLink kinds 2/3, per-DocType mapping) correct. Part C remains PROPOSAL; no decision row; migration claims truthful.
* **OQ one round:** OQ-1, OQ-3, OQ-4, OQ-5, OQ-6, OQ-7 yes; OQ-2 not yet (D-H1, D-M1).
* **Verdict:** NOT confirmed: request changes (docs only). F-H1, F-M1, F-L1, F-L3 resolved; F-H2 only for the static case. Fix D-H1 and D-M1 (Lows fixed or recorded), then a further delta confirmation.

## Author response to the delta confirmation (2026-12-02; design document revised, docs only)

| # | Response |
|---|---|
| D-H1 | Fixed in OQ-2, C4 and S4d3-5. The reclass obligation follows the ISSUE JOURNAL: a line whose issue debited KC must be reclassified at its revenue event; the revenue-event approval is refused (`cogs_account_changed`) when no differing C is effective for its type; the S4b `cogs` event is required whenever an attributed issue journal debited KC; a KC balance on a final line is `accounting_effect_inconsistent`. The type that drives the selection is the type of the document that carries the issue; the pairing rule validates C consistency between paired delivery and invoice types. The reverse case (issue on company K, revenue type with a differing C) is refused (`cogs_revenue_timing_unproven`). Tests added for both. |
| D-M1 | Fixed. OQ-2 consequences rewritten consistently with the selection rule: C equal to the company K stays equal (no journal in shape 1, timing refusal in shape 2); the transition rule and the re-approval sequence are dropped (not needed); the D-325 sentence and the test item are aligned. |
| D-L1 | Fixed. The final-return K residual is exempt from the proportional comparison; the T-versus-attributed-cost check stays. |
| D-L2 | Fixed. C differing with KC not set: company K as pass-through, valid in shape 1 only; shape 2 refused. |

# Delta confirmation of ec7936d1

Reviewer: independent agent (separate session, not the author's context), model family Claude Opus (claude-opus-5-5). Read-only. Input: FULL diff `origin/main...origin/docs/phase-3-13-s4d3-cogs-clearing-design` at ec7936d1 (2 files, +335), plus the delta 476446ba..ec7936d1. Accounting re-derived end to end for both shapes, return permutations, cross-type and version-change cases.

## Re-derivation (delta-relevant rows)

| Case | Journals | Net | Result |
|---|---|---|---|
| Shape 1, differing C, KC set (direct invoice / delivery-based revenue) | Dr KC / Cr Inv; Dr C / Cr KC (same tx, same date) | KC 0, C = cost | OK |
| Shape 1, differing C, KC not set | Dr K / Cr Inv; Dr C / Cr K pass-through | K 0 | OK (D-L2 fixed) |
| Shape 2, (differing, differing) pairing | Dr KC at delivery; Dr C / Cr KC at invoice per link, residual on final event | KC 0 on final lines | OK |
| Shape 2, delivery C differs, invoice type none (static) | refused at commercial version approval (pairing consistency) | - | OK (D-H1 static) |
| Shape 2, KC deliveries outstanding, later version removes C | invoice refused `cogs_account_changed`; KC stays, line not final, reported by clearing check; remedy: re-approve a differing C | not silent | OK (fail closed, remedy exists) |
| Shape 2, company-K deliveries outstanding (approved under a no-C version or before KC set), later version gives (differing, differing) | invoice refused `cogs_revenue_timing_unproven` (reverse case) with NO remedy; reverting the version dead-ends the new KC deliveries instead (mixed population under one invoice type cannot all be invoiced) | not stranded in GL, but deliveries permanently uninvoiceable | E-H1 |
| Shape 2, return 10 (all nyr, final, Dr R 100 / Cr KC 100), then I1 links 10 (G4 allows: invoiced <= executed, returns not counted) | per-link formula Dr C 100 / Cr KC 100 -> KC -100; or residual 0 -> no journal: unspecified | M2 invariant violated if per-link | E-M2 |
| Final-return rounding (exec 3, cost 100, I1 33.33, I2 33.33, return final, T 33.33) | Dr R 33.33, Dr C 0.01 / Cr KC 33.34 | KC 0, R 0 | OK; proportional K comparison exempt on final return (D-L1 fixed) |
| Return beyond uninvoiced (exec 10 cost 100, I1 8, return 4) | Dr R 40 / Cr KC 20, Cr C 20 (KC part = residual 20) | KC 0, C 60 | OK |

All proposed journals balance; no double reclass (one key per revenue document, late links refused, residual taken once).

## Previous findings

| # | Status |
|---|---|
| D-H1 | Largely RESOLVED in OQ-2 (selection by the issue-carrying type, obligation follows the issue journal, `cogs_account_changed`, pairing consistency, reverse case named, KC on final line = `accounting_effect_inconsistent`; C4 mapping-change bullet, S4d3-5, tests). Residual: C4 "S4b interaction" bullet not aligned (E-M1); reverse-case remedy missing (E-H1). |
| D-M1 | RESOLVED (equal C stays equal per S4a/D-322/D-325; no re-approval sequence; E test aligned). The new claim "NO transition rule ... needed" is however false for in-flight deliveries (E-H1). |
| D-L1 | RESOLVED. |
| D-L2 | RESOLVED. |

## New findings

| # | Severity | Location | Problem | Required resolution |
|---|---|---|---|---|
| E-H1 | High | OQ-2 REVERSE CASE and consequence (2); E tests | The reverse-case refusal (`cogs_revenue_timing_unproven`) is permanent and has no remedy. It is reached on the ordinary activation path: a company with uninvoiced deliveries posted to the company K (types without C, or before KC was set) approves a version giving the paired types a differing C; those deliveries can never be invoiced. Reverting the version instead dead-ends every KC delivery made meanwhile (`cogs_account_changed`). Consequence (2) tells the owner "NO transition rule ... is needed", so a one-round "yes" approves a workflow deadlock unknowingly. Also the pairing consistency is checked only at commercial version approval, not when a new inventory accounting version changes K (which flips equal/differing). | Make the obligation symmetric with "follows the issue journal": an attributed link whose issue debited the company K requires NO reclass (cost recognised at issue under the configuration then effective; recorded in the event record), with the mixed invoice handled per link; OR state an explicit transition rule (no differing-C version for a type pair while approved deliveries of it are not final; refusal code named) as an accepted consequence. Run the pairing consistency also on inventory accounting version approval. Tests: open company-K deliveries then differing C; mixed-link invoice; K change flips the pairing. |
| E-M1 | Medium | C4 "S4b interaction" bullet; S4d3-4 row | Still says the `cogs` event is required "for a type whose effective line has a COGS account differing from K" (the fail-open wording D-H1 asked to replace); OQ-2 now says "whenever an attributed issue journal debited KC". S4d3-4 implements from C4. | Align C4 and the S4d3-4 row with OQ-2 (trigger = attributed issue journal debited KC, recorded K). |
| E-M2 | Medium | C3 attribution/finality; OQ-3; E tests | G4 caps invoiced <= executed without counting returns, so an invoice link can arrive after the line is already final (e.g. full uninvoiced return, then invoice of the same quantity). The per-link formula then credits KC beyond what remains (KC negative, invariant M2), and the rule for events after finality (residual 0? refuse?) is not stated. Same gap when an invoice makes invoiced + returned > executed (residual < proportional: stated rule gives the residual, which is correct, but only implicitly). | State: any attribution to a final line, or beyond the line's remaining KC, takes min(proportional, remaining residual), i.e. 0 after finality (or refuse with a named code); test the "return all, then invoice" order. |
| E-L1 | Low | OQ-2 consequence (3) vs selection rule | (3) says a differing C in shape 1 is judged against "the company K pass-through", but the selection rule puts a shape-1 issue on KC whenever KC is set. | Say "KC when set, otherwise the company K pass-through (shape 1 only)". |
| E-L2 | Low | C4 effect-time re-check | Lists `cogs_timing_unproven`; everywhere else `cogs_revenue_timing_unproven`. | Use one code. |

Refusal reachability: `cogs_account_changed` (mapping/chart change; KC obligation without differing C), `cogs_revenue_timing_unproven` (equal C shape 2; KC not set shape 2; reverse case), `accounting_effect_inconsistent` (derived: KC on final line, non-Posted issue, negative K), `cogs_return_value_mismatch` (T vs attributed beyond tolerance), `cogs_return_exceeds_executed` (cumulative returns) are all reachable and consistent across OQs, S4d3-5 and E, except E-M1 (C4/S4d3-4) and E-L2.

* **Critical:** 0. **High:** 1 (E-H1). **Medium:** 2 (E-M1, E-M2). **Low:** 2.
* **Status:** Part C remains PROPOSAL; no decision row, no migration, nothing activated. OQ-2 consistent with S4a/D-322/D-325. OQ one round: OQ-1, OQ-3 (after E-M2), OQ-4..OQ-7 yes; OQ-2 not yet (E-H1).
* **Verdict:** NOT confirmed: request changes (docs only). D-H1 mostly, D-M1, D-L1, D-L2 resolved. Fix E-H1, E-M1, E-M2 (Lows fixed or recorded), then a further delta confirmation.

## Author response to the delta confirmation of ec7936d1 (2026-12-02; design document revised, docs only)

| # | Response |
|---|---|
| E-H1 | Fixed with option (a), the recommendation: a symmetric per-link rule. A link whose issue debited the company K (delivered before a differing C or KC was effective) needs no reclass, is recorded `issue_on_company_k`, and can always be invoiced; the exposure (its COGS stays at the issue date) is an owner-accepted consequence in OQ-2 and listed by a derived report. `cogs_revenue_timing_unproven` remains for new shape-2 issues with an equal C. The pairing-consistency check also runs when an inventory accounting version changes K or KC (`cogs_pairing_inconsistent`). Tests added. |
| E-M1 | Fixed. C4 S4b bullet and S4d3-4 now require the `cogs` event whenever an attributed issue journal debited KC. |
| E-M2 | Fixed. The COGS side refuses an invoice link above the delivery line's not-yet-recognised quantity (`cogs_invoice_exceeds_unrecognised`); test "return everything, then invoice" added. |
| E-L1 | Fixed. Consequence (3): KC set means the issue debits KC; the company K pass-through applies only while KC is not set (shape 1). |
| E-L2 | Fixed. `cogs_revenue_timing_unproven` used consistently. |

# Delta confirmation of 86118e8f

Reviewer: independent agent (separate session, not the author's context), model family Claude Opus (claude-opus-5-5). Read-only. Input: FULL diff `origin/main...origin/docs/phase-3-13-s4d3-cogs-clearing-design` at 86118e8fc73ed57f24ebe0541bd49e504ae5d785 (2 files, +390), plus the delta ec7936d1..86118e8f. Part B spot-checked on origin/main (0049 guard codes, `CommercialAccountingEventKey` revenue-only read path in `CommercialAccountingPending`, `document_has_effects`/`document_has_links` in `CancelAsync`, `KeyOf` = `stock_document:<id>`, `invoice_source_must_be_executing`): still correct.

## Re-derivation

| Case | Journals | Net | Result |
|---|---|---|---|
| Shape 1, KC set | Dr KC / Cr Inv; Dr C / Cr KC same tx | KC 0 | OK |
| Shape 1, KC not set (pass-through) | Dr K / Cr Inv; Dr C / Cr K same tx | K 0 while the reclass lives | OK; but see G-M2 (cancelled reclass undetected) |
| Shape 2, KC deliveries, invoice per link + final residual | Dr C / Cr KC | KC 0 on final lines | OK (G-L2 rounding edge) |
| Mixed invoice line: link A from KC delivery, link B from legacy company-K delivery | Dr C / Cr KC for A only; B recorded `issue_on_company_k` | KC 0, company K keeps B's cost (stated exposure) | OK, balanced |
| Legacy company-K deliveries, then version with differing C | invoices accepted, no reclass for those links | no deadlock | E-H1 RESOLVED in OQ-2/C4 |
| Return all (uninvoiced), then invoice same qty | refused `cogs_invoice_exceeds_unrecognised` | KC never negative | E-M2 RESOLVED |
| KC deliveries open, later version removes C / K change makes C equal | invoice refused `cogs_account_changed`; remedy = new version | not permanent | OK (G-L3) |
| Legacy company-K link invoiced, then returned (after S3f) | rule: invoiced qty is "recognised" -> Dr R / Cr C | C credited for cost never debited to C; company K never cleared | G-M3 |
| Shape 1 delivery-based revenue, later invoice link | literal C3 guard: link qty > NYR (= 0 in shape 1) -> refused | would block every invoice | G-L1 (scope wording) |

All proposed journals balance; no double reclass; KC non-negative except the rounding edge G-L2.

## Previous findings

| # | Status |
|---|---|
| E-H1 | RESOLVED in OQ-2, C4 S4b bullet, OQ-2 consequence (2) and the review record; exposure honestly stated as an owner-accepted consequence with a derived report. Residual stale text: G-M1. |
| E-M1 | RESOLVED (C4, S4d3-4). Side effect: G-M2. |
| E-M2 | RESOLVED (C3 guard, test). Scope wording: G-L1. |
| E-L1, E-L2 | RESOLVED. |

## New findings

| # | Severity | Location | Problem | Required resolution |
|---|---|---|---|---|
| G-M1 | Medium | S4d3-5 row ("`cogs_revenue_timing_unproven` for the reverse case"); E "Review-driven additions" ("delivery on company K with an invoice type that has a differing C: refused (`cogs_revenue_timing_unproven`)") | Both still state the OLD reverse-case refusal that OQ-2 now replaces by `issue_on_company_k` (no refusal); the same E bullet also says the deadlock sequence "invoices without refusal": a direct contradiction the implementing slices follow. Also no slice owns the new items: the `cogs_pairing_inconsistent` re-check on INVENTORY accounting version approval (S4d3-5 only names the commercial-version check), the `cogs_invoice_exceeds_unrecognised` guard, the per-link `issue_on_company_k` record and the derived legacy-exposure report (S4d3-4). | Replace both stale sentences by the per-link rule; add the four items to S4d3-4/S4d3-5. |
| G-M2 | Medium | C4 S4b interaction, OQ-2 ("`cogs` event required whenever an attributed issue journal debited KC"), S4d3-4, OQ-7 | The trigger misses the shape-1 KC-NOT-SET pass-through (issue on company K under a differing C, reclass Dr C / Cr K required). If that draft reclass is cancelled (journals are cancellable independently, B6; key freed, B7e) nothing is pending, the close is not blocked and the cost stays on company K (possibly asset class, B7b): fail open; OQ-7's premise "a cancelled reclass would sit as accounting_effect_failed" is false for it. | Require the `cogs` event whenever the RECORDED per-link choice says a reclass is required (issue debited KC, OR company-K pass-through under a differing C); `issue_on_company_k` only for links whose type had no differing C at the issue; derive from the record, not from the journal account alone. Test: cancel a shape-1 pass-through reclass -> pending, close blocked. |
| G-M3 | Medium | C2 return rows, C3 return rule, OQ-3, OQ-4 | The return rule classifies by quantity (not-yet-recognised first, the excess is "recognised" -> Dr R / Cr C). For an `issue_on_company_k` link the invoiced quantity's cost is in company K, never in C, so its return credits C for cost never debited to C and leaves company K uncleared (K and C do not net; if K is asset class, asset overstated). OQ-3/OQ-4 would be approved with a rule that is wrong for the links OQ-2 introduces (second round). | State in C2/C3 and OQ-3/OQ-4: the return reclass credits the account where THAT link's cost sits per the per-link record (KC/C as today; company K for `issue_on_company_k` links, i.e. Dr R / Cr company K, or no journal when R = company K). Test after S3f. |
| G-L1 | Low | C3 remaining-quantity guard | Not scoped: read literally it refuses every invoice link in shape-1 delivery-based revenue (NYR is always 0 there), a permanent refusal of ordinary invoicing. | Scope it to links whose invoice is the revenue event (shape 2); in shape 1 an invoice link adds no COGS step. |
| G-L2 | Low | C3 per-link attribution, C1 invariant | Independently rounded non-final links can exceed the remaining cost (e.g. cost 0.02, executed 4, three links of 1 at 0.005 rounded half-up = 0.03): KC transiently negative and a negative final residual, contrary to "KC never negative". | Attribute cumulatively (round(cost x cumulative qty / executed) - already attributed) or min(proportional, remaining); planner test. |
| G-L3 | Low | OQ-2 inventory-version re-check | `cogs_pairing_inconsistent` covers only pairing consistency; an inventory version that makes both paired C equal to the new K, or unsets KC, while a shape-2 differing-C version is effective is accepted, then new deliveries refuse `cogs_revenue_timing_unproven` and open KC links refuse `cogs_account_changed` at effect (recoverable by a new version, so not permanent). | Either also refuse such inventory versions (same check) or state the effect-time behavior as accepted; test. |

Refusal codes: `cogs_account_changed`, `cogs_revenue_timing_unproven`, `cogs_pairing_inconsistent`, `cogs_invoice_exceeds_unrecognised`, `cogs_issue_source_unreadable`, `cogs_revenue_before_issue`, `cogs_return_exceeds_executed`, `cogs_return_value_mismatch`, `invoice_link_after_accounting`, `accounting_effect_inconsistent` are all reachable; none permanent (each has a version/configuration remedy) except as noted in G-L1 wording; usage consistent across C, OQ and E except G-M1.

* **Critical:** 0. **High:** 0. **Medium:** 3 (G-M1, G-M2, G-M3). **Low:** 3.
* **Status:** Part C remains PROPOSAL; no decision row, no migration, nothing activated. OQ one round: OQ-1, OQ-5, OQ-6, OQ-7 (after G-M2) yes; OQ-2 yes after G-M1/G-M2 text alignment; OQ-3/OQ-4 after G-M3.
* **Verdict:** NOT confirmed: request changes (docs only). E-H1, E-M1, E-M2, E-L1, E-L2 resolved. Fix G-M1..G-M3 (Lows fixed or recorded), then a further delta confirmation.

## Author response to the delta confirmation of 86118e8f (2026-12-02; design document revised, docs only)

| # | Response |
|---|---|
| G-M1 | Fixed. The S4d3-5 row and the test plan now say a delivery issued on company K is invoiced without reclass and recorded `issue_on_company_k`; owning slices: `cogs_pairing_inconsistent` at inventory version approval and the per-link record in S4d3-5, `cogs_invoice_exceeds_unrecognised` in S4d3-3, the derived legacy-exposure report in S4d3-4. |
| G-M2 | Fixed. The S4b `cogs` event and OQ-7 key on the recorded per-link `reclass_required` choice (KC and the shape-1 pass-through), so a cancelled pass-through reclass shows pending and blocks the close. |
| G-M3 | Fixed in C3, OQ-3 and OQ-4. Returns of `issue_on_company_k` links credit the account that holds their cost (company K), never C; the per-link record stores the cost holder. |
| G-L1 | Fixed. `cogs_invoice_exceeds_unrecognised` applies in shape 2 only. |
| G-L2 | Fixed. Cumulative attribution per delivery line, capped at the remaining cost. |
| G-L3 | Fixed. The K-change check also refuses a change that makes an effective C equal the new K, or unsets KC, while `reclass_required` links are open. |

# Delta confirmation of 84a32b26

Reviewer: independent agent, separate context, model family Claude Opus (claude-opus-5-5). Input: FULL diff `origin/main...origin/docs/phase-3-13-s4d3-cogs-clearing-design` at 84a32b262e5f8bd3380269b060a56072010999ec (2 files, docs only: design + review record). Read-only.

## Re-derivation (end to end)

| Scenario | Journals | Result |
|---|---|---|
| Shape 1, KC set | Dr KC / Cr Inv; Dr C / Cr KC (same tx) | balanced, KC 0, reclass_required |
| Shape 1, KC unset (pass-through) | Dr K / Cr Inv; Dr C / Cr K | balanced, K 0; cancelled reclass -> pending via recorded reclass_required (G-M2) - but see H-M1 (record key) |
| Shape 2 per link, partial + final residual (cumulative, capped) | Dr C / Cr KC per link | KC never negative for invoice links; residual on final event |
| Mixed legacy company-K + KC links on one invoice | reclass only for KC links | correct; legacy link no journal, reported |
| Return shape 2 uninvoiced / invoiced / legacy | Dr R / Cr KC; Dr R / Cr C; Dr R / Cr company K | nets (G-M3 fixed in C3, OQ-3, OQ-4); R = H/C zero journal unstated (H-L2) |
| Return all, then invoice | invoice refused `cogs_invoice_exceeds_unrecognised` (shape 2 only, G-L1 fixed) | OK |
| Invoice link after final / late link | G4 or unrecognised guard; `invoice_link_after_accounting` | OK |
| Inventory version unsets KC while a never-final KC line is open | refused (G-L3 fix) with no remedy: lines may stay never-final by design, no write-off | H-M3 |
| Direct mode | shape 1, no links | per-"link" record undefined (H-M1) |

All journals balance; no double reclass; K/KC/R/C net to zero over full cycles.

## Previous findings

G-M1 RESOLVED (S4d3-5 and E text aligned; items owned by S4d3-4/-5). G-M2 RESOLVED in C4, C3, S4d3-4 and E, but OQ-2 still carries the old trigger (H-M2) and the record it relies on has no valid key (H-M1). G-M3 RESOLVED. G-L1, G-L2 RESOLVED (G-L2 not extended to returns: H-L1). G-L3 fixed but over-broad (H-M3).

## New findings

| # | Severity | Location | Problem | Required resolution |
|---|---|---|---|---|
| H-M1 | Medium | C3 "PER-LINK RECORD", C4 S4b interaction, S4d3-5 ("per-link record ... in the event record") | The record is stored "at the issue, for every link", but no link exists at the issue: in shape 2 the kind-2 link is written at the INVOICE approval, in direct mode there is none at all, in delivery-based revenue the invoice link comes later. S4d3-5 also puts it "in the event record", which C3 RECORD (M3) writes with the RECLASS, not the issue (shape 2: different transactions). G-M2's guarantee (pass-through reclass cancelled -> pending) depends on this record being keyed and written correctly. | Key the record per ISSUED LINE (delivery line, or the direct-mode invoice line), written in the issue's transaction (H, reclass_required, mapping version); links and the reclass record reference it. Align C3, C4, S4d3-4/-5, E. |
| H-M2 | Medium | OQ-2 ("the S4b `cogs` event is required whenever an attributed issue journal debited KC") | Stale trigger left in the owner question; contradicts C4/C3 (recorded reclass_required, including the shape-1 pass-through). Owner would approve the fail-open version. | Replace by the recorded reclass_required rule. |
| H-M3 | Medium | OQ-2 G-L3 clause, E ("a K change that would make C equal K or unset KC while links are open is refused"), C4 ("no differing C") | Refusing an inventory version that unsets KC (or makes C equal the new company K) "while reclass_required links are still open" can be PERMANENT: C3 accepts never-final lines (residual stays in K, never forced) and no write-off exists. It is also unnecessary: the reclass credits the K READ FROM THE ISSUE JOURNAL, so a later KC/K change affects only new issues (which fail closed); open links are only endangered because "differing C" at the revenue event is not defined relative to the recorded holder H. | Define the effect-time obligation check as "C effective, expense class, C != recorded H" (not != current company K); then drop the open-links refusal (or keep only the class/active checks on the still-recorded KC). Keep `cogs_pairing_inconsistent` for pairing only. Update E. |
| H-L1 | Low | OQ-4 ("K part = proportional") vs C3 cumulative rule | Not-yet-recognised return K parts are rounded independently, so the G-L2 overrun can recur via returns (e.g. cost 0.02, executed 4, return 1, link 1, return 1). | Apply the cumulative, capped attribution to every K-consuming event (links and not-yet-recognised returns). |
| H-L2 | Low | C2/C3 return rows | Dr R / Cr H (or Cr C) when R equals H (or C) is a self-cancelling journal; G-M3 asked for "no journal". | State: same account -> no journal. |
| H-L3 | Low | D table; OQ-2 | Cumulative attribution listed under S4d3-3 (judgements) though it is planner arithmetic (S4d3-2 says "proportional plus residual"); S4d3-5 KC selection omits "and KC set"; garbled double parenthetical in OQ-2 G-L3 sentence. | Editorial. |

Refusal codes: all reachable and slice-owned; none permanent except H-M3. OQ-1, OQ-3..OQ-7 answerable in one round; OQ-2 after H-M2/H-M3. Status stays PROPOSAL: no decision row, no migration, nothing activated (diff is two docs files).

* **Critical:** 0. **High:** 0. **Medium:** 3 (H-M1, H-M2, H-M3). **Low:** 3.
* **Verdict:** NOT confirmed: request changes (docs only). Fix H-M1..H-M3 (Lows fixed or recorded), then a further delta confirmation.

## Author response to the delta confirmation of 84a32b26 (2026-12-02; design document revised, docs only)

| # | Response |
|---|---|
| H-M1 | Fixed. The record is keyed per ISSUED LINE (delivery line, or direct-mode invoice line) and written in the issue's own transaction; links and the reclass record reference it; it is a company migration in S4d3-5, distinct from the reclass event record. |
| H-M2 | Fixed. OQ-2 now uses the recorded per-issued-line `reclass_required` trigger, same as C4 (covers the shape-1 pass-through). |
| H-M3 | Fixed. The open-links refusal is dropped; the effect-time check is "C effective, expense class, C different from the recorded cost holder H"; `cogs_pairing_inconsistent` stays for pairing only; a later K or KC change affects new issues only. |
| H-L1 | Fixed. The cumulative capped rounding rule also governs the K part of returns. |
| H-L2 | Fixed. When R equals the account to credit, no journal is posted for that part. |
| H-L3 | Fixed. Cumulative attribution is in S4d3-2; KC selection says "when KC is set"; OQ-2 wording cleaned. |

# Delta confirmation of c9525b33

Reviewer: independent subagent (separate context from the author), model family Claude Opus (claude-opus-5-5). Input: FULL diff `origin/main...origin/docs/phase-3-13-s4d3-cogs-clearing-design` at head c9525b332f0472291d755631035266dd48c0ac07 (2 docs files), plus `docs/PHASE-3.13-S4-ACCOUNTING-DESIGN.md` row (d) and D-325 for cross-check. Read only.

### Re-derivation (both shapes, KC set/unset)
| Case | Journals | Result |
|---|---|---|
| Shape 1 direct, C differs, KC set | Dr KC / Cr Inv; Dr C / Cr KC same txn, same date | KC 0; record reclass_required, H=KC |
| Shape 1 direct, C differs, KC unset | Dr K / Cr Inv; Dr C / Cr K (pass-through) | K 0; reclass_required=true, cancelled reclass -> pending (OQ-7) |
| Shape 1 equal C / no C | Dr K / Cr Inv only | issue_on_company_k; return credits H=K (=C if equal) -> R=H/C no journal rule OK |
| Shape 2, C differs, KC set | issue Dr KC; at invoice Dr C / Cr KC per link, cumulative capped | KC 0 on final lines; guard cogs_invoice_exceeds_unrecognised keeps KC >= 0 |
| Shape 2, KC unset / equal C / no C | refused cogs_revenue_timing_unproven | consistent with S4 design row (d) "WHATEVER the COGS account" (config-time refusal) |
| Partial invoices + returns (10 units/100: 6, return 3, 1) | 60 / 30 / residual 10 | K 0 in both orders; cumulative rule incl. K part of returns (H-L1) OK |
| Shape 2 return recognised / not recognised / legacy | Dr R / Cr C; Dr R / Cr KC; Dr R / Cr company K | nets to zero; R = H or C -> no journal (H-L2) OK |
| K/KC change after issue | reclass credits recorded H; check "C effective, expense, C != H" | no permanent refusal (H-M3 OK); pairing check only for pairing |
| Cancelled / reversed reclass | key freed -> OQ-7 re-create; reversed keeps key, blocks close | consistent with B7e and D-327 |
| Late invoice link | refused invoice_link_after_accounting (service; DB guard recommended in S4d3-5) | consistent |

Round-7 fixes: H-M1 FIXED (per-issued-line record, issue's transaction, S4d3-5). H-M2 FIXED (OQ-2 trigger = recorded reclass_required). H-M3 FIXED. H-L1, H-L2 FIXED. H-L3 PARTLY (see I-L2, I-L3).

### Findings
| ID | Severity | Where | Finding | Fix |
|---|---|---|---|---|
| I-M1 | Medium | C3 per-issued-line record; OQ-2 (reverse case, consequence (2) "NO transition rule"); S4d3-5; E | The record is written in the issue's own transaction, so every commercial issue line posted BEFORE the record migration (all S3d separate-mode deliveries and direct-mode invoices already approved) has NO row. The design calls such deliveries "recorded `issue_on_company_k`" and promises they are always invoiceable, but never says how they get that record. A fail-closed implementation reading a missing row as unreadable (`cogs_issue_source_unreadable`) re-creates the permanent deadlock E-H1 removed; the S4b `cogs` derivation and the return rule also read this record. | One rule: the S4d3-5 migration backfills (or the reader treats an absent row as) `issue_on_company_k` with H = the counter account read from that line's issue journal (always the company K: KC did not exist), mapping version none; drop "NO transition rule" wording to "no re-approval/transition sequence"; add a test (pre-migration delivery invoiced under a differing C: no reclass, no refusal; return credits company K). |
| I-L1 | Low | OQ-2, C4, S4d3-4, E | Mixed terminology "recorded per link" / "per-link reclass_required" next to the per-issued-line record (links only reference it). | Say "per issued line (inherited by its links)". |
| I-L2 | Low | D table S4d3-3 | "cumulative attribution" still listed under S4d3-3 although moved to S4d3-2 (H-L3). | Remove from S4d3-3. |
| I-L3 | Low | OQ-2 | Garbled double parenthetical in the pairing-check sentence remains (H-L3 claimed fixed). | Editorial. |
| I-L4 | Low | D table Migration column; OQ-6 | Migration lists omit the per-issued-line record migration (owned in C3 and the S4d3-5 content column) and the K-class rule on inventory versions (S4d3-3 says it is part of S4d3-5's migration). Each still needs its own approval, so no approval is pre-empted. | Add both to the column and to OQ-6. |
| I-L5 | Low | C3 "ONLY LINKS written ... (before the reclass runs, after them in the same transaction)" | Garbled phrase. | Editorial. |

Refusal codes: all reachable (cogs_issue_source_unreadable defensive, stated), each owned by a slice; none permanent once I-M1 is fixed. OQ-1..OQ-7 answerable in one round (OQ-4 as principle, blocked on O-3/S3f as stated). Status remains PROPOSAL: no code, migration, decision row or activation in the diff.

### Verdict
Critical 0, High 0, Medium 1 (I-M1), Low 5. NOT yet confirmed: fix I-M1 (one sentence plus one test line; Lows fixed or recorded), then the document is good enough to merge as a DESIGN PROPOSAL; a delta check of the I-M1 text only is sufficient.

## Author response to the delta confirmation of c9525b33 (2026-12-02; design document revised, docs only)

| # | Response |
|---|---|
| I-M1 | Fixed with the recommended reader rule: a missing issue-line row (every line posted before the migration) is read as `issue_on_company_k` with H = the company K taken from that line's issue journal; no backfill, no production data write; a missing row after the migration is an inconsistency. "NO transition rule" reworded to state this; test added (pre-migration delivery invoiced under a differing C, no reclass, no refusal, return credits company K). |
| I-L1 | Fixed. Wording is per-issued-line for the record and the obligation (per-link remains only for attribution of cost to invoice links). |
| I-L2 | Fixed. Cumulative attribution removed from the S4d3-3 row (it is in S4d3-2). |
| I-L3 | Searched for double parentheses; none remain in the text. |
| I-L4 | Fixed. The D table migration column and OQ-6 list the per-issued-line record and the K-class rule on inventory versions, each with its own approval. |
| I-L5 | Fixed. The garbled phrase in C3 reworded. |

## Final author response (lead), 2026-12-02
Approved as a DESIGN PROPOSAL at 603b870c after eight review rounds (0 Critical/High/Medium open). J-L1 recorded as an S4d3-5 implementation follow-up (not a document defect): the migration records a per-company cutover marker that cannot be backdated (for example the highest issue-line or stock-movement id when it is applied) to tell pre- from post-migration lines; the refusal code for a post-migration missing row is `accounting_effect_inconsistent`; add the 5433 test (delete a post-migration line's row, invoicing and return are refused, the close is blocked). Nothing in the document activates anything; OQ-1..OQ-7 remain open for the owner.
