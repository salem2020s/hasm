# LW-M14 package plan

Branch `local/LW-M14`. Base at start: HEAD `5cfffc8e9b26583a62456dde45eb87a9ff1ce502` (merge of PR 813, later than the audit stamp `b743ce5a`).
`git fetch` is HARD-DENIED in this environment (network), so the start/milestone recheck of `origin/main` and `origin/local/LW-M13` could not be performed (NOT VERIFIED; see NEEDS.md N-0). The local tree already contains `Reporting/OperationalReportDocuments.cs` (LW-M6 pattern is on this base).

Order: M-A, M-B, M-C, M-D, M-E, M-F, M-G, M-H, M-I, M-J, then reserve R-5, R-8 (only unblocked ones).

| Milestone | Expected PostgreSQL classes (planned counts set after authoring) |
|---|---|
| M-A | DocumentMovementEndpointTests, DocumentMovementIsolationTests |
| M-B | DailyTransactionEndpointTests, DailyTransactionIsolationTests |
| M-C | PrintSourcesEndpointTests |
| M-D | CommercialPrintSourceTests, StandardTemplateEndpointTests |
| M-E | ReconciliationReportEndpointTests, ReconciliationReportIsolationTests |
| M-F | AllocationReadEndpointTests, AllocationReadIsolationTests |
| M-G | TrackingReportEndpointTests, TrackingReportIsolationTests |
| M-H | NumberingRegisterEndpointTests, NumberingRegisterIsolationTests |
| M-I | DocumentFlowEndpointTests, DocumentFlowIsolationTests |
| M-J | Lw14RouteHardeningTests |

Conventions: new files only in the allowed list; tests under `Lw14/` flat namespace; every export through the shared `ReportExportService`; views authorized inside the SQL before totals; no posting, no migration.
