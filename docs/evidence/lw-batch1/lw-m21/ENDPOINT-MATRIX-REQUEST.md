# LW-M21 M-D endpoint matrix request (Cloud owns the matrix and the pins)

| method | route | permission | status when unmapped |
|---|---|---|---|
| POST | `/api/v1/company/receivables/allocations` | `company.allocations.allocate` | not mapped |
| POST | `/api/v1/company/receivables/allocations/{id}/approve` | independent approval authority (NOT `.allocate`, D-637); production denies: 403 `allocation_approval_not_authorized` | not mapped |
| POST | `/api/v1/company/receivables/allocations/{id}/unallocation-requests` | `company.allocations.unallocate.request` | not mapped |
| POST | `/api/v1/company/receivables/allocation-unallocations/{id}/approve` | `company.allocations.unallocate.approve` | not mapped |

Pinned by `tests/integration/Hasm.Api.Tests/Lw21/AllocationEndpointsInertTests` (Program.cs does not reference the Map/Add functions). Error code to register: `allocation_writes_not_enabled` (501).
