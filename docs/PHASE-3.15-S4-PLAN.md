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
