# LW-M14 integration assessment (T-ADM-003 step 1)

Base: origin/main e1da17897. Package head: origin/local/LW-M14 b0daaab89 (UNTRUSTED history; its content was reviewed and integrated).

## (a) Premise correction and diff check
- `origin/local/LW-M14` (b0daaab89) is ALREADY an ancestor of origin/main (merged via #817 Batch-2, with the Cloud fixes). `git diff origin/main...origin/local/LW-M14` is empty; a trial merge is therefore a no-op and was not made.
- Original package diff (per `docs/review-records/lw-m14-review.md`, independent Opus review, verdict request-changes, H-1 and M-1 since fixed): 87 files, all additions, no .sql/migration, no `.github/**`, `tools/**`, `scripts/**`, CLAUDE.md, Program.cs, PermissionCatalog or existing-test change. Allowed-list file (ASSIGNMENT-LW-M14.md on origin/docs/lw-m14-package) was NOT re-compared path by path here (reviewer did; NOT RE-VERIFIED by me).
- Remaining work is wiring only; this is the T-ADM-003 content.

## (b) What Cloud must wire (nothing is wired today; Program.cs has no LW-M14 call)
`src/backend/Hasm.Api/Program.cs` (193 lines): services block lines 54-99, maps from about line 174 to 188 (`app.MapHasmReportEndpoints();` is the last, line 188).
Services (insert after the named registration; after line 77 `AddHasmPrintApi`, 78 `AddHasmBankReconciliationApi`, 80 `AddHasmStockTracking`, 68 `AddHasmCommercial`, 63 `AddHasmReceivablesRead`):
- AddHasmDocumentMovementReport, AddHasmDailyTransactionReport (after AddHasmCommercial and the report exporter), AddHasmPrintSources (right after line 77), AddHasmCommercialPrintSource (defined in PrintStandardTemplateEndpoints.cs; after AddHasmPrintSources), AddHasmBankReconciliationReport (after 78 and 61), AddHasmAllocationRead (after 63), AddHasmTrackingReports (after 80), AddHasmNumberingRegister, AddHasmDocumentFlow (after 68).
Maps (after line 188): MapDocumentMovementEndpoints, MapDailyTransactionEndpoints, MapPrintStandardTemplateEndpoints, MapBankReconciliationReportEndpoints, MapAllocationReadEndpoints, MapTrackingReportEndpoints, MapNumberingRegisterEndpoints, MapDocumentFlowEndpoints (14 GET routes, see `docs/evidence/lw-m14/ENDPOINT-MATRIX-REQUEST.md`).
Other files:
- Endpoint matrices (protected-ish test files, `tests/integration/Hasm.Database.IntegrationTests/EndpointPermissionMatrixTests.cs`, `EndpointReadPermissionMatrixTests.cs`, `EndpointConstraintMatrixTests.cs`): add the 14 rows with anonymous 401, no-store, 400 validation_failed, 405 (re-read permission codes from service code).
- Registry: ALREADY raised (backend.yml lines 656-657: 18 classes / 53 facts, header 3633; counts from discovery, not yet executed on PostgreSQL: run via cloud-validate.sh).
- Error codes: ALREADY reconciled (messages.lwm14.ts, errorCodes.test.ts); re-run `npx vitest run src/errorCodes.test.ts` after wiring.
- Permission catalogue: BLOCKED on owner decision OWNER-2026-12-14-PENDING-LWM14-EXPORT-CODES (DP-01; codes company.documentreports.export, company.reconciliation.export, company.stocktracking.export, company.numbering.export, company.allocations.view, flow, print families). Do not wire until decided; existing view permissions are only a temporary fail-closed boundary. No PermissionCatalog edit and no migration are part of this assessment.
- Production composition registers only `purchase_order` (commercial print) and NoAllocatableDocumentTypes; surfaces empty otherwise by design.

## (c) Conflict forecast
- origin/claude/pkg-backup, pkg-lic, pkg-m2b, pkg-purch, pkg-stock: `git diff origin/main...` is empty (0 files each): no conflict.
- Wiring touches Program.cs (hot file for every later package) and the matrix tests; conflicts would come only from branches adding lines in the same Program.cs blocks; keep the wiring in one small commit and merge main first.

## (d) Review checklist for the later independent Opus review
1. Program.cs: exactly the 9 service + 8 map calls, order per WIRING-REQUEST, no other change; Lw14RouteHardeningTests still passes with the real host.
2. Owner export-code decision recorded before wiring; permission codes in the code equal the decision; each route denies without permission, anonymous 401, branch/company isolation, no-store.
3. Matrix rows complete for all 14 routes and equal to actual enforced permissions.
4. errorCodes.test.ts 22/22, no loosened entries; AR/EN translations.
5. PostgreSQL: 53 facts in 18 classes executed (skipped 0) via cloud-validate.sh; registry equal to execution.
6. No migration, SQL, protected file change beyond the authorised ones; read-only, no posting.
7. Known open follow-ups: backlog V-80..V-87 (3 reserve items, matches list absent, duplicated tracking SQL).

## Trial results (on origin/main e1da17897, which already contains the package)
- `dotnet build src/backend/Hasm.Api -c Release`: 0 errors, 107 warnings.
- `dotnet test tests/unit/Hasm.Infrastructure.Tests -c Release --filter FullyQualifiedName~Lw14`: Passed 144, Failed 0, Skipped 0.
- PostgreSQL facts (53) NOT RUN (not requested without wiring; would go through cloud-validate.sh). Frontend errorCodes test NOT RUN. Hosted CI NOT VERIFIED.
