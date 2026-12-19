# P-RES (LOCAL EVIDENCE)

- M2-RES-05 `Master2ReservationAvailabilityPgTests` 6/6, 0 skipped (commit 94bdb2deb): availability from one store read, R1 violation reported, unauthorized warehouse dropped before any read, low-stock on physical on-hand, missing minimum reads null. A06 proves company binding and a fail-closed `CompanyDatabaseException` for an unknown company only; a real second-company runtime proof is not claimed here.
- M2-RES-06 `Master2ReservationWarehouseBoundaryPgTests` 5/5, 0 skipped: guard blocks at expiry minus one tick, allows at and after expiry, agrees with the planner, a refusal writes nothing (rows, audits, revision sum), failing store refuses, cancellation propagates. D-672: no expiry audit event asserted or written.
- Defect-contingent adapter and guard files were not edited.
