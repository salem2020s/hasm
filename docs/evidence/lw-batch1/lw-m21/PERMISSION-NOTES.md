# LW-M21 M-D permission notes (corrected after technical management review, D-637)

No permission code was added and no preset was changed. Final catalogue codes only (PermissionCatalog.cs lines 212-215; D-637/D-638):

| operation | authority | classification |
|---|---|---|
| request (prepare) an allocation | `company.allocations.allocate` | ordinary, BRANCH; prepares and requests only |
| APPROVE an allocation request | independent financial approval via `IAllocationApprovalAuthority` | NOT the allocate code. Production composes `UnavailableAllocationApprovalAuthority` (denies everyone, 403 `allocation_approval_not_authorized`): fail closed until Cloud supplies the approved mechanism. The service additionally refuses the requester as approver |
| request un-allocation | `company.allocations.unallocate.request` | ordinary |
| approve un-allocation | `company.allocations.unallocate.approve` | privileged by action |
| read | `company.allocations.view` | the existing read service still checks `company.receivables.view` (Cloud to align) |

The earlier assumption "approval uses `.allocate`" was WRONG (D-637: allocate never bypasses the independent approval, no self-approval) and has been removed from code, contract and tests. Missing artifact for enabling approval: Cloud's approved authorization mechanism for the independent allocation approval (no catalogue code exists for it); source: D-637/D-638 in docs/DECISIONS.md.
