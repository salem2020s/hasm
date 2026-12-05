# F-181: A bulk import applies up to 50,000 rows with one audit event each inside one transaction, holding the company audit-stream lock for its whole duration

- **Finding ID:** F-181
- **Severity:** Medium
- **Classification:** Suspected issue (design reading; not measured)
- **Area:** 5 Performance / scalability (long transaction, lock hot spot)
- **Source commit:** 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0

## Affected components
- `src/backend/Hasm.Infrastructure/Imports/ImportOptions.cs:16` (`MaxRows = 50_000`)
- `src/backend/Hasm.Infrastructure/Imports/ImportService.Approval.cs:142-190` (`ApplyAsync`: one `transactions.ExecuteAsync`, re-validation `ComputeInAsync` + `adapter.ApplyAsync` in the same transaction)
- `src/backend/Hasm.Infrastructure/Imports/InventoryImportAdapters.cs:553-585` (per-row `CreateItemInWorkAsync` + per-barcode `AddBarcodeInWorkAsync`)
- `src/backend/Hasm.Infrastructure/Inventory/CompanyInventoryService.cs:668` (`Audit(work, InventoryAuditEvents.ItemCreated, ...)` per item)
- `src/backend/Hasm.Infrastructure/Audit/AuditTrail.cs:125-131` (per-append stream lock + head read)
- `src/backend/Hasm.Infrastructure/CompanyDatabase/CompanyAuditedTransaction.cs:93-106`

## Evidence
```
// ImportOptions.cs:16
public int MaxRows { get; init; } = 50_000;
// InventoryImportAdapters.cs (items adapter), one iteration per row inside the single apply transaction
foreach (var op in context.Operations.OrderBy(o => o.Sequence).ThenBy(o => o.RowNo)) { ...
    var item = await inventory.CreateItemInWorkAsync(work, context.Actor, input, ct);
    foreach (var b in o["barcodes"]!.AsArray()) await inventory.AddBarcodeInWorkAsync(...);
// CompanyInventoryService.cs:668 (per created item)
await Audit(work, InventoryAuditEvents.ItemCreated, actor, id, $"item {code} created ...", ct);
// AuditTrail.cs:125-131 (every append: lock is transaction-scoped, then a head read)
SELECT pg_advisory_xact_lock(hashtextextended(@k, 4))   // hasm.audit.<stream>
var head = await ReadHeadAsync(conn, tx, map, stream.Key, ct);   // SELECT ... ORDER BY seq DESC LIMIT 1
```
`pg_advisory_xact_lock` is held until commit, and `CompanyAuditedWork.AppendAuditAsync` documents that the stream lock "must be the last lock of the transaction". After the first row the import therefore owns the single per-company business audit-stream lock until all rows (and re-validation of the whole plan before them) have been written. Each audit append costs at least four statements (lock, head read, xid, insert) plus the row's own inserts/checks (several statements per item, plus per barcode), i.e. several hundred thousand round trips for a 50,000-row file. The lock itself is taken with a plain blocking call (not the `BoundedWait` helper used elsewhere), so other users' writes in the same company queue behind it up to the connection `CommandTimeout = 30` (`HasmDatabaseOptions.cs:218`) and then fail with a timeout.

## Impact
A large (but allowed) import blocks every other audited write of that company (posting, approvals, master-data edits) for minutes and can make concurrent users receive timeouts. The import itself either succeeds or rolls back wholesale, so there is no integrity loss; the risk is availability and long-transaction bloat (locks, WAL, bloat) on the company database.

## Recommended action
Measure (isolated measurement test as in D-063) the apply time at 5k/50k rows. If long, either lower `MaxRows` per apply for adapters that write an audit event per row, or apply in bounded chunks (each its own audited transaction with resumable progress), or write one batch audit event per chunk. Using the bounded-wait helper for the audit lock would turn the failure mode from a 30s timeout into a clear "busy" answer.

## Owner approval required
Yes for chunking or a batch-audit-event design (changes the apply atomicity and audit granularity, i.e. an accounting/audit policy decision); no for adding a measurement test or lowering a configurable default.

## Confidence
Medium (lock scope and per-row audit read in code; actual duration and the effect on other users not measured).

## Proposed verification tests
- Integration test on the isolated 5433 cluster: apply a 20k-row items import while a second company writer runs; record wall time and the second writer's latency/timeouts.
- Unit test asserting the audit lock acquisition uses a bounded wait.

## Duplicate check
Searched docs (DECISIONS, INTEGRATION-STATUS, RESTART-HANDOFF, ROADMAP, OWNER-DECISION-PACKAGE-2026-12-05) for import MaxRows / 50,000 / long transaction / audit lock contention: no match. D-063 only concerns test flakiness. No other finding in the findings directory covers it.
