# P1 results: operational reports endpoints (3.23 a, b)

Delivered: `Hasm.Api/Company/OperationalReportEndpoints.cs` (3 GET routes + `Lw6ReportSetup`), `Reporting/OperationalReportDefinitions.cs`, 2 PG classes, `Lw6ReportTestSupport.cs`, contract update. Build: 0 errors (Api project and the PG test project build inside the runner).

PostgreSQL (real HTTP, real posted data and sealed snapshots): `OperationalReportEndpointTests` 5/5 and `OperationalTaxReportEndpointTests` 3/3 passed, 0 failed, 0 skipped (TRX total 8). First run green; no production defect found.

Rules asserted: 401 / 409 company_not_selected / 403 before 400 / unknown parameter 400 `invalid_request` (including `companyId`) / date and format validation; screen equals the engine; branch viewer sees only the granted branch and is refused another branch; cost-centre-only viewer refused the branch summary and sees only the granted centre; view is not export (403 for csv, xlsx, pdf, no audit record); export equals the screen figure by figure; one audited export per delivered file; tax: engine permissions (tax view + document view), branch-limited document view, tampered snapshot excluded and its id listed on screen but only a count in exports.

Mutation check: see PG-RUNS.md (permission-first rule).

Accounting references (no rule invented): L-1 books (`docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md`); figures are the audited engines' own.
Hunks outside new files: `Program.cs` +2 lines (`builder.Services.AddHasmReportEndpoints();`, `app.MapHasmReportEndpoints();`). `ReportModel.cs` NOT changed (NEEDS N-1).
