# HASM accounting reference playbook — prospective Release 1 research
Date: 2026-12-08. Author: ChatGPT, at the owner's request. Status: EVIDENCE READ / PROPOSED IMPLEMENTATION GUIDANCE; independent accounting and technical review pending. This is a companion lookup index, NOT a new owner decision, SRS amendment, activation authorization, legal opinion, or professional sign-off. The binding policy and existing decisions remain in [ACCOUNTING-STANDARDS-AND-REFERENCES.md](ACCOUNTING-STANDARDS-AND-REFERENCES.md), D-472, DECISIONS.md, and INTEGRATION-STATUS.md. Read only the indexed answer relevant to the task. Where this file conflicts with an approved decision, log the conflict, preserve the current gate and escalate under D-472. Do not equate evidence read with evidence resolved. V-12 and V-13 remain open.

## How to use
1. Search by phase, AR-ID or keyword below before searching the internet. Use the linked standard paragraph as the accounting basis; the journal entries are original illustrative examples, NOT prescribed chart codes. Dr=debit (مدين), Cr=credit (دائن). Examples use generic currency units, tax excluded unless stated, one company, valid open period, ordinary accrual transactions and no financing/hedge unless specified.
2. Separate mandatory treatment for an entity actually subject to the cited framework (STD), implementation suggestion (ENG), configurable company/business policy (POL), legal jurisdiction question (LAW), and protected approval (AUTH). All examples are ENG, not new approved rules. Verify each against existing contract and scope; do not extend Release 1 merely because a standard addresses it.
3. Before coding: confirm current decision IDs, applicability and dates; use source paragraph if it answers the issue. For normal technical choices under existing authorization, independent review suffices. Escalate exactly as the escalation criteria of section 1 of [ACCOUNTING-STANDARDS-AND-REFERENCES.md](ACCOUNTING-STANDARDS-AND-REFERENCES.md) (single source; this playbook does not restate or narrow them). Configurable business-policy (POL) items go to the owner unless an approved decision already covers them. Preserve fail-closed gates. Never automatically edit posted transactions.
4. Add exact expected balance, source linkage, atomicity, authorization, duplicate/retry, concurrency and rollback tests for each implementation, including fresh/upgrade migration and AR/EN UI when applicable. Cite AR-ID in design/review records. No assertion that these tests have been executed.
5. This playbook does not replace professional Syrian validation. For an unseen fact pattern, extend the index after reviewing authoritative text, instead of extrapolating a journal. Do not copy copyrighted IFRS texts into the public repo; links and short original paraphrases only. Check IFRS Foundation licensing before commercial incorporation of its content.

