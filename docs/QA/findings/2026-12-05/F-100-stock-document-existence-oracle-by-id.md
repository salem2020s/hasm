# F-100 Stock document by id: invisible document answers 403, unknown document answers 404 (existence oracle)

- **Finding ID:** F-100
- **Title:** Warehouse-scoped stock document reads and actions distinguish "exists in a warehouse you cannot see" (403) from "does not exist" (404)
- **Severity:** Low
- **Classification:** Suspected issue (verified code behaviour; inconsistency with the project's own no-existence-oracle rule)
- **Area:** 8 Security / authorization
- **Source commit:** 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0
- **Affected components:**
  - `src/backend/Hasm.Infrastructure/Inventory/StockDocumentManagementService.cs:71-76` (`GetAsync`)
  - `src/backend/Hasm.Infrastructure/Inventory/StockDocumentManagementService.cs:90-97` (`OnAsync`, used by update, submit, withdraw, approve, reject, cancel)

## Evidence

```csharp
// StockDocumentManagementService.cs:73-75
var doc = await documents.GetAsync(company, id, ct);
if (doc is null) return await AnyViewAsync(user, company, ct) ? ConfigResult<StockDocumentView>.Fail(ConfigStatus.NotFound, "document_not_found") : Denied<StockDocumentView>();
return await AnyAsync(user, company, PermissionCatalog.Codes.StockDocsView, Involved(doc), ct) ? ConfigResult<StockDocumentView>.Ok(doc) : Denied<StockDocumentView>();
```

```csharp
// StockDocumentManagementService.cs:92-95
var doc = await documents.GetAsync(company, id, ct);
if (doc is null) return await AnyViewAsync(user, company, ct) ? ConfigResult<StockDocumentView>.Fail(ConfigStatus.NotFound, "document_not_found") : Denied<StockDocumentView>();
// the caller must be able to see the document at all (no existence probing), then hold the specific permission on every involved warehouse
if (!await AnyAsync(user, company, PermissionCatalog.Codes.StockDocsView, Involved(doc), ct)) return Denied<StockDocumentView>();
```

A caller who holds `company.stockdocs.view` on warehouse A only gets:
- unknown id: `AnyViewAsync` is true, so **404 document_not_found**;
- id of a document in warehouse B: **403 forbidden**.

So the two responses differ, and the caller learns that a document with that id exists in a warehouse they cannot see. The comment at line 94 says the intent is "no existence probing", but the code does not achieve it.

Other modules handle this case and answer the same for both:
- `Cash/CashTransferManagementService.cs:21-24` and `Cash/CashVoucherManagementService.cs:23,31`: unknown or out-of-branch gives `Unknown<T>()` (404) in both cases.
- `Attachments/AttachmentService.cs:632-637`: "a record the caller may not see looks exactly like a missing one (404, never 403): no existence oracle by id".
- `Inventory/StockPosting.cs:558`: `doc is null || !AnyAsync(...view...)` gives the same Denied in both cases.

## Impact

The leak is limited. A caller learns only whether the document exists, not what it contains. Ids are server-generated GUIDs, so the caller has to get an id from somewhere else first, for example a link, a log or an audit export. Even so, this breaks the warehouse-isolation rule that the project applies elsewhere. It also lets a caller confirm whether an id they obtained belongs to the company.

## Recommended action

In `GetAsync` and `OnAsync`, give the same refusal when the document is missing and when no involved warehouse grants view. Following the cash services, a caller with view somewhere gets 404 `document_not_found` in both cases, and a caller with view nowhere gets 403 in both cases. Then check that the stocktake and negative-stock services follow the same rule.

## Owner approval required

No. This is a routine authorization hardening and does not change any policy.

## Confidence

High that the behaviour differs as described (read directly from the code). Medium on how much it matters in practice, because the ids are unguessable GUIDs.

## Proposed verification tests

- Integration test: a user with stockdocs.view on warehouse A only requests GET for an existing document of warehouse B, then for a random GUID. Assert that the status code and error code are the same.
- The same check for update, submit, approve, reject and cancel through `OnAsync`.

## Duplicate check

- Grepped `docs/QA/findings/2026-12-05/` (only F-160 and F-240 present, neither related).
- Grepped `docs/DECISIONS.md` for "existence oracle" and "existence prob". The only hits are D-303, D-304 and D-308 L-1, which cover the commercial-document *sources* oracle (fixed), not stock documents.
- Grepped `docs/OWNER-DECISION-PACKAGE-2026-12-05.md`, `docs/INTEGRATION-STATUS.md` and `docs/RESTART-HANDOFF.md` for permission and IDOR topics. Only the known purchasing/cash preset gap appears.
