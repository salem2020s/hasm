# P-FXS plan (N4-T1, T2, T4)

Sources: 0081 candidate (docs/strategy/mig/final/company/0081_company_fx_rate_sources.sql.candidate), D-646, D-666, D-668, FXQ-6/OA-21.

- T1 model: FxRateSourceModel.cs (sources, kind table, sourced rate record, write-once classification log). No source or rate is seeded.
- T2 decision/supersede: FxRateDecisionService.cs (propose/confirm/reject), FxRateSupersede.cs (store port, in-memory store mirroring the 0081 guards, supersede service: old 2 to 3 first, then new 1 to 2, one transaction, deferred check at commit).
- T4 seam/adoption: FxQ6RefusalSeam.cs (fail closed: code registered AND held), ClosingRateConfirmation.cs adopts FxRateKind (numbering 1/2/3 unchanged).
- Not in scope: SQL store (N4-T3, PENDING-CLOUD), revaluation, FX posting, remeasurement.
