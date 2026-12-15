# LW-M21 M-D permission notes

No permission code was added and no preset was changed. The seam uses the final catalogue codes only (PermissionCatalog.cs lines 212-215, D-637/D-638; Q-AR-002 resolution):

| operation | code | classification |
|---|---|---|
| request allocation | `company.allocations.allocate` | ordinary, BRANCH |
| approve allocation | `company.allocations.allocate` (ASSUMPTION) | ordinary; independence enforced by the service |
| request un-allocation | `company.allocations.unallocate.request` | ordinary |
| approve un-allocation | `company.allocations.unallocate.approve` | privileged by action (Approve) |
| read | `company.allocations.view` | the existing read service still checks `company.receivables.view` (`AllocationReadManagementService`, not in Local's paths): Cloud to align |

Open question for the owner: should the approval of an allocation request require a code of its own? The catalogue has none; the service's independence rule is the only guard against self-approval. The codes are in no preset role: nobody holds them until Cloud grants.
