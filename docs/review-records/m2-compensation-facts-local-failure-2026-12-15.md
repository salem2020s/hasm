# M2 compensation facts: local failure diagnosis (2026-12-15)

Source-level diagnosis only (no build, no PostgreSQL). Tree: origin/validation/r7-run-b @ bbbd8be684cca4ce68b9d96ccd41d94e882aa0eb.

## Failure
`ReservationPostingGuardCompensationFacts.M2_plan_ending_with_a_position_below_its_reservations_is_refused_and_rolls_back_the_plan`, `ReservationPostingGuardFacts.cs:508` (file created by `patches/pg-tests-qr7-guard.patch`; this patch is the only one that contains the class). Expected and actual tuples print identically.

## Root cause: verdict (a), test defect
Line 505 builds `before = (await Footprint(), await Digest(PO.Table), await Digest(EN.Table), await PlanStatus(...))` and line 508 asserts equality with a second tuple built the same way. `Footprint()` (`CompensationPlanTestBase.cs:53`) returns `long[]`. The other three members are `string`, `string`, `short`. A `ValueTuple` compares members with the default equality comparer, which for an array is reference equality. Two freshly read arrays with identical contents are therefore never equal, and the xunit failure message formats both arrays element by element, so they look identical. It fails regardless of what the database did, i.e. independent of the rollback behaviour. The other tuple assertions of the class (strings, decimals, shorts) have no collection members. Other tests in the base use `Assert.Equal(long[], long[])` directly, which is structural, never a tuple holding an array.

Not (b)/(c): production behaviour is not implicated. `Refused(r, Conflict, "stock_reserved")` on the line before passed (the failure is at 508, after it), so the refusal itself happened.

## Is the rollback proof preserved by a minimal fix
Yes. The same assertion already covers: row counts of EN, OP, JE, SP, CP, CC, CL, CE, AU (Footprint), content digests of the position table and the entry table, and the plan status; the next line asserts the status is still Approved. The fix only changes how the row-count array is compared (joined to a string, e.g. "12,12,3,..."), so every fact stays asserted and nothing is weakened. No production code or SQL changed.

## Fix
`docs/strategy/mig/final/company/r8-test-fixes/pg-tests-m2-compensation-footprint-compare.patch` (unified diff against the file as created by pg-tests-qr7-guard.patch; `patch -p1 --dry-run` verified against that file). The existing hashed patches are untouched; the lead consolidates r8. Note: the PG-REGISTRY request for the class is unchanged (no test added or removed).

## Cloud run evidence
Run dir `/root/hasm-cloud-validate/1797363846` (worker1 HEAD bbbd8be6). Shard 1 finished: 530 executed, 529 passed, 1 failed, and that failure is a different test (`ReservationResolutionStoreFacts.Refusals_write_nothing_...`, expected NotFound reservation_not_found, actual Conflict resolution_not_needed). Shard 2 had not finished when read, so the result of the M2 class in the Cloud run is not yet run / not known.

## NOT VERIFIED
The fix was not compiled or executed (no dotnet, no PostgreSQL by instruction). The reference-equality explanation is derived from the code and the identical-looking output, not from a reproduced run.
