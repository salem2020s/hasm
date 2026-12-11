# Phase 3.17 R3: questions Q-R3-1..8, owner decisions and accounting support

Scope: the eight open questions of `docs/PHASE-3.17.md`, section "R3 allocation records" (branch `origin/feature/3.17-r3-local`), and `docs/PHASE-3.17-R3-MIGRATION-AUTHORIZATION-PACKAGE.md` sections 4-5 there. The owner DECIDED Q-R3-1..8 on 2026-12-11 (recorded once in `docs/OWNER-DECISIONS-FINAL-2026-12-10.md`, block "3.17 R3"); this file does not re-ask them. It gives the accounting support for Q-R3-5 and Q-R3-2 and the document-type classification list. Changes no code, schema, workflow or approved decision.

## Decisions (owner 2026-12-11, summary; numbering as in `docs/PHASE-3.17.md`)

| Q | Decision | Rework on `feature/3.17-r3-local` |
|---|---|---|
| Q-R3-1 | Undated documents shown in a separate category; manual allocation allowed; excluded from automatic suggestions; a due date is never invented | Suggester already skips (`no_due_date`); add the separate category to the read model/report |
| Q-R3-2 | Partial un-allocation approved as an append-only correction/replacement preserving history and exact balances; no duplicated effect | New row kind or replacement pair (un-allocate part + keep remainder), approved like Q-R3-3 |
| Q-R3-3 | Independent maker-checker for cancellation/un-allocation, mandatory reason and audit | Kind 3 today is single-user: becomes request + approval by a different user |
| Q-R3-4 | Pending requests reserve nothing; only approved active allocations consume capacity; atomic validation in the database | As built |
| Q-R3-5 | Classification derived from the contractual rights/obligations of each document type (D-472, AR-26, AR-28, IFRS 9, IAS 32), never from names or signs; unsupported types refused | As built (`IAllocatableDocumentTypes`, fail closed); list below |
| Q-R3-6/7 | Numbering, audit codes and lock order autonomous under D-048, with independent concurrency/deadlock validation | Lead allocates at merge; lock order voucher row then documents in id order (the brief's "D-351" is the gross-representability decision, a mis-citation) |
| Q-R3-8 | All migration-count, provisioning and regression tests updated at assembly without weakening | At assembly |

Still NOT authorized: migration 0070 (exact-SQL authorization, row S4), the `backend.yml` `--check` step (protected CI change), D-214.

## Sources read (2026-12-11, www.ifrs.org, 2026 issued HTML, HTTP 200)
IFRS 9 `.../2026/issued/ifrs9.html`: 3.2.3 (derecognise a financial asset when, and only when, (a) the contractual rights to its cash flows expire or (b) it is transferred and the transfer qualifies); 3.3.1 (remove a financial liability when extinguished: discharged, cancelled or expired). IAS 32 `.../ias32.html` 42 (offset a financial asset and a financial liability only with a currently legally enforceable right of set-off AND intent to settle net or simultaneously). IFRS 18 `.../ifrs18.html` 44 (no offsetting of assets and liabilities unless required or permitted, e.g. IAS 32.42); `ias1.html` 404 (IAS 1 replaced by IFRS 18). IAS 21: not re-read; section 2a P10 of the owner package (21.21-23, 28-29) applies. Playbook AR-26, AR-28 are ENG/STD proposals, not authority. Not read: any Syrian Civil Code text (set-off, imputation of payments).

## Q-R3-5: document types and their classification

Principle: a document is allocatable as a TARGET only when an approved decision fixes that it carries the party's contractual right to receive (financial asset, IFRS 9 3.2.3) or obligation to pay (financial liability, IFRS 9 3.3.1); its direction comes from that right or obligation, not from its name or the sign of an amount. A receivable is never settled by a payable of the same party: that is offsetting (IAS 32.42, IFRS 18.44; AR-28) and needs a legally enforceable right of set-off, which is Syrian law not read: REFUSED.

| Document type | Classification in approved docs | Basis | Registrable? |
|---|---|---|---|
| Sales invoice (3.16) | Receivable (asset), direction 1, on the event that recognises the receivable under the company's approved per-type policy | D-202 (receivable a distinct event), D-322 S4-1 (receivable recognition per document type, versioned, approved), D-537 Q-2 (unconditional right = receivable, IFRS 15.105-108 per section 2a); IFRS 9 3.2.3 | YES when the type is registered (3.16 S1, unbuilt) AND its recognition policy is approved for the company; until then refused |
| Supplier invoice (3.15 S6) | Payable (liability), direction 2 | ROADMAP 3.15 deliverable "supplier invoices"; D-201 (payable/payment accounting contract); IFRS 9 3.3.1 | YES when the type is registered (S6, unbuilt; S5 migration not authorized); until then refused |
| Cash receipt / payment voucher (3.14) | SOURCE only: receipt for direction 1, payment for direction 2, approved and not voided, party required | D-156, D-211 (Q3: explicit counteraccount, no automatic receivable/payable/advance posting) | As built |
| Purchase return (`purchase_return`) | Not classified: whether it reduces the payable (debit note) or creates a refund receivable is not decided | 3.15 Q-P11 open; R5 (credit/debit notes) gated by Q-R4 | NO: refused |
| Sales return, customer credit note, supplier debit note | Not classified; types do not exist | R5 unbuilt, Q-R4 | NO: refused (schema supports a document source, unused) |
| Sales/purchase order, goods receipt (`purchase_inbound`), delivery (`sales_outbound`) | No receivable or payable: orders have no ledger effect (D-200); a receipt is GRNI, not a payable; an unbilled delivery right is a recognition item (D-537), not a document open item | D-200, D-201, D-537 | NO: refused |
| Advance / unallocated credit | Open credit item only; classification (contract liability, supplier advance, deposit) open | original Q-R3 (B3), D-211 Q3 | Not a target; B3 |
| Any receivable against any payable (same party) | Offsetting | IAS 32.42, IFRS 18.44, AR-28; Q-R9/Q-R10 out of scope (D-530) | NO: refused; Syrian set-off = PENDING-EVIDENCE |

## Q-R3-2: accounting effect of (partial) un-allocation
An allocation, an un-allocation and a partial replacement create NO journal and no cash entry (R3 writes no journal; a test pins it; AR-26: linking an already recorded payment to an invoice creates no duplicate cash journal). The receipt is recorded once against its explicit counteraccount (D-211 Q3; posting closed, D-214); the allocation only identifies which open item it settled, so only the open-item and ageing detail change, never the control balance.
Example (AR-26 figures): invoices A 100, B 80; receipt 60 recorded once Dr cash 60 / Cr receivable 60, control 120. Allocate A 40, B 20: no journal; open A 60, B 60; 60 + 60 = 120. Partial un-allocation of 15 of the B allocation (append-only: B allocation 20 marked replaced, new active B 5, reason, two users): no journal; open A 60, B 75, receipt unallocated 15; 60 + 75 - 15 = 120 = control. History keeps 20 then 5; active total of the voucher 45 never above 60.
FX: same currency only; a different rate of the same currency is allowed and never compared or copied (D-472, P10); no base amount is stored, so a (partial) un-allocation produces no exchange difference; realized differences come only from 3.18 under its approved rules; cross-currency refused as not supported.

## Regression tests (before merge)
`Allocation_CreatesNoJournal_ControlBalanceUnchanged` (exists); `PartialUnallocation_AppendOnly_HistoryKept_ExactBalances_NoJournal` (example above); `Unallocation_RequiresReasonAndDifferentApprover`; `Allocation_ConcurrentApprovals_NoOverAllocation_NoDeadlock`; `Suggestion_UndatedExcluded_ListedSeparately_ManualAllowed`; `Allocation_UnclassifiedType_Refused`; `Allocation_ReceivableAgainstPayable_Refused`; `Allocation_ClassificationIgnoresNameAndSign`; `Allocation_SameCurrencyDifferentRate_Allowed_RateNeverCopied`; `Allocation_DifferentCurrency_RefusedNotSupported`.

## PENDING-EVIDENCE (fail closed)
Syrian legal right of set-off and debtor's imputation of payments (Civil Code not read): cross-direction allocation refused. IFRS applicability to unlisted entities: R-01/V-13. IFRS 9 expected credit loss and write-off (5.4.4, 5.5): out of scope, gap retained (D-530).
