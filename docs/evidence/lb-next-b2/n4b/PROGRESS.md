# n4b P-FXS progress (LOCAL EVIDENCE)
Commit d151632cc. `Hasm.Infrastructure.Tests.FxRates` namespace: 113 passed, 0 skipped, 0 failed.

- FXS-1 FxRoundingResidualClassifier: plan example 2 gives a 0.001 residual (not a gain); a posting request returns fx_residual_treatment_not_decided (OQ-B2-2); a residual never reaches an exchange account line.
- FXS-2 FxRemeasurementRunKey: key company/period-end/currency/account/item-or-party; delta via FxDifferenceArithmetic.RemeasurementDifference; plan examples 3 and 4 reproduce; zero-delta re-run; code fx_run_key_invalid.
- FXS-3 FxMonetaryClassificationDeriver: precedence advance (NonMonetary), receivable/payable, foreign cash/bank, audited attribute only for manual-journal accounts, else fx_account_unclassified; account names are never read.
- FXS-4 FxClosingRateResolver: exact date only, no fallback; codes fx_closing_rate_missing, fx_multiple_rates_not_supported, fx_rate_invalid, fx_rate_not_independently_confirmed, fx_estimated_rate_needs_method_note. Decision: Estimated needs a method note and a confirmer different from the enterer.
- FXS-5 FxUnsupportedScopeGuard: 10 distinct codes (incl. fx_settlement_not_supported, fx_difference_not_supported); no code shared by two scopes.
