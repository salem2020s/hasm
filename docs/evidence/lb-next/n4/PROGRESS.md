# P-FXS (LOCAL EVIDENCE)

- M2-FXS-05 `Master2FxRateCompositionPgTests` 7/7, 0 skipped (commit dd21d2c20): real `SqlFxRateSourceStore` (0081), actor authority as a test double. Exact confirmed rate passes; missing, unconfirmed, estimated, unauthorized, unclassified and wrong-company inputs refuse before any calculator runs with no earlier or later date substituted; per-position isolation; typed `rounding_residual` with `fx_residual_treatment_not_decided`; no table written. Positions are test values (OA-23 undecided), never ledger data.
- `Master2FxPeriodEndPreflight.cs` was not edited.
