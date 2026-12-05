# F-390: Stock document and stocktake approval blocks only the submitter, not the creator or last editor

- **Finding ID:** F-390
- **Title:** Stock documents and stocktakes can be approved by their own creator/last editor (only `SubmittedBy == actor` is refused), while journals and commercial documents require full independence, and the Company Administrator preset holds both approve permissions
- **Severity:** Medium
- **Classification:** Suspected issue (inconsistent segregation of duties; whether the narrower rule is intended is not recorded as an owner decision)
- **Area:** (b) service-level permission enforcement / segregation of duties
- **Source commit:** 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0

## Affected components
- `src/backend/Hasm.Infrastructure/Inventory/StockDocumentService.cs:382` (approve), `:410` (reject)
- `src/backend/Hasm.Infrastructure/Inventory/StocktakeService.cs:485` (approve), `:510` (reject)
- `src/backend/Hasm.Infrastructure/Inventory/StockDocumentManagementService.cs:90-97` (`OnAsync`), `:107-111` (submit/withdraw permission only)
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:449` (Company Administrator preset `Except(...)` list)
- Contrast: `Commercial/CommercialDocumentService.cs:567` and `:642`; `Ledger/JournalService.cs:372` + `DocumentApprovals.RecordAsync` (creator and submitter)

## Evidence
Stock document approval refuses only the submitter:
```csharp
// StockDocumentService.cs:382
if (cur.SubmittedBy == actor) throw new Abort(ConfigStatus.Conflict, "self_approval_not_allowed");
```
Same single check for reject (`:410`) and for stocktake approve/reject (`StocktakeService.cs:485`, `:510`). `CreatedBy` and the last editor are never compared. Submit needs only `company.stockdocs.submit` on the involved warehouses; there is no "submitter must be the creator" rule (`StockDocumentManagementService.cs:107-108`, `OnAsync` at `:90-97`), so a different user can submit someone else's draft.

Commercial documents are strict:
```csharp
// CommercialDocumentService.cs:567
if (actor == cur.SubmittedBy || actor == cur.CreatedBy || actor == cur.LastEditedBy) throw new Abort(ConfigStatus.Conflict, "approver_not_independent");
```
and journals refuse creator and submitter. The Company Administrator preset is "all catalog codes except" a list (`PermissionCatalog.cs:449`): the list removes `JournalApprove`, `FiscalReopenApprove`, `ImportsApprove`, `CommercialApprove`, `RetentionApprove` but NOT `company.stockdocs.approve`, `company.stocktake.approve`, `company.stockdocs.post` or `company.stockdocs.reverse`. So a company with two administrators holds every step of the stock workflow.

## Impact
Worked example (two preset administrators A and B, one warehouse): A creates a stock issue document for 1,000 units at average cost 5.00 (value 5,000.00) and edits it; B (who only clicks Submit) submits it; A approves it (`SubmittedBy` = B, so the check passes) and A posts it (`stockdocs.post`). A single person controlled content, approval and posting of a document that moves inventory and creates an inventory/expense journal draft. The same works for a stocktake (count entry plus approval), whose adjustment changes quantities and valuation. Journal approval was deliberately withheld from the preset for exactly this reason (see the comment at `PermissionCatalog.cs:164` for commercial approval and D-066).

Note on mitigations: the resulting inventory journal still needs journal approval by a separate approver, which limits the GL effect but not the physical stock effect.

## Recommended action
Decide the intended policy. If "independent approver" is the target (as D-158 states for cash documents and the code states for commercial documents), refuse `CreatedBy` and the last editor in `ApproveBodyAsync`, the reject lambda and the stocktake equivalents, and mirror the rule in the PostgreSQL trigger that already refuses submitter-approval. Review whether `stockdocs.approve`/`stocktake.approve` belong in the Company Administrator preset.

## Owner approval required
Yes: segregation-of-duties policy and a preset-role change are owner-reserved (CLAUDE.md "do not invent accounting rules/workflows"); a migration is needed if the DB trigger is extended.

## Confidence
High that the code behaves as quoted; medium that it is unintended (docs say only "independent approver", `docs/PHASE-3.5.md:17`, and `PermissionCatalog.cs:153` says "the approver is never the submitter").

## Proposed verification tests
- Integration: creator A, submitter B, approver A on a stock document and a stocktake: today Approved, expected `approver_not_independent`.
- Integration: last editor (not creator) approves: expected refusal.
- Preset test: assert which approve codes the Company Administrator preset lacks, so a change is deliberate.

## Duplicate check
Grepped DECISIONS.md, INTEGRATION-STATUS.md, OWNER-DECISION-PACKAGE-2026-12-05.md, ROADMAP.md, RESTART-HANDOFF.md for `stockdocs.approve`, `stocktake.approve`, "self_approval", "creator" and stock approver; no recorded decision on creator/editor independence for stock documents. Existing findings F-100/F-120/F-121 cover other stock topics.
