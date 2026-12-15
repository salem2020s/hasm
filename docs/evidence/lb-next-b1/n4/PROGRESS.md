# P-FXS progress (LOCAL EVIDENCE)

## Result
- Unit tests: filter `FxRates|Lw19|FxContract` = 112 passed, 0 failed, 0 skipped (includes the existing Lw19 ClosingRateConfirmation and FxContract tests; no regression).
- New test files: FxRateSourceModelTests, FxRateDecisionTests, FxSupersedeOrderTests, FxQ6RefusalTests, FxRateKindAdoptionTests.

## Decisions
- D-666 adoption: `SourcedRate.Kind` is now `FxRateKind`. The legacy `RateKind` enum stays as an input-only shim (`FxRateKindMap.ToFx/ToInput`) because the out-of-scope test `Lw19/ClosingRateConfirmationTests.cs` still uses it, including `(RateKind)4`. Removal is a Cloud item (REQUEST-cloud.md).
- Confirm order: the FXQ-6 seam is evaluated first for spot and estimated, before any status or uniqueness answer; closing needs the caller's existing permission flag.
- Supersede order (0081 M-4): old 2 to 3 naming the new rate, then new 1 to 2, in one transaction; the deferred check at commit needs the superseding rate confirmed with the same currency, kind and date.
- No posting call in FxRates (a source scan in FxRateKindAdoptionTests proves it).

## Mutation proofs (applied, caught, reverted)
- FXQ-6 seam accepting "caller holds code" without "registered": 7 tests failed (FxQ6RefusalTests, FxRateDecisionTests, FxSupersedeOrderTests).
- Unique confirmed-rate rule disabled: failed Second_confirmed_rate_... and Confirming_the_new_rate_first_... tests.
- After revert: 112 passed.

## PENDING-CLOUD
- N4-T3 SqlFxRateStore (0081 not installed); registration of FXQ-6 codes (needs the owner answer, NEEDS N-1).
