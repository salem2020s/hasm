# P-FXS requests to Cloud

1. Migrate `tests/unit/.../Lw19/ClosingRateConfirmationTests.cs` from `RateKind` to `FxRateKind`, then delete the legacy `RateKind` enum and `FxRateKindMap` from `ClosingRateConfirmation.cs` (that test file is outside the LB-NEXT scope).
2. Finding: `FxContract.FxAccountClass` has `Excluded = 3`, but 0081 allows a classification of 1 or 2 only. Decide whether the contract enum or the table should change.
3. Comments in `ClosingRateConfirmation.cs` cite "0082"; the candidate is numbered 0081 (D-668).
4. After the owner answers FXQ-6 (NEEDS N-1): register the codes (`company.fxclassification.approve` is named in the dependency-readiness record; the spot/estimated confirmation code name is not named anywhere), supply an `IFxQ6CodeRegistry`, and add the DI wiring. Nothing is registered here.
5. N4-T3: SQL store against 0081 once installed in a test base.