## Source register — retrieved 2026-12-08
International framework: full IFRS for an entity actually applying it; see F-1 in the canonical register. The IFRS Syria jurisdiction profile (2016) is not proof of present applicability to all private Syrian companies. IFRS for SMEs third edition effective for periods beginning 2027-01-01 (early application permitted); do not assume Syrian adoption. Existing S-2 records editions and dates for IAS 2, IAS 8, IAS 21 and IFRS 15; IFRS 15 effective 2018-01-01, revised IAS 2 and IAS 21 effective 2005-01-01, as amended. All links below are issuer-hosted HTML 2026 issued edition, not a claim that every amendment is effective today. Verify relevant transition paragraphs and reporting period before commercial use. IFRS 18 and associated IAS 8/IAS 7 changes apply from 2027-01-01 unless adopted early. IAS 1 full text not accessible in this research; verify the pre-IFRS-18 presentation rules separately.
- S01 IAS 2: https://www.ifrs.org/content/dam/ifrs/publications/html-standards/english/2026/issued/ias2.html — paras 9-11, 23-27, 28-34, 36. Cost, inventory losses, write-downs, and matching. Read targeted text, including paras 9-11, 25 and 34; related details to be confirmed in independent review.
- S02 IFRS 15: https://www.ifrs.org/content/dam/ifrs/publications/html-standards/english/2026/issued/ifrs15.html — paras 9, 18-21, 31, 38, 47, 50-59, 60-65, 73-86, 105-108, B20-B27. Existing S-2 plus targeted review of presentation, financing and returns. 
- S03 IAS 21: https://www.ifrs.org/content/dam/ifrs/publications/html-standards/english/2026/issued/ias21.html — paras 8, 16, 21-23, 25-29, 39-41, 19A (lack of exchangeability; amendments effective from 2025, applicability check). Targeted review of 21-29 and translation.
- S04 IAS 8: https://www.ifrs.org/content/dam/ifrs/publications/html-standards/english/2026/issued/ias8.html — paras 13-14, 19-27, 32-38, 41-49. Existing S-2 plus direct check of 42-43. The 2026 issued edition incorporates IFRS 18 changes; do not apply them prematurely.
- S05 IFRS 9: https://www.ifrs.org/content/dam/ifrs/publications/html-standards/english/2026/issued/ifrs9.html — paras 3.1.1, 3.2.3, 3.3.1, 5.1.1, 5.1.3, 5.4.4, 5.5.8, 5.5.15-17, B5.5.35; initial application 2018-01-01 as amended. Direct review of derecognition and impairment passages; other paragraph pointers require confirmation before implementation. Check 2026 amendments particularly electronic settlement, do not generalize a settlement exception to cheques.
- S06 IAS 7: https://www.ifrs.org/content/dam/ifrs/publications/html-standards/english/2026/issued/ias7.html — paras 6-10, 18, 25-28, 43, 45. Direct review of para 9; remaining pointers to validate. IAS 7 presentation changes linked to IFRS 18 not yet mandatory for 2026 periods.
- S07 IAS 32: https://www.ifrs.org/content/dam/ifrs/publications/html-standards/english/2026/issued/ias32.html — para 42 and AG38B; read enforceability guidance. Offsetting conditions, not automatic netting.
- S08 IFRS 10: https://www.ifrs.org/content/dam/ifrs/publications/html-standards/english/2026/issued/ifrs10.html — paras 5-7, 19, B86; direct review of intragroup elimination. Consolidation effective 2013-01-01 as amended.
- S09 IAS 29: https://www.ifrs.org/content/dam/ifrs/publications/html-standards/english/2026/issued/ias29.html — paras 1-4, 8-9, 11-15, 26-28, 33-37; direct review of monetary/nonmonetary distinction and comparative restatement. Applicability by functional currency and economic conditions, not residence alone.
- S10 IFRS 18: https://www.ifrs.org/content/dam/ifrs/publications/html-standards/english/2026/issued/ifrs18.html — paras 10, 31, 41-44, 47, 69; C1 (directly verified 2027-01-01, early application allowed), other presentation pointers for further review. No automatic claim of full financial-statement compliance.
- S11 IFRIC 22: https://www.ifrs.org/content/dam/ifrs/publications/html-standards/english/2026/issued/ifric22.html — paras 4, 8-9; directly checked scope and transaction date. Effective 2018-01-01; multiple advances each have their own date.
- S12 IFRS 1: https://www.ifrs.org/content/dam/ifrs/publications/html-standards/english/2026/issued/ifrs1.html — opened text; paras 6-11 are prospective review pointers only. First-time IFRS adoption is distinct from ordinary software migration.
- S13 IFRS Syria profile: https://www.ifrs.org/use-around-the-world/use-of-ifrs-standards-by-jurisdiction/view-jurisdiction/syria/ — existing F-1, dated 2016, incomplete for unlisted entities.
- S14 Syrian Commercial Law 33/2007: https://www.wipo.int/wipolex/en/legislation/details/10799 — existing L-1 (Arts 16-19, 22, 37, 115-116), original law effective 2008-04-01; amendment/implementing rules not verified.
- S15 Syrian Income Tax Law 24/2003: https://www.wipo.int/wipolex/en/legislation/details/20751 — existing L-2, Arts 5-7, 13-14; effective 2004-01-01 as originally published, not verified as consolidated/current.
- S16 SANA (state news, NOT statute): https://sana.sy/economy/2515968/ — reports updated implementing instructions for consumption expenditure fee Legislative Decree 11/2015 amended by Law 15/2024, linked to electronic invoicing and June implementation. Primary text, current amendment status, tax rates, base, rounding and mandatory invoice fields NOT verified. Do not use the news to configure tax.
- S17 Civil Code 84/1949 secondary legal reproduction: https://www.bunud.ai/sy/laws/civil-code — Art 403 on making goods available to buyer, delivery can occur without physical possession in certain circumstances. Secondary lead only, not official gazette; R-01 remains open. See IFRS 15.38: legal title/physical possession indicators do not individually settle transfer of control.
- S18 Companies Law 29/2011 secondary legal reproduction: https://www.bunud.ai/sy/laws/commercial-companies-law — Arts 195 (accounts/records/audit standards) and 208 (holding company group statements under approved international standards); secondary lead, current official text and entity-specific applicability remain R-02/R-03. Do not infer universal IFRS obligation.
Additional current Syrian law research requests and source limitations: [ACCOUNTING-EXTERNAL-RESEARCH-REQUESTS.md](ACCOUNTING-EXTERNAL-RESEARCH-REQUESTS.md). No source listed as verified where it was not inspected. No professional approval obtained.

