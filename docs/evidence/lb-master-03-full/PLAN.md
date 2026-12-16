# PLAN - lb-master-03-full

Base: b83fc1f6c (pin 9b9a8a9ba). New regular files only; no existing-file edits; no wiring/registration.

| Phase | Paths | Approach |
|---|---|---|
| P-B-1 | Receivables/Stock/ChequeAndAggregation ReportDefinitions.cs, ExtraReportDefinitionsTests.cs | `ExtraReportEntry` (definition + explicit availability). Real codes only; empty string = no registered code (never substituted). Not added to ReportDefinitionCatalog. |
| P-B-2 | ReportDiscoveryService.cs + unit + PG test | Read-only discovery over the entries (+ ledger family) with existing permission semantics (AlsoAllowedAsync). |
| P-B-3 | PrintSampleData.cs, PrintPreviewService.cs, unit | Synthetic preview, mark on every page, refuse if unmarkable. |
| P-B-4 | ChequePrintSource.cs + unit + PG test | Via ChequeReadService.GetAsync, IsFinal=false. |
| P-B-6 | OperationalAlertEvaluator.cs, OperationalAlertSnapshots.cs + unit | Pure advisory evaluator, explicit thresholds. |

Cloud requests (not done here): catalog family registration, discovery route/DI, cheque source registration, PG expected-count registry entries, print contract update.
