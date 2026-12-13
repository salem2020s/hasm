# LW-46 metrics

* Wall-clock start/end: not recorded by me (`date` is not allowed in the sandbox); Cloud measures from commits and the console.
* API tokens in/out, cost, console turns: not visible to me; see the console output.
* Base: `.local-worker/BASE_SHA`; branch `local/LW-46`.

## Commands run and results
| Command | Result |
|---|---|
| `dotnet build src/backend/Hasm.Admin/Hasm.Admin.csproj --no-restore` | Build succeeded, 0 warnings, 0 errors (after owner-run restore) |
| `dotnet test tests/unit/Hasm.Infrastructure.Tests ... --filter AuditExportCommandsTests\|AuditRetentionReportTests` | 36 passed, 0 failed |
| `dotnet test tests/unit/Hasm.Infrastructure.Tests` (whole project) | 4518 passed, 2 failed, 4520 total |
| `dotnet build tests/integration/Hasm.Database.IntegrationTests --no-restore` (after a second owner-run restore) | Build succeeded, 0 errors (230 pre-existing warnings); `AuditExportDatabaseTests` compiles but was NOT run |

The 2 failures are both pre-existing tests that conflict with the new wiring by design and that I may not edit (see NEEDS.md): `PrivilegeRoutingTests.Every_command_of_the_admin_tool_is_classified...` (N1: five commands need entries in `ApprovalRouting.AdminCommands`) and `AuditExportTests.Export_verifier_never_touches_a_database_or_the_filesystem_and_is_not_wired_into_production` (N3).

## Deliverables
1. audit-export: complete (unit-tested through `AuditExportCommands`; PostgreSQL source not run locally).
2. audit-export-verify: complete.
3. audit-retention-report / audit-retention-preview: complete, no deletion path, no migration.
4. audit-copy: complete.
5. Tests: unit complete (36 new tests in total across `AuditExportCommandsTests` and `AuditRetentionReportTests`, source scans included); PostgreSQL tests written, not compiled or run.
6. Docs: PHASE-4.6.md section "S3b/S4 implementation notes", tracker row, Admin usage text.

## PostgreSQL tests written, NOT run (for Cloud to register)
`Hasm.Database.IntegrationTests.AuditExportDatabaseTests`: 5 tests (`[PostgresFact]`).

## Defects found and fixed during development
* Test helper method `File` shadowed `System.IO.File` (compile error), fixed.
* My byte-tamper test wrongly included the informational manifest `exportedAt` stamp (not covered by any hash/MAC by the existing format); test now excludes it. Noted as a design observation: `exportedAt` is unauthenticated.

## Owner interventions
1. `dotnet restore` (no network for me).
2. Commit trailer: the hook hard-denied any commit message containing the Co-Authored-By trailer, so commits carry no trailer.

## Known gaps
N1, N3 in NEEDS.md; integration tests uncompiled; limits listed in the PHASE-4.6.md notes.

## Correction note (2026-12-13, Cloud integration `claude/lw-46-integration`; the author's text above is unchanged)
* Deliverable 5 says the PostgreSQL tests were "written, not compiled or run", and "Known gaps" says "integration tests uncompiled". The commands table above is correct: `AuditExportDatabaseTests` COMPILED (integration project build succeeded) and was NOT run. The Cloud integration rebuilt the integration project with the class; it is still not run by the author or the integrator (the lead runs it through `scripts/test-pg/cloud-validate.sh`).
* The 2 unit failures listed above are fixed in the integration branch (ApprovalRouting classification and the exact-caller-list rewrite of the inert-state test), not by the author.