### Access and verification status (added after independent review of PR 635; status vocabulary: PENDING-EVIDENCE, not EVIDENCE-RESOLVED)
- Independent review (record `docs/review-records/PR-635-review.md` on branch `docs/review-pr635`, 2026-12-08): S01-S12 (full text, cited paragraphs present with the attached meaning), S13 was VERIFIED by the reviewer reading the source; for S14 and S15 only the WIPO details pages were verified (entry-into-force dates); the Arabic PDFs were not re-read. S16, S17 and S18 are NOT VERIFIED: `sana.sy` and `www.bunud.ai` were unreachable by the reviewer (one attempt, no response).
- The authoring agent's own access log was not supplied. Requested: authoring agent to attach its access log (URL, date read, what was read). This file makes no statement about how the author accessed any source; "retrieved", "directly checked" and "opened text" above are the author's claims, not independently confirmed except where this block says verified.
- Every claim that rests only on S16-S18 or only on the Syrian law PDFs (S14/S15 Arabic PDFs were not re-read by the reviewer) is PENDING-EVIDENCE, not EVIDENCE-RESOLVED: AR-11 (tax announcement), AR-39 (S16 part), AR-43 and the Civil Code Art 403 and Companies Law Arts 195/208 leads. No professional (V-13) validation exists.

## Quick index
| Phase | Lookup IDs | Key decision areas |
|---|---|---|
| 3.2/3.3/3.7 | AR-01–03 | journal integrity, close, errors |
| 3.8C/D/E | AR-04–09 | tracking, valuation, disposal, backdating, reporting |
| 3.10/3.11/3.13 | AR-10–16 | tax, commercial effects, revenue, partials, financing, margin |
| 3.14 | AR-17–18 | cash/bank vouchers and transfers |
| 3.15 | AR-19–23 | purchasing, GRNI, landed cost, returns, bonuses |
| 3.16 | AR-12–16, AR-24–25 | sales, returns, advances, rebates |
| 3.17 | AR-26–28 | allocation, ageing, impairment, offset |
| 3.18 | AR-29–31 | FX, advances, residuals |
| 3.19/3.20 | AR-32–33 | cheques and bank reconciliation |
| 3.21/3.22 | AR-34–35 | recurring transactions, branches |
| 3.23–3.26 | AR-36–39 | reports, group aggregation, print |
| 3.27 | AR-40–41 | opening balances, migration |
| cross-cutting | AR-42–44 | inflation, local statutory compliance, release controls |

## Indexed answers (original examples; tests are proposals)

### AR-01 — Posted journals, reversal and period gate (3.2/3.7; ENG/LAW)
Basis: S04 paras 41-43 and S14 Arts 16-19 as in L-1; D-455/D-476/P1-6/P1-7. Keep immutable source entries; a correction in an allowed period creates a linked new entry, not an edit. Example: expense 100 posted to wrong account; Dr correct expense 100 / Cr wrong expense 100. Original balanced entry remains. Test original hash unchanged, correction exactly once, correct reversal date, closed-period refusal, no generic edit of inventory journal. Legal retention and electronic-book conditions still R-06; IAS 8 paras 41-43 concern restating prior-period errors in financial statements, not ledger correction entries; they are cited only to distinguish that reporting requirement from a current-period reversal.

### AR-02 — Prior-period error vs change of estimate (3.2/3.27; STD/POL)
Basis: S04 paras 32-38, 41-49. Under applicable IFRS, material prior errors normally require retrospective correction in reporting, subject to impracticability; new information affecting an estimate is prospective. Example: prior-period omitted payable 100; illustrative prior-opening adjustment Dr retained earnings 100 / Cr payable 100 (tax and comparative effects excluded); a current-year estimate change is not automatically a prior error. Test comparative/restated vs original report versions, audit, opening reconciliation. Do not reopen closed periods or make automated adjustments; policy and accountant-approved restatement workflow must be designed first.

### AR-03 — Policy change vs cost mapping change (3.8D/3.13; STD/POL/AUTH)
Basis: S04 paras 13-14, 19-27; S01 para 25; D-464. A valuation formula change differs from a GL account mapping change; IFRS policy change needs justification and appropriate transition. Example mapping-only movement Dr new inventory account 500 / Cr old inventory account 500 leaves stock value unchanged. Test separate policy versions, no silent recosting, historical report reproducibility. No direct change with stock until controlled conversion accepted.

### AR-04 — Cost formula vs lot/serial identity (3.8C; STD/ENG)
Basis: S01 paras 23-27 and D-018/D-256. FIFO or weighted average for interchangeable items; specific identification for appropriate noninterchangeable goods is not in approved HASM formula scope (D-018); IAS 2.23 gap: owner-decided limitation, D-256 CQ-10/CQ-11 (goods whose required treatment cannot be represented are identified as unsupported), not resolved here. Physical batch picked need not equal cost-layer assignment. Example receive 10 @10 then 10 @12; issue 5: FIFO cost 50, remaining 170; moving average cost 55, remaining 165. Test lots sum to warehouse stock; cost ledger independent of tracking, reject negative tracked stock; no automatic change of policy.

