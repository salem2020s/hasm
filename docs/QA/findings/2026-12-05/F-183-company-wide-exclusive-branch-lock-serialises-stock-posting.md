# F-183: Every stock posting, adjustment, physical-effect approval and cash-account change takes the same exclusive company-wide advisory lock for the whole transaction

- **Finding ID:** F-183
- **Severity:** Low
- **Classification:** Improvement opportunity (deliberate design; scalability ceiling)
- **Area:** 5 Performance / scalability (advisory-lock hot spot)
- **Source commit:** 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0

## Affected components
- `src/backend/Hasm.Infrastructure/Inventory/StockPosting.cs:244-249` (`PostCoreAsync`)
- `src/backend/Hasm.Infrastructure/Inventory/StockAdjustment.cs:68-78` (`InLockAsync`)
- `src/backend/Hasm.Infrastructure/Commercial/CommercialDocumentService.Execution.cs:26-35` and the `LockBranchFirstAsync` at line ~340
- `src/backend/Hasm.Infrastructure/Cash/CashAccountService.cs:344-350`, `CompanyConfiguration/CompanyWarehouseService.cs:211-214`, `CompanyBranchService.cs:241-244` (the same key)
- Key: `CompanyBranchService.LockKey1 = 0x48425243` / `LockKey2 = 1` (`CompanyBranchService.cs:30-31`)

## Evidence
```
// StockPosting.cs:244-249 (first statement of the posting transaction)
SELECT pg_advisory_xact_lock(@a, @b)   -- CompanyBranchService.LockKey1 / LockKey2, exclusive, held to commit
// StockAdjustment.cs:70 comment: "the same lock that serialises warehouse structure changes and every stock posting"
```
The lock is exclusive (not `_shared`) and is taken before the document is loaded, costing is computed, the journal is written and the audit event is appended, so the whole posting transaction runs one at a time per company. On top of this, the audit-stream lock (`AuditTrail.cs:125`) serialises the tail of every audited write anyway, so the two together make posting throughput per company roughly 1 / (duration of one posting transaction), with no overlap between different warehouses, items or branches, and unrelated configuration writes (warehouse/branch structure, cash accounts) queue behind long postings and vice versa. The lock is documented as intentional (it protects against deactivating a warehouse under a posting).

## Impact
Not a correctness defect. A busy multi-user, multi-warehouse company is limited to serial posting; large documents (many lines, FIFO layer consumption) lengthen the queue; lock waits end at the 30 s `CommandTimeout` as user-visible failures.

## Recommended action
Record as a known scalability ceiling; if concurrency requirements appear, take the structure lock in SHARED mode for postings/adjustments and EXCLUSIVE only for warehouse/branch structure changes (the codebase already has `pg_advisory_xact_lock_shared` for the base-currency lock, `ConfigurationPolicies.cs:92`). Needs a lock-order and deadlock review and the existing concurrency tests extended before any change.

## Owner approval required
No for recording; any change to the locking protocol is a protected-correctness area (accounting/inventory invariants) and should go through the standard independent review.

## Confidence
High that the lock is exclusive and company-wide; the effect on real throughput is not measured.

## Proposed verification tests
- Concurrency test on 5433: two postings on disjoint warehouses, assert (today) serialisation, and after any future change assert no invariant break (stock balance = entries, FIFO layers) under parallel runs.

## Duplicate check
Searched DECISIONS, INTEGRATION-STATUS, RESTART-HANDOFF, ROADMAP, OWNER-DECISION-PACKAGE-2026-12-05 for throughput / scalab / serialis / company-wide lock: no entry. Design-level lock order notes exist in docs for 3.13 S3h (D-304) but treat the lock as a correctness device, not a throughput concern.
