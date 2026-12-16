# REQUEST (Cloud): behavioural PostgreSQL test for the sales representative seal (F2 / F3-M10)

Status: OPEN, Cloud-owned (no Sales PostgreSQL test path exists in the LB-MASTER-01 admission; Local cannot add one).

Why: the unit test `MasterSalesManagementFlowTests.STRUCTURAL_PIN_ONLY_...` is a source-text pin only. In `SalesDocumentService.SaveHeaderAsync` the
`SalesRepresentativeSeal.Check` refusal is unreachable behind the existing `GateAsync` (every non-Draft document already answers `document_not_draft`), so mutating the seal call is an
equivalent mutant at unit level and no new behavioural protection is claimed from it. The existing Draft-only gate is preserved unchanged.

Requested test (PostgreSQL, strict wrapper, class-exact, zero skipped):

1. Create a draft sales document with representative A.
2. Submit the document.
3. Call `SaveHeaderAsync` with representative B and the expected revision.
4. Assert `Conflict` with code `document_not_draft`.
5. Re-read the stored header: representative is still A and the revision is unchanged.
6. On a Draft document: save A, then B, then null; every permitted change persists (re-read after each).

Local evidence that exists: pure-component tests of the seal and the default-denied override (`MasterSalesManagementFlowTests`), unchanged.

# REQUEST (Cloud): production adapters for the new inert read ports (F4)

* `ISalesTrackingFactsReader` (Sales/MasterSalesDraftWorkflow.cs): company-scoped lot facts (source warehouse, effective expiry, on-hand) and serial-register facts of the named tracked items, over the existing 3.8C tracking-ledger reads. Return null when the facts cannot be read.
* `ISalesFulfilmentReader` (already existing port): delegate to `CommercialDocumentService.GetAsync` / `DocumentLinkService.ListAsync`.
* `ISalesAllBranchesAuthority`, `IGrniAllSuppliersAuthority`, `IFxClosingRateReadAuthority`, `IRecurringReadAuthority`, `IFxApprovalCodeHolder` (F7): adapters over the real permission contract. No permission code was invented; until the adapters exist, every call that needs them denies.
* `ISalesReturnFactsSource.ReadLots`: lot facts with effective expiry for the returned item (F5). Until it answers, a tracked return naming a lot refuses `sales_return_tracked_facts_unavailable`.
