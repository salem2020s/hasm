# Q-R7 posting guard: follow-ups and notes for the lead (branch claude/qr7-guard; no decision numbers)

* Migration note (review M-1): `to_regclass` succeeds without privilege, so after 0079 is applied the runtime role needs a SELECT privilege row on the reservation table (t_b28f67a5), otherwise every outflow is refused `reservation_check_unavailable` (fail closed, converted from SQLSTATE 42501, never skipped). The 0079 patch must add that runtime-privilege row (the lead routes it).
* L-2: when the reservations API activates, surface the conflicting reservation ids (the `stock_reserved` detail lists up to 20) to the user in the posting error response.
* L-3: frontend translation (AR and EN) for `stock_reserved` and `reservation_check_unavailable`.
* L-4: `AppendEpochEntryAsync` has no production caller and no end-of-plan check; a unit/source test fails if a caller appears without `EnsureReservationsCoveredAsync` in the same file. The adjustment reversal order (receipt-back before issue-back) stays a conservative refusal.
* The PostgreSQL fact stubs (`ReservationPostingGuardFacts.cs.draft`) are SUPERSEDED by `mig/final/company/patches/pg-tests-qr7-guard.patch` (19 real facts, built and discovered, NOT executed; registry request `mig/final/company/PG-REGISTRY-REQUEST-QR7-GUARD.md`). The L-4 conservative-refusal fact is a documented gap (not constructible).
