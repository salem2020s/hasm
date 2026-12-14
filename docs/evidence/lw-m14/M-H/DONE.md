# M-H DONE: numbering register and continuity report

## Statuses
- IMPLEMENTED: yes (counts below). WIRED: not wired. OPERATIONAL: no (not claimed by Local).

## Delivered
- `NumberingRegister/`: `NumberingRegisterService` (list + summary, one snapshot, pure `NumberGaps`), `NumberingRegisterManagementService` (`company.numbering.view`), `NumberingRegisterDocuments` (+ `NumberingRegisterReportDefinitions`, separate list).
- `Hasm.Api/Company/NumberingRegisterEndpoints.cs`: `AddHasmNumberingRegister()`, `MapNumberingRegisterEndpoints()` (`GET ""`, `GET /summary`).
- Contract `docs/api-contracts/numbering-register.md`.

## Defects found and fixed in my own code
- the register `id` is a bigint (not a uuid); `year` cannot be an implicit SQL alias. Both found by the PG run.

## Tests (executed, seen)
- Unit `NumberingRegisterUnitTests` 3/3 passed (independent oracle, 300 random sets).
- PostgreSQL `NumberingRegisterEndpointTests` 2/2 and `NumberingRegisterIsolationTests` 1/1: executed == expected == passed, 0 failed, 0 skipped. Covered: numbers issued by approving real sales documents in two branches/two types, one voided through the real cancel path; list, filters, state, paging, voided reason; summary counts voided as present; csv/xlsx/pdf; 401/403-before-400; field-named 400s; isolation; hostile input; 405; reads write nothing.

## ACTIVATION BOUNDARY
Permission now: `company.numbering.view` (temporary fail-closed boundary). Proposed: `company.numbering.export` (not privileged, company scope). Routes remain functions only until Cloud/owner decide.

## NOT VERIFIED
A real gap in PostgreSQL (cannot be produced through product paths; covered by the oracle only).
