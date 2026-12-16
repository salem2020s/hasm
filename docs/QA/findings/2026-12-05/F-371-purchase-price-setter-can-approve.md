# F-371 — The user who sets a purchase order's prices can approve it (price edits do not count as "last editor")

- **Finding ID:** F-371
- **Title:** Purchase price/header edits are not recorded as the commercial document's last edit, so the price setter passes the approver-independence check
- **Severity:** Medium
- **Classification:** Confirmed defect
- **Area:** Commercial document lifecycle / approvals / separation of duties (purchasing, live in production: `purchase_order` is registered)
- **Source commit:** 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0

## Affected components
- `src/backend/Hasm.Infrastructure/Purchasing/PurchaseDocumentService.cs:211-282` (`SetPricesAsync`), `:153-202` (`SaveHeaderAsync`)
- `src/backend/Hasm.Infrastructure/Commercial/CommercialDocumentService.cs:567` (independence check), `:573-574` (approval re-quotes from the sealed prices)
- `src/backend/Hasm.Infrastructure/Purchasing/PurchaseSealedPrices.cs:21-47` (the approved value IS the sealed price)
- `src/backend/Hasm.Infrastructure/Purchasing/PurchaseModel.cs:59-60` (`PurchaseGate.RequiredCode`: approving a purchase document needs `PurchasingUpdate`)
- `src/backend/Hasm.Api/Company/CommercialEndpoints.cs:19` (production registers `purchase_order`)
- DB guard `CompanyDatabase/Migrations/0029_company_commercial_approval.sql:99-102` (compares approver with created_by / last_edited_by / submitted_by only)

## Evidence
`SetPricesAsync` writes the prices and stamps only the purchase header and the price rows; the commercial row (`CDA.LastEditedBy`, `CD.Revision`) is untouched (`PurchaseDocumentService.cs:257`, `:267`):
```csharp
$"UPDATE {PH.Table} SET {PH.Revision} = {PH.Revision} + 1, {PH.UpdatedBy} = @by, {PH.UpdatedAtUtc} = @now WHERE ..."
... INSERT INTO {PL.Table} (..., {PL.SealedBy}, {PL.SealedAtUtc}) VALUES (..., @by, @now)
```
Approval independence (`CommercialDocumentService.cs:567`):
```csharp
if (actor == cur.SubmittedBy || actor == cur.CreatedBy || actor == cur.LastEditedBy) throw new Abort(ConfigStatus.Conflict, "approver_not_independent");
```
The approved amounts come from those sealed prices (`QuoteDocumentAsync` -> `PurchaseSealedPrices.ReadAsync`, `CommercialDocumentService.cs:463`). And every purchase approver must hold `PurchasingUpdate` (`PurchaseGate.RequiredCode` maps every non-view code, including `CommercialApprove`, to `PurchasingUpdate`).

## Scenario (worked example)
1. User A (commercial create + purchasing update) creates purchase order PO-1: line 1 = 100 units of item X. A is creator and last editor.
2. User B holds `CommercialApprove`, `PurchasingUpdate` (required to approve anyway) and `PurchasingPricingUpdate`. B calls `PUT .../purchase/prices` with unit price 250 instead of the quoted 25 (evidence reference "phone"). Header revision rises; commercial `last_edited_by` stays A.
3. A submits (fingerprint sealed: net 25,000 instead of 2,500).
4. B approves: B != creator A, != last editor A, != submitter A -> approved, numbered, committed to the supplier at 10x the price. Neither the service nor the 0029 guard sees B as an editor.

## Impact
The financial content of a purchase order (its prices, and through the header the supplier document number) can be authored and approved by the same person, defeating the independence rule stated in D-066/D-158 ("never the creator, the last editor or the submitter"). Today POs have no stock/ledger effect, so the harm is a commitment at a wrong price; once 3.15 activates receipts/invoices from POs it propagates into valuation.

## Recommended action
Treat a price or purchase-header change as an edit of the commercial document: in `SetPricesAsync`/`SaveHeaderAsync` also set `CDA.LastEditedBy = actor` (and bump the commercial revision so stale approvals cannot count), or extend the independence check to every `PL.SealedBy` and `PH.UpdatedBy` of the document; mirror it in the 0029 approval guard via a forward-only migration.

## Owner approval required
No for the service fix (restores an approved rule); a guard change needs a new company migration (normal migration allocation).

## Confidence
High (all three code paths read; no other write of `last_edited_by` exists in `Purchasing/`).

## Proposed verification tests
- A creates PO, B sets prices, A submits, B approves -> expect `approver_not_independent` (currently approved).
- Same with B saving only the purchase header.
- Regression: B sets prices, C approves -> approved.

## Duplicate check
Searched `docs/QA/findings/2026-12-05/` (all F-files, AUDIT-SUMMARY), `docs/DECISIONS.md` (D-066, D-158, D-287), `docs/ROADMAP.md`, `docs/INTEGRATION-STATUS.md`, `docs/OWNER-DECISION-PACKAGE-2026-12-05.md` for "sealed_by", "price setter", "last editor": nothing recorded.
