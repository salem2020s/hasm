# perm-prereqs state (branch claude/perm-prereqs, decision D-639)
DONE: six catalogue-only codes (see D-639): company.migration.analyze (privileged, Company), company.reservations.{view,create,release} (ordinary, Warehouse), company.exchangerates.closing.approve (privileged by action, Company), company.backdatedposting.override (privileged, Company). Enum members Analyze, Release added. In NO preset, Company Administrator not widened (exclusion list PermPrereqCodes), nothing enforced.
TESTS: see the last section; PostgreSQL facts NOT RUN; hosted CI NOT VERIFIED.
NOT CREATED: FX run/approval/classification, Q-FX-006 codes, migration M4 codes, reservation override/consume, report-designer codes.
OPEN TRACKER ROWS: enforcement wiring of all six codes (listed in D-639).
NOTE for Cloud: draft system 0049 SQL inserts only the role-permission row (no permission-table row), so the catalogue code existing first does not conflict (checked by reading the draft header and insert; not executed).
TESTS RUN: Hasm.Infrastructure.Tests 5962 passed 0 failed 0 skipped (incl. new D-639 pin test; ExchangeRateUnitTests pin updated to include closing.approve); Hasm.Api.Tests 448 passed 0 failed 0 skipped. PostgreSQL facts NOT RUN. Hosted CI NOT VERIFIED.
