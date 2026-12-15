# C34 gate drill local failure, diagnosis (2026-12-15)

Source-level only (no build, no PostgreSQL). Subject: owner-machine run of `origin/validation/r7-run-b` @ bbbd8be68 (chain 0076..0082), two failures in `SupplierInvoiceClearingGateDrillTests` (C34 applies / C34 refuses), `CompanyDatabaseException: The company database is not available.` at CompanyRuntime.cs:181 via `CommercialTestBase.ComposeAsync` (`PutSettingsAsync`).

## Verdict: (a) test defect. No production defect, no guard to change.

## Root cause
- The drill resolver is built with `CompanyScripts` = migrations <= 75, so the journal/checksum part of `CompanySchemaGate.EnsureCompatibleAsync` passes (the hypothesis "expected version = 0082" is wrong: the expected set comes from the scripts handed to the resolver).
- The failing step is `CompanyRuntimePrivileges.HasRequiredAccessAsync`: `Tables` is the STATIC privilege catalog of the compiled build, and it requires `to_regclass(table) IS NOT NULL` for EVERY catalog table. `false` becomes `RuntimeNotProvisioned`, and `CompanyDatabaseException` uses the same message for every code ("The company database is not available."), which hides the code.
- The drill's `OnCompanyProvisioned` creates one placeholder only: the 0076 register (`SIC.Table`). On Run A (0076 only) that is the single missing catalog table. On the chain tree the catalog also carries the tables of 0077 (report_design, version), 0078 (stock reservation, resolution request/resolution/item), 0079 (recurring template, run skip) and 0081 (fx rate source, kind, sourced rate, account classification), none of which exist in a 0075 database, so the access check fails.
- Column-level UPDATE entries (`ColumnUpdates`) for those tables need the columns to exist for `has_column_privilege`; a bare `placeholder integer` table would make PostgreSQL raise 42703, which `Map` turns into `Unavailable` (same message). Hence the columns come from `TrackingGateTestSupport.PlaceholderColumns` (it already handles `Since0072` tables with ColumnUpdates). 0080 and 0082 add no table.
- Other drills (`ExpiryCorrection*`, `Tracking*`, ...) already create placeholders for the later tables they need and are maintained by the chain patches through `CommercialAccountingTestTables.Since0072`; the C34 drill was the only one hard-coding "the register is the only later table", i.e. the staging assumes the chain ends at 0076.

## Evidence that Run A bytes passed
Cloud run 1797356719 (sha bbe2d590a, shard 4 of 8, `/root/hasm-cloud-validate/1797356719/results/shard-4.trx`): both `SupplierInvoiceClearingGateDrillTests.C34_*` tests `outcome="Passed"` (tree without 0077..0082, so only the register placeholder was needed). Consistent with the root cause.

## Fix (test only)
`docs/strategy/mig/final/company/r8-test-fixes/c34-gate-drill-placeholders.patch`: a unified diff against the delta-8 patched `SupplierInvoiceClearingRegisterCasesTests.cs` (`git apply --check` passes against this tree's identical copy). `OnCompanyProvisioned` now creates, for every table of `CommercialAccountingTestTables.Since0072` that does not yet exist, an empty placeholder with `PlaceholderColumns`. The chain patches already extend `Since0072`, so the drill follows future migrations; on Run A it creates exactly the old single placeholder. The test still proves what it proved (0076 refuses with an approved separate-mode supplier invoice, applies without); nothing in src, migrations or guards changes. The extra placeholders are never dropped, they do not touch the candidate (it only creates the register).

## Not verified
Patch not compiled or run (no dotnet / PostgreSQL permitted here). Needs one compile plus the two C34 tests on Run B bytes (via cloud-validate or the owner's local runner). Residual risk: a placeholder for a table that migration 0077+ columns of `ColumnUpdates` reference with columns absent from `PlaceholderColumns` (it takes them from the live catalog, so none expected). r8 consolidation (folding the patch into the hashed S6/test patches and the exact-hash owner authorization) is the lead's.
