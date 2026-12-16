# P-RPT progress (LOCAL EVIDENCE)

- M-RPT-03 DONE (proof, no source change): `ReportDesignService.RunAsync/GetAsync/ListAsync` already decide as the B2 `ReportDesignRunGuard` restates; MasterReportAuthorizationFlowTests (7) compare both and assert the producer is not reached on refusal.
- M-RPT-04 DONE: `MasterReportPortableService.ExportAsync/ImportAsync/ImportAsNewVersionAsync` (service-boundary only; package refused before any write; imported design private AND disabled). MasterReportPortableServiceTests (6).
- M-RPT-05 DONE: `CompareAsync` through the authorized `GetAsync`; hidden/unknown/foreign are one `design_not_found`.
- M-RPT-06 DONE: `ReportDesignValidator` now runs the B2 `FormulaAnalyzer` and names a reference cycle (self reference included) `formula_cycle` on the real save and run paths; grammar unchanged (forward acyclic reference still refused), budget and money domains unchanged. MasterReportFormulaFlowTests (8).
- M-RPT-07 DONE: `MasterReportExportService` (authorized single run, B2 neutral grid for csv/xlsx only, AR/EN label resolution, row-limit refusal, existing export contract through `IReportDocumentExporter`). The real `ReportExportService` needs a database, so tests use a recording exporter over the real CSV renderer. MasterReportExportFlowTests (7).
  - Finding: B2 `ReportExportModel.Build` refuses `LocalizedText` cells (the engine's bilingual "Total" label) as `export_cell_type_unsupported`; the new service resolves them to the requested language before building the grid. Cloud may want the model itself to accept `LocalizedText` (file outside this admission).
- M-RPT-01/02: blocked N-1 (0077 not authorized on the development base).
- Reporting namespace: 206 passed, 0 skipped.
