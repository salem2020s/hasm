# P-RPT progress (LOCAL EVIDENCE)

- M-RPT-03 DONE (proof, no source change): `ReportDesignService.RunAsync/GetAsync/ListAsync` already decide as the B2 `ReportDesignRunGuard` restates; MasterReportAuthorizationFlowTests (7) compare both and assert the producer is not reached on refusal.
- M-RPT-04 DONE: `MasterReportPortableService.ExportAsync/ImportAsync/ImportAsNewVersionAsync` (service-boundary only; package refused before any write; imported design private AND disabled). Tests: MasterReportPortableServiceTests.
- M-RPT-05 DONE: `CompareAsync` through the authorized `GetAsync`; hidden/unknown/foreign are one `design_not_found`.
- M-RPT-01/02: blocked N-1 (0077 not authorized on the development base).