### AR-05 — Stocktake shortages, surplus and net attribution (3.8C S4a; STD/ENG/AUTH)
Basis: S01 para 34 (loss expense); D-490, D-491; #633/OQ-8. Quantity example lot A 10→8, lot B 5→6, net -1; named lots carry the net per D-490, no automatic choice. At supported unit cost 10, illustrative aggregate shortage Dr inventory loss 10 / Cr inventory 10. Separate lot reassignment must not create fabricated cost; zero net no GL effect under CT25. Surplus valuation depends on supported costing evidence, no guessed zero value. Test missing attribution, opposite offsets, closed period, no stock/cost divergence. Tracked net posting remains refused until OQ-8 authorization; this document does not approve the protected guard.

### AR-06 — Expiry, damage and loss (3.8C/D; STD/POL)
Basis: S01 paras 9, 28-34; D-256. A stock status flag alone is not a journal. When loss/deterioration meets valuation criteria use supported write-down or disposal event, not both for same value. Example goods carrying 100, recoverable sale value net of costs 40: Dr inventory write-down 60 / Cr inventory or allowance 60. Later disposal of remaining 40 Dr loss 40 / Cr inventory 40 (if worthless), total loss 100. Test no duplicate loss, expired dispatch refusal, exact reconciliation. Tax deductibility and disposal evidence R-05.

### AR-07 — NRV and reversal ceiling (3.8D/E; STD/ENG)
Basis: S01 paras 9, 28-34. Compare cost to estimated realizable amount after completion/selling costs; do not use general market price as book value. Example cost 100, NRV 70, write-down 30; NRV later 90, reversal 20 (reduction of expense), book 90, never above original cost. D-255 initially permits write-down only; reversal is evidence for eventual policy, not authorization. Test lower-of-cost/NRV, reversal cap, no negative values, historical date. Escalate scope if needed for applicable IFRS compliance.

### AR-08 — Backdated stock replay (3.8D; ENG/STD/AUTH)
Basis: S01 paras 25, 34, S04 paras 41-43 (prior-period error restatement in financial statements, not a ledger mechanism); D-248–255. A late receipt can change subsequent cost; compute preview and explicit compensating effects with approved immutable lineage, never rewrite posted journals. Example original issue 60, validated corrected issue cost 65: illustrative Dr COGS 5 / Cr inventory 5. Test chained transfers, replay idempotency, exact inventory/GL reconciliation, closed-period refusal and authorization signer. No activation before replay gates.

### AR-09 — Inventory and cost-of-sales reporting (3.8E; STD/ENG)
Basis: S01 paras 34, 36; canonical OR-21. Example beginning inventory 100 + receipts 80 − COGS 60 − loss 10 = ending 110. Report official cost separately from selling/replacement indicators, do not feed informational prices back to valuation. Test as-of date, reversal, authorized warehouses before totals, value agrees to control account. OR-21 display policy stays open.

### AR-10 — Recoverable vs nonrecoverable purchase tax (3.10/3.15; STD/LAW)
Basis: S01 para 11; S02 para 47 for amounts collected for third parties. Illustrative purchase 100 + tax 10: if legally recoverable Dr inventory 100, Dr tax recoverable 10, Cr payable 110; if irrecoverable acquisition tax Dr inventory 110 / Cr payable 110. Test separate categories, tax included/excluded, effective date and ledger match. Tax eligibility, rates, base and point of supply are LAW, not IFRS assumptions; R-04/R-05 open.

### AR-11 — Taxed sales, exemptions and rounding (3.10/3.13; LAW/ENG)
Basis: S02 para 47; S16 is only an announcement (PENDING-EVIDENCE, not verified). Hypothetical tax collected for authority: price 100 + tax 10 → Dr AR 110 / Cr revenue 100 / Cr tax payable 10. Inclusive 110 yields net 100 only under assumed 10% rule; no Syrian rate implied. Preserve dated tax snapshot, distinguish exempt/zero/not subject, refuse missing rule. No fixed line/invoice rounding rule derived from IFRS; test explicit configured rule and exact totals. D-472 P1-9/P1-10, OR-10/19; S4d-7 remains gated.

### AR-12 — Revenue recognition and contract state (3.13/3.16; STD/POL)
Basis: S02 paras 9,31,38,105-108; S01 para 34; canonical OR-1. Recognize revenue when control/performance obligation is satisfied, not merely when an invoice is printed. Example ordinary delivered sale 100, cost 60: Dr AR 100 / Cr sales 100; Dr COGS 60 / Cr inventory 60. If payment right still conditional, use contract asset rather than unconditional AR. Test one revenue and one cost effect, direct vs separate modes, contract dates. OR-1 reconciliation still owner-confirmation; closed period not bypassed.

