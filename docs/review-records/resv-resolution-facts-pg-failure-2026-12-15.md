# ReservationResolutionStoreFacts PostgreSQL failure, diagnosis 2026-12-15

Evidence: /root/hasm-cloud-validate/1797363846 shard-1.out, tree validation/r7-run-b @ bbbd8be684cc. Shard 1: 529/530 passed; the single failure is
`Refusals_write_nothing_no_conflict_unknown_reversal_other_position_and_the_default_fail_closed_source`, test line 101
(`Fails(... Req(other) ..., NotFound, reservation_not_found)`), actual (Conflict, resolution_not_needed). The other 10 facts of the class are not in the failure list (the shard reports exactly one failure). Shard 2 was still running at diagnosis time (no results yet).

Verdict (a): TEST defect, not a store/SQL/0078 defect.
- ReservationResolutionService.RequestAsync (lines 56-65) by design orders: pending check, reversal re-read, shortfall (`shortfall <= 0` -> NoConflict), THEN lock/verify reservations (ReservationNotFound). Design doc section 1: no shortfall means no conflict and nothing to resolve.
- The position shortfall is the active Fifo reservations (3) minus OnHandAfter. The test had set OnHandAfter = 4 for the unknown-reversal step and left it, so shortfall = 3 - 4 < 0 and NoConflict is returned before the other-position reservation (Avg, not part of the Fifo sum) is examined.
- Fix (test only): set src.OnHandAfter = 2m (shortfall 1) before the other-position request, so the reservation check is reached. The property protected is unchanged: a reservation of another position is reported as reservation_not_found and nothing is written. The patch hunk size is unchanged (one line replaced).
- Migration 0078 (r7 RAISE string change) is not involved: the refusal is raised by the service, not by a database guard.

Consequence: patch sha256 changed (old aa4f3d98..., new in PG-REGISTRY-REQUEST-RESV-RESOLUTION-STORE.md). Owner-authorization documents r5/r6/r7, INDEX.md and OWNER-REQUEST-DP02-PGFACTS still cite the old pin and must be reconciled by the lead (not edited here).
NOT VERIFIED: patch applied and compiled and rerun against PostgreSQL (dotnet was running; not compiled; PG only via cloud-validate.sh).
