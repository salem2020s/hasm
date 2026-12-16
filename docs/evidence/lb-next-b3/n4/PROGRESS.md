# P-FXS progress (LOCAL EVIDENCE)

- M-FX-03 DONE: `MasterFxClosingRateReadService` over a new company-scoped read on the store port (`IFxRateRecordStore.ListForDateAsync`, implemented by the in-memory reference store; the SQL implementation is part of M-FX-01, N-1). Exact date, no fallback; confirmed only; base currency refused; estimated rate refused while the FXQ-6 code is unregistered; evidence mandatory. Tests: MasterFxClosingRateReadTests (7).
  - Finding F-2: B2 `FxClosingRateResolver` accepts a confirmed ESTIMATED rate, while `ClosingRateConfirmationService` says an estimated rate is never usable for closing until Q-FX-006. The read service resolves the conflict fail-closed through the FXQ-6 seam; the owner decision (Q-FX-006) is still needed to ever open it.
- M-FX-04 DONE: `MasterFxClassificationService` (stored independently approved rows + B2 derivation, conflict refused, unclassified refused, name never read; approval passes FXQ-6 first so it is closed while the code is unregistered). Tests: MasterFxClassificationFlowTests (6). The SQL classification rows: N-1.
- M-FX-05 / M-FX-06: BLOCKED, owner approval is a stated precondition (N-4). Nothing was written for them.
- M-FX-01/02: blocked N-1 (0081 not authorized on the development base).
- FxRates namespace: 133 passed, 0 skipped.