### AR-13 — Delivery before invoice (3.13/3.16; STD/ENG)
Basis: S02 paras 31,38,105-108; S01 para 34. Example control passes at delivery with conditional right 100: Dr unbilled receivable 100 (D-350 wording; the standard's term is contract asset; this playbook does not rename approved accounts or change D-350) / Cr sales 100, cost 60 recognized; upon unconditional billing Dr AR 100 / Cr unbilled receivable 100, not new sales. If already unconditional at delivery, AR may be appropriate earlier. Test cross-period and duplicated invoice, partial settlement, no double COGS. Use approved D-322/D-350 paths; do not independently settle OR-1 or choose a tax date.

### AR-14 — Partial deliveries and invoice reconciliation (3.13; ENG/POL/LAW)
Basis: S02 paras 73-74 (allocation objective, NOT decimal-rounding prescription), D-204/D-350/D-351/D-472 and OR-2. Example net 100 in thirds via cumulative differences 33.33,33.34,33.33; total 100. Gross and discount independent rounding can still yield negative interim net; do not silently fix. Test all partitions, currency minor units, simultaneous approvals, final residual, exact sum and pending recovery V-12. Preserve existing fail-closed treatment.

### AR-15 — Discount, rebate and contract modification (3.11/3.13/3.16; STD/POL)
Basis: S02 paras 18-21, 47, 50-59, 73-86 (paragraph pointers for review). A genuine discount reduces consideration; complex rebates/variable consideration require estimate and constraint. Example list 120, agreed discount 20, ordinary unconditional sale net 100 Dr AR 100 / Cr sales 100. Test sealed price/discount snapshot and credit-note linkage; no recomputation of posted documents. If retrospective rebate or modification has no approved design, refuse or use reviewed adjustment process.

### AR-16 — Significant financing and gross margin (3.13 S5b/3.16; STD/POL)
Basis: S02 paras 60-65, S01 para 34. Example cash price 100, cost 70, margin 30/100=30%; financing income not sales margin. Extended terms may need separation of financing; paragraph 63 practical expedient has conditions (review before use). No automatic financing feature outside scope. Margin floor and approval routing are business choices OR-12/13; test denominator zero, historical cost snapshot, override audit.

### AR-17 — Receipt/payment vouchers (3.14; ENG/STD)
Basis: S05 recognition/derecognition principles, S02 para 105-108. Example customer pays existing AR 100: Dr cash 100 / Cr AR 100; supplier paid 70: Dr AP 70 / Cr cash 70. Payment before delivery is not automatically revenue/expense (AR-25). Test correct account, branch, authorized posting, same voucher retry and reversal. D-214 activation still closed until approved.

### AR-18 — Cash/bank transfers (3.14; ENG/STD)
Basis: S06 para 9. Example transfer cash to bank 100: Dr bank 100 / Cr cash 100; fee 2 separately Dr bank fees 2 / Cr bank 2. Between qualifying cash equivalents, principal is not external cash flow. Test two legs atomic, no duplicated transfer, reconciliation and fee separate; foreign-currency cross-rate settlement blocked until 3.18.

### AR-19 — Purchase order vs goods receipt (3.15; STD/ENG)
Basis: S01 paras 10-11, S05 recognition principles; approved 3.15 D-313. Ordinary unperformed PO alone does not create inventory/payable. Receipt when buyer obtains asset/control and owes consideration: Dr inventory 100 / Cr GRNI 100 (received not invoiced clearing). No stock or journal merely from skeleton approval. Test received quantity, valuation evidence, one physical event and period, no posting before Block B gate.

### AR-20 — Supplier invoice and GRNI settlement (3.15; ENG/STD)
Basis: S01 paras 10-11, S05 para 3.3.1; D-313. Example receipt already accrued 100, matching invoice 100: Dr GRNI 100 / Cr AP 100; no duplicate inventory. Direct invoice with simultaneous supported receipt: Dr inventory 100 / Cr AP 100. Invoice difference 5 not automatically expensed or capitalized; follow approved variance/valuation policy (unsupported differences refused). Test partial receipt/invoice, overbilling, exact GRNI zero at matched total, idempotency.

### AR-21 — Landed cost and late charges (3.15/3.8D; STD/ENG)
Basis: S01 paras 10-11, 15-18 (scope details to review); D-258. Purchase 100, attributable freight 20, eligible duty 10 → inventory cost 130; selling costs not acquisition cost. If cost arrives after sale, a reviewed allocation must consider remaining stock and sold portion; no automatic current-inventory-only uplift. Test allocation total, zero basis, sold/returned quantities, currency and tax recoverability. Late capitalization stays closed pending approved replay design.

### AR-22 — Purchase returns and credit notes (3.15; ENG/STD)
Basis: S01 paras 10-11,34; S05 liability derecognition, D-313. Example return 2 units with carrying value and supplier credit both 20: Dr AP 20 / Cr inventory 20. If supplier credit not yet unconditional, separate return clearing may be appropriate only under approved contract. Price/cost difference and taxes require a reviewed rule, no arbitrary write-off. Test original linkage, quantity cap, duplicate and closed-period refusal.

### AR-23 — Free/bonus goods and supplier rebates (3.15; STD/POL/LAW)
Basis: S01 paras 10-11; canonical P1-5/OR-18. Same acquisition 100 units at 10 plus 10 identical bonus units: total 1000/110=9.090909...; Dr inventory 1000 / Cr AP 1000; no invented revenue. Separate gift/donation without purchase is NOT settled by this example or IAS 2 purchase-cost rule; refuse unsupported zero-value receipt. Test distinguish true zero from missing amount, exact total and tax evidence.

### AR-24 — Sales returns (3.16; STD/ENG)
Basis: S02 B20-B27; S01 para 34. Ordinary actual return at original sale 100 and recoverable carrying amount 60: Dr sales returns 100 / Cr AR or refund payable 100; Dr inventory 60 / Cr COGS 60 if goods recoverable at 60. For contracts with return rights, IFRS 15 requires consideration of expected refunds and a recovery asset (not merely cash refund at return); prospective design needed if applicable. Test damaged return, excess quantity, original link, tax correction and no duplicate. Do not book expected-return model outside approved scope without review.

### AR-25 — Customer/supplier advances (3.16/3.17; STD/ENG)
Basis: S02 paras 105-108, S11 paras 4,8-9. Customer pays 30 before performance: Dr cash 30 / Cr contract liability 30; delivered sale 100: Dr contract liability 30, Dr AR 70 / Cr revenue 100. Supplier advance 30: Dr supplier advance 30 / Cr cash 30; apply against invoice under approved allocation. Test unused, refunded and partially used advances; same-company/party scope; foreign-currency distinction AR-31. A refundable cash deposit may be monetary; do not automatically classify every advance alike.

### AR-26 — AR/AP allocation and ageing (3.17; ENG/STD)
Basis: S05 paras 3.2.3,3.3.1 (S07 para 42 is presentation offsetting only). Example two invoices 100+80, receipt 60 allocated 40+20 → residual 60+60=120; a link between already recorded payment and invoice creates no duplicate cash journal. Age by contractual due date and report as of date. Test one-cent residual, concurrent allocations, unallocation history, negative/over allocation refused; aggregate subledger equals control account.

### AR-27 — Impairment and write-off (3.17/3.23; STD/POL)
Basis: S05 paras 5.5.8,5.5.15-17, B5.5.35 and 5.4.4 (review write-off paragraph). Eligible ordinary trade receivables without significant financing use lifetime ECL under full IFRS. Example AR 1000, approved expected loss 50: Dr impairment expense 50 / Cr loss allowance 50, gross AR 1000, net 950. Ageing alone not a complete ECL model. No automatic tax deduction, arbitrary loss rates or unapproved write-offs. Test gross/net, reversal, approved estimate data, reconciliation; if outside R1, log compliance gap rather than add scope.

### AR-28 — Customer and supplier offset (3.17; STD/LAW)
Basis: S07 para 42 and AG38B govern presentation offsetting only; a booked contra settlement is derecognition under S05 paras 3.2.3/3.3.1 after a legally effective set-off. Legal enforceability and intention for net or simultaneous settlement. Same party owes 100 and is owed 70: present separately absent conditions; lawful authorized offset example Dr AP 70 / Cr AR 70, remaining AR 30. Test distinct company, party and currencies; no hidden netting. Syrian legal enforceability and offset documentation require review.

### AR-29 — FX initial recognition and settlement (3.18; STD/ENG)
Basis: S03 paras 21,23,28-29. USD100 receivable initially rate 10 local/USD → 1000. Settlement rate 12 → Dr cash 1200 / Cr AR 1000 / Cr FX gain 200. Payable direction opposite. Test partial payments, historical and settlement rates, same-rate zero, rounding with exact residual; no change to sealed original rate.

### AR-30 — Period-end FX remeasurement (3.18; STD/ENG)
Basis: S03 paras 23,25-29, 19A. USD100 AR at 10 then closing rate 11 → Dr AR 100 / Cr FX gain 100; subsequent receipt at 12 → additional gain 100, total 200. Monetary vs historical-cost nonmonetary distinct; inventory not generally retranslated at closing rate solely because purchased in FX. Test snapshot, reversals or delta next close, no duplicate gain, controlled source and lack-of-exchangeability case. D-459 interim guard remains; OR-20 unresolved rounding case distinct from IAS 21 target.

### AR-31 — FX advances and presentation currency (3.18/3.24; STD)
Basis: S11 paras 4,8-9, S03 paras 39-41. Nonmonetary advance for goods USD30 paid at 10 carries 300; remaining USD70 recognized at 12 =840, total 1140 (illustrative no other factors). Multiple advance dates separately. Refundable monetary deposits require other treatment. Presentation currency translation distinct from transaction FX; no arbitrary rate. Test each advance, monetary deposit, consolidated translation and source precision.

### AR-32 — Cheques (3.19; ENG/LAW)
Basis: S05 3.2.3/3.3.1 and S06 definitions (further paragraph review), approved OD-13. IFRS does not prescribe a universal cheque lifecycle or say receipt equals settled cash. Example where legal terms support reclassification only: receive cheque Dr cheques receivable 100 / Cr trade AR 100; collection Dr bank 100 / Cr cheques receivable 100; dishonour before collection reverse reclassification Dr AR 100 / Cr cheques receivable 100. If contractual right not extinguished, keep appropriate original recognition and track status without duplicate assets. Outgoing cheque liability not derecognized until conditions met. Test repeated bank notification, dishonour, partial/dated cheque, company scope. Syrian Commercial Law cheque provisions, enforceability and banking practice must be verified before final policy.

### AR-33 — Bank reconciliation (3.20; ENG)
Basis: S06 cash definition and S05 recognition/derecognition. Example ledger 1000, statement 980 due to unrecorded fee 20: Dr bank fee 20 / Cr bank 20, now 980. A deposit in transit or outstanding cheque with recognized posting is a timing difference, not another journal. Test duplicate imports, one-to-many matching, approved adjustment, unmatch history, as-of reconciliation, no guessed fees.

### AR-34 — Recurring documents (3.21; ENG/POL)
Basis: S02 recognition principles and S04 consistency; a scheduler is not evidence that an obligation occurred. Example authorized monthly service expense accrued 100 Dr expense 100 / Cr payable 100 when incurred, not on schedule setup. Defaults draft; posting needs actual conditions and existing permissions. Test clock/timezone, retry, missed schedule, closed period, duplicate cycle and no direct bank transfer.

### AR-35 — Inter-branch movements (3.22; ENG/STD)
Basis: S01 cost principles; distinguish branches of same entity from separate companies. Example move inventory carrying 100 from A to B: branch-level inventory/clearing pairs balance and entity total remains 100, no external sales/profit. For cash movement analogous paired clearing. Test clearing nets to zero, both branch permissions, no duplicate effect, entity total unchanged. Separate legal entities require intercompany accounting and AR-38.

### AR-36 — Statements and classification (3.23/3.25; STD/ENG)
Basis: S10 paras 10,31,41-44,47,69, C1 (2027 effective); S06. Trial balance not equivalent to full statutory statements. Example sales 100, COGS 60, expenses 10 gives simple profit 30 (tax excluded); assets/liabilities/equity reconcile, comparative period labels accurate. Test journal-to-report mapping, approved sign conventions, comparatives, filters, no arbitrary netting. IAS 1 pre-2027 and IFRS 18 new categories/subtotals require period-specific mapping, not automatic claim of compliance.

### AR-37 — Cash flow statements (3.23; STD/ENG)
Basis: S06 paras 6-10,18,25-28,43,45. Example receipts 100, operating supplier payments 60, equipment purchase 20 → operating net 40, investing -20, total change +20. Transfer cash to bank omitted if both qualify; noncash acquisition not cash flow. Test opening/closing cash reconciliation, direct/indirect classification per approved scope, FX bridge, no double-counted internal transfer.

### AR-38 — Multi-company aggregation vs consolidation (3.24; STD/POL)
Basis: S08 paras 5-7,19,B86; S03 paras 39-41. Simple aggregation does NOT equal IFRS consolidation. Example parent sells subsidiary goods 100 carrying 60, still held: consolidation removes intra-group revenue/cost and unrealized profit 40 from inventory; AR/AP reciprocal 100 eliminated. Original entity books unchanged. Test control scope, currency translation, eliminations, ownership/noncontrolling interests if in scope, no cross-company leakage. Do not expand 3.24 aggregation into statutory consolidation without owner scope decision.

### AR-39 — Report/print designer and invoice evidence (3.25/3.26; ENG/LAW)
Basis: S14 Arts 16-19,37,115 as recorded in L-1; S15 and S16 (S16 PENDING-EVIDENCE); R-04/R-06. Templates display sealed document data, not recomputed prices/taxes. Example posted total 110 must equal exported/printed 110 in AR/EN; print variants cannot alter source amount. Test required fields per applicable dated legal rule, audit copies, print/export parity, no customer leakage. No claim e-invoice compliance before official instructions verified.

### AR-40 — Ordinary opening balances / legacy migration (3.27; ENG/POL)
Basis: S04 para 42 only for prior errors, not ordinary migration; approved P1-15/OR-22. Example opening Dr cash 100, Dr AR 200, Dr inventory 300 / Cr AP 150, Cr equity 450; both sides 600. Detailed AR/AP/open quantities and costing layers reconcile to opening GL; preserve evidence of prior books and cutoff, no fabricated transactions or plug equity. Test dry-run, duplicate batch, balanced totals, lot/serial and currency parity, approval, rollback in isolated environment. R5-OD3..OD5 remain owner decisions.

### AR-41 — First adoption versus migrating software (3.27; STD/POL)
Basis: S12 IFRS 1 paras 6-11 (review pointers only), S04 paras 41-43. Conversion of reporting framework needs separately reviewed transition and applicable exemptions; moving from another ERP does not itself constitute first IFRS adoption. Example report bridge old closing balance 100 → supported adjustment +10 → opening 110; adjustment account depends on actual standard and tax, not a default plug. Test reconciliation, provenance and authorized adjustment. No IFRS conversion claimed.

### AR-42 — Hyperinflation and reporting (cross-cutting; STD/LAW/POL)
Basis: S09 paras 8-9,11-15,33-37; S03. When applicable, financial statements use reporting-date measuring units; monetary amounts are treated differently from historical nonmonetary assets. Illustration historical inventory 100 × verified index ratio 1.5 =150 before relevant valuation limit; cash 100 not simply multiplied by index. Full monetary gain/loss and financial statement restatement needed; not general daily transaction FX. Syria status for a particular reporting period, indices and legal reporting not determined here. If outside R1, log applicability/compliance gap; no silent activation.

### AR-43 — Syrian statutory compliance and source gaps (LAW)
Basis: S13-S18 (S16-S18 PENDING-EVIDENCE, NOT VERIFIED by independent review). Civil Code Art 403 and Companies Law Arts 195/208 are promising secondary leads, NOT conclusive current legal authority; state news confirms updates to consumption expenditure fee instructions but no validated calculation. Preserve date, entity type, document details, tax schema version and retention/export capability; actual legal profile needs qualified Syrian review. See R-01–R-09. No Syrian tax rates or VAT existence claim, no rounding rule inferred. Test dated jurisdiction configuration, refusal if absent, never hard-code assumed rates.

### AR-44 — Release acceptance and protected decisions (AUTH/ENG)
Basis: D-472, CLAUDE.md, VERIFICATION-BACKLOG V-10–13. Distinguish references from owner permission, review records, and technical proof. Research cannot authorize guard replacements, security presets, posting gates, migration allowlists or CI changes. Existing decision conflicts OR-1, OR-7/9/10/12/13/14/15/16, OR-20–23 and new OQ-8 remain tracked in canonical documents, not silently closed. Test data and examples above are not executed. Qualified Syrian accounting review, local-law validation, exact-head CI and independent review remain release gates.

## Remaining research and review queue
- R-01–R-06: locate official consolidated Syrian Civil Code, Companies Law, audit profession law/Resolution 3943, consumption expenditure fee law and current executive instructions, tax accounting decisions, and electronic-books instructions. S16–S18 are leads only. Obtain cheque chapter and legal settlement/dishonour rules for AR-32; no unsupported legal conclusion.
- R-07: official Arabic terminology; R-08 independent gifts; R-09 qualified professional validation. Do not copy proprietary ERP documentation. Use official Arabic professional sources when accessible.
- Verify remaining paragraph pointers and effective amendments for each phase before its first production implementation (particularly IFRS 9 settlement/impairment, IFRS 15 returns/variable consideration, IFRS 1, IAS 1 vs IFRS 18, IAS 29 applicability). Obtain actual law for tax and specific entities.
- Review of the full diff for consistency with D-472, the SRS and approved decisions, and the canonical index link, are handled in the documentation PR process; see the access and verification status block above. Do not mark any phase accepted because this file exists.
- Maintain as an indexed incremental knowledge base: when a reviewer confirms a paragraph and implementation contract, record its disposition once in the canonical register; later agents read only the entry, avoid repeat internet searches unless a new fact pattern, version or jurisdiction makes it necessary.

## Self-review (author only)
Checked illustrative arithmetic: AR-04 FIFO 50/170 and average 55/165; AR-05 net -1; AR-07 write-down/reversal cap; AR-09 110; AR-14 cumulative total 100; AR-16 30%; AR-23 1000/110; AR-26 120; AR-29/30 FX total 200; AR-31 1140; AR-33 980; AR-37 +20; AR-40 600/600. No code, tests, protected files, schemas or policy decisions modified. This is a first broad pass, not an exhaustive treatment of every future transaction, nor a legal opinion. Independent review and exact-head CI pending.
