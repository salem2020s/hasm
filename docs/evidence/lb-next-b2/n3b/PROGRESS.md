# n3b P-RES progress (LOCAL EVIDENCE)
Commit 50d852499. `Hasm.Infrastructure.Tests.Reservations` namespace: 195 passed, 0 skipped, 0 failed.

- RES-1 ReservationAvailability: available = onHand - holding sum, floored at zero; R1Violated flag when holding > onHand; ExpiresAt == instant is expired; randomized comparison against a naive loop.
- RES-2 ReservationExpiryPlanner: Active rows with ExpiresAt <= instant, ascending id, MaxBatch 1000, remainder reported, idempotent. FINDING (0078 candidate): the trigger permits status 2 (expired) only at or after expires_at; the candidate does not define the runtime role grant for that write, so the planner produces CLASSIFICATION ONLY and performs no write.
- RES-3 ReservationWarehouseDeactivationCheck: code warehouse_has_active_reservations with the holding count; allowed after release or when only expired rows remain. REQUEST-warehouse-deactivation-wiring.md names WarehouseManagementService as the call site.
- RES-4 ReservationQuerySpec: MaxLimit 200; requested warehouse intersected with the permitted set before paging; out-of-scope looks like an empty page; order created descending then id.
- RES-5 ReservationAuditDetails: events 1134/1135/1136/1137 pinned by test; reason control characters stripped, length 200; no new event number.
- RES-6 ReservationSummaryProjection: low-stock flag on OnHand only; null minimum gives no flag; mutation proof (using available) fails a test.
