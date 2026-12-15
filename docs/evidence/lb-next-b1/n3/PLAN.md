# P-RES (N3) plan

Rules source: 0078 candidate (docs/strategy/mig/final/company/0078_company_stock_reservations.sql.candidate), D-646 Q-R1..Q-R9, D-662, D-665, D-667. All inert: no registration, no SQL store, no real poster.

| task | scope | status |
|---|---|---|
| N3-T1 | `IReservationStore.cs` (housekeeping port + rule names), `InMemoryReservationStore.cs`, `ReservationStoreFakeTests` | DONE (unit) |
| N3-T2 | workflow on existing `ReservationResolutionService`; gaps tested in `ReservationResolutionWorkflowTests` (existing `ReservationResolutionServiceTests` already cover maker-checker, stale, replay) | DONE (unit) |
| N3-T3 | `ReservationReversalPort.cs` (`IAtomicReversalPort`, `AtomicReversalSequence`, lock order) and `ReservationApprovalAtomicityTests` | DONE (unit); real poster PENDING-CLOUD |
| N3-T4 | SqlReservationStore | PENDING-CLOUD (0078 not installed in a test base) |
| N3-T5 | endpoints / R-CAT-1 | Cloud; see REQUEST-n3.md |
