# LW-M19 PERMISSION-NOTES

- UPDATE (R-1, refresh 2026-12-15): the analysis boundary is now the FINAL catalogue code `company.migration.analyze` (D-639; privileged, in no preset, enforcement wiring is Cloud's). The text below about a temporary `company.imports.approve` is superseded.
- M-A analysis route: temporary boundary `company.imports.approve` (company scope), fail closed. [SUPERSEDED] Proposed (not applied): `company.migration.analyze`, dedicated PRIVILEGED preset `migration-analyst` assigned to nobody (design `docs/PHASE-3.27-M2B-DESIGN.md` OQ-2 option a). The 0049 SQL and its hash are Cloud's (draft `docs/owner-requests/3.27-M2B-0049_system_migration_analysis_access.sql.draft`); Local found nothing missing in it and wrote no MIGRATION-REQUEST for M-A.
