# P-RPT progress

## M2-RPT-05 DONE (LOCAL EVIDENCE)
- File: tests/integration/Hasm.Database.IntegrationTests/Reporting/Master2ReportDesignerAuthorizationPgTests.cs (8 facts counted from source A01..A08).
- Command: `bash scripts/test-pg/local-pg-test.sh --class Master2ReportDesignerAuthorizationPgTests --expect Master2ReportDesignerAuthorizationPgTests=8`; result executed 8, passed 8, skipped 0, failed 0.
- Real: SqlReportDesignStore via the runtime role, ReportDesignService, MasterReportExportService, ReportExportService with real company audit, CSV/XLSX/PDF renderers. Labelled test producer with read counter (N-24).
- Covered: hidden private design, no run permission, disabled design, foreign company, unsupported format/filter: all refuse with zero producer reads; CSV (en/ar, exact decimals, neutralised cell), XLSX, PDF produced from one run per export, export audit rows counted.
- Not asserted: designer audit rows (ids 1114..1117 unallocated, N-14). No production file edited. No mutation proof was run (verification slice over existing guards; the zero-read assertions are the guard evidence).

## M2-RPT-06 PENDING owner go (N-25)
