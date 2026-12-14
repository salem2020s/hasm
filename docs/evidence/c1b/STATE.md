# C1b state (LW-M14 wiring, branch claude/c1b-lwm14-wiring)
DONE (decision D-636 in docs/DECISIONS.md):
- Catalogue-only codes: company.documentreports.export (Branch, ordinary), company.numbering.export (Company, ordinary), company.allocations.view (Branch, ordinary), company.reconciliation.export (privileged), company.stocktracking.export (privileged, Company scope). In no preset.
- Program.cs: 9 services + 8 maps (14 GET routes). Routes keep their temporary view permissions.
- EndpointReadPermissionMatrixTests: Query rows for movement and daily-transactions (they validate before authorizing), plus a discovery assertion for the 14 routes. The permission and constraint matrices cover mutating routes only: no row needed (all 14 are GET).
- Tests run: dotnet build Hasm.slnx Release 0 errors; Hasm.Infrastructure.Tests 5908 passed 0 failed 0 skipped; Hasm.Api.Tests 444 passed 0 failed 0 skipped; vitest errorCodes.test.ts 22/22.
NOT RUN: 53 LW-M14 PostgreSQL facts, EndpointReadPermissionMatrixTests and other Hasm.Database.IntegrationTests (PostgreSQL; later lead step via scripts/test-pg/cloud-validate.sh). Hosted CI NOT VERIFIED.
