# n2b P-RPT progress (LOCAL EVIDENCE)
Commit 56ae4f96a. `Hasm.Infrastructure.Tests.Reporting` namespace: 160 passed, 0 skipped, 0 failed.

- RPT-1 ReportDesignDiff: deterministic ordered change list; identical bodies give an empty diff.
- RPT-2 ReportDesignPackage: {"body","bodySha256","packageSchemaVersion":1}; codes package_too_large, package_invalid_json, package_unknown_property, package_missing_property, package_schema_version_unsupported, package_hash_mismatch, package_body_invalid; duplicate properties refused; returns a validated body only.
- RPT-3 ReportExportModel: text starting with = + - @ tab CR gets a leading single quote (export grid only); export_too_many_rows above ReportDesignEngine.DefaultMaxRows; decimals stay exact.
- RPT-4 ReportDesignRunGuard AUDIT: ReportDesignService.RunAsync already holds the run permission, scopes by company, hides private designs behind the same design_not_found, refuses disabled designs and enforces filters (design_filter_required). No real gap found; the guard only restates the same order and codes and is covered by tests. No change to the service.
- RPT-5 FormulaAnalyzer: codes formula_cycle, formula_duplicate_name, formula_too_complex, formula_too_deep; name-sorted Kahn order so results do not depend on declaration order; no I/O types (grep-assert).
