# P2 Phase 3.23 plan (LW-M1)

Scope: reports NOT depending on 3.17: branch summary, cost-centre summary (slice a), tax report (slice b). Engines and authorized wrappers exist; missing: export documents, contract, tests.

| # | Task | Files | Tests | Done | Risks |
|---|---|---|---|---|---|
| T1 | Neutral documents for the three reports (pure over engine views, no recomputation) | Reporting/OperationalReportDocuments.cs | OperationalReportDocumentsTests (5 unit) | total equals rows; excluded snapshots announced by count only | Money columns round to currency decimals by renderer design |
| T2 | API contract | docs/api-contracts/operational-reports.md | n/a | permissions, errors, columns | endpoints not wired (NEEDS N-5) |
| T3 | Notes in docs/PHASE-3.23.md | implementation-notes section | n/a | status accurate | none |

Not done: slices (c)-(g) wait on 3.16/3.17/3.19/3.20 (already recorded in PHASE-3.23.md); endpoint wiring; PostgreSQL tests (engines already covered by DimensionSummaryTests, TaxReportTests; documents are pure so unit tests suffice).
