# LW allocation write routes (inert; LW-M21 M-D, T-AR-001)

Status: written by Local, UNMAPPED, gate CLOSED. Cloud wires and activates after review. Source: `src/backend/Hasm.Api/LocalWork/AllocationEndpoints.cs`, service seam `src/backend/Hasm.Infrastructure/Receivables/Allocation/AuthorizedAllocationService.cs` over the existing `AllocationService` (maker-checker, audited, PostgreSQL-enforced limits). No journal entry, voucher or document is touched.

| method | route | permission (branch scoped, at the branch of the TARGET document) | notes |
|---|---|---|---|
| POST | `/api/v1/company/receivables/allocations` | `company.allocations.allocate` | body `direction` (`receivable`/`payable`), `sourceKind` (`cash_voucher`/`document`), `sourceId`, `targetDocumentId`, `amount` (decimal string), `idempotencyKey`. Party and currency come from the sealed sources. |
| POST | `/api/v1/company/receivables/allocations/{id}/approve` | NOT `.allocate`: the independent approval authority (D-637). Production denies everyone: `403 allocation_approval_not_authorized` | `{id}` is the request id; when an approval authority is composed (test composition only today) the approver must differ from the requester (`allocation_approver_not_independent`). |
| POST | `/api/v1/company/receivables/allocations/{id}/unallocation-requests` | `company.allocations.unallocate.request` | body `amount` (optional, whole remainder when absent), `reason` (required), `idempotencyKey`. `{id}` is the approved allocation. |
| POST | `/api/v1/company/receivables/allocation-unallocations/{id}/approve` | `company.allocations.unallocate.approve` (privileged by action) | `{id}` is the un-allocation request id; independent approver. |

Order of answers: 401; 409 `company_not_selected`; 403 `forbidden` when the caller holds the code nowhere; 404 `not_found` for a target the caller cannot see at their branches (no existence leak); **501 `allocation_writes_not_enabled`** while the production gate is closed (nothing is written); then the service rules (400 with `fields`, 409 conflicts such as `allocation_party_mismatch`, `allocation_currency_mismatch`, `allocation_document_type_not_classified`, `idempotency_key_reused`). Success returns `{ "record": { ... } }`; a replay (same idempotency key and payload) returns the original with `"replayed": true`.

Production composes `NoAllocatableDocumentTypes`: every document type is refused as not classified until a reviewed registration cites its approved basis. Two independent closures therefore hold: the gate and the type allow-list.

Permission rule (D-637, Q-AR-002 resolved): `.allocate` prepares and requests only; it never approves and never bypasses the independent financial approval; no self-approval. Approval stays fail closed until the approved authorization mechanism exists.
