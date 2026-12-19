# Cloud request: durable cycle snapshot linkage (M-REC-06)

LOCAL EVIDENCE. `EligibleRecurringDocumentFactory` (src/backend/Hasm.Infrastructure/Recurring/MasterRecurringDraftWorkflow.cs) builds a `RecurringCycleSnapshot` per claimed cycle and checks it through `IRecurringSnapshotRegistry.RecordOrVerifyAsync(templateId, cycleIndex, sha256)`.

Needed from Cloud: a durable implementation of that port on an authorized schema (a snapshot-hash column/table keyed by (template, cycle), written once, never updated), executed in the same company-scoped transaction as the claim.
Until then: only the process-local `InMemoryRecurringSnapshotRegistry` exists; with no registry the factory refuses every replay (Attempt > 1) and the first attempt unless `allowUnrecordedFirstAttempt` is explicitly set. Nothing is registered in production.
