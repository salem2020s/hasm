# Phase 3.15 slice S4: purchase-aware stock journal builder (DORMANT) - plan

Status: plan and implementation in the same Draft PR. **No migration, no route, no UI, no caller.** Critical merged code (stock posting) is touched: needs the independent accounting and security reviews before merge. Nothing is enabled.

## 1. Sources
`docs/PHASE-3.15.md` section 5 row S4 and section 6; `docs/PHASE-3.15-S4A-PLAN.md` sections 6 and 9 (binding acceptance item L-4); D-313 Q-P1 A; D-202, D-205, D-258 LQ-9/LQ-10; AR-19, AR-22. Prerequisites verified on `origin/main`: S4a (mapping, company 0066) merged, the 3.13 physical and accounting tracks merged, `StockPostingService.PostInWorkAsync` with the dormant `IssueCounterOverride` precedent (S4d3-5b).

## 2. Scope
In: an internal, dormant request `PurchaseCounterRequest` accepted by `PostInWorkAsync` (like `IssueCounterOverride`; null = every posting is byte-for-byte what it was). With it:
* a RECEIPT journal credits the GRNI account of the effective purchase mapping version instead of the generic receipt counter account (Dr inventory per item group, Cr GRNI);
* an ISSUE (purchase return) journal debits the return clearing account of the version instead of the generic issue counter (Dr return clearing, Cr inventory); absent account: `purchase_return_clearing_not_configured`;
* the effective version is read INSIDE the posting transaction; none: `purchase_mapping_not_configured`;
* L-4 (binding): the account is locked (FOR SHARE) and re-judged with `PurchaseAccountingRule.FnAccount` at posting time; a non-null verdict: `purchase_mapping_account_invalid`;
* an optional pinned version id: a different effective version: `purchase_mapping_version_changed`;
* the version number is recorded in the posting audit detail (identifiers only);
* atomic with the cost entry (same transaction and savepoint as the stock posting).

Fail closed (refused before anything is written, `purchase_posting_variant_unsupported`): negative-stock exception issues, receipts that settle open obligations, an issue-counter override or an epoch scope combined with the request, transfers (tracked items are already refused by the engine). Generic receipts, issues, transfers and every existing caller are unchanged.

Out: consumers (S5 to S8), tax, charges, HTTP, UI, permissions, the receipt valuation record.

## 3. Tests
Unit (no database): the pure account choice (receipt to GRNI, issue to return clearing, absent return clearing refused). PostgreSQL (isolated 5433 only, NEW class `PurchaseJournalBuilderTests`): see the PR; the registry line in `.github/workflows/backend.yml` is protected and NOT edited here (the lead requests authorization).

## 4. Review follow-ups (independent review of PR 730, `docs/review-records/PR-730-review.md`)
* **L-2 (reading of the binding S4a item L-4):** "re-judge every account of the effective version" is read as "re-judge the account the posting books" (GRNI for a receipt, return clearing for an issue). The other accounts of the version are not booked by S4 and are judged by their own consumer (S6/S7 input tax, S10 charge clearing) at their posting time; S5 to S8 inherit the same item.
* **L-3 (coupling):** a purchase posting still requires and validates the generic receipt or issue counter account of the inventory accounting version (it is not booked). A company without a usable generic counter cannot post a purchase receipt or return: fail closed, accepted for now, to be decoupled before S5 if the owner or review wants it.
* **L-4 (replay contract for S5 to S8):** a replay returns the existing posting whatever request it was made with; S5 to S8 must verify that the existing posting is theirs (journal on the GRNI or return clearing account) before relying on `Replayed`.
* **L-5:** the lock-in-advance note is in the `PostInWorkAsync` documentation.
* **M-1, L-1:** tests added for the settling-receipt and the epoch-scope refusals (mutation-checked).
