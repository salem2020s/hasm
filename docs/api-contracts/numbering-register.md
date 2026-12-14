# Document numbering register and continuity report (Phase 3.2, LW-M14 M-H)

Status: IMPLEMENTED as functions; NOT WIRED (Cloud calls `AddHasmNumberingRegister()` after the ledger setup and `MapNumberingRegisterEndpoints()`); NOT OPERATIONAL.

READ ONLY over the number issue register (the runtime role may SELECT it). Nothing is written or repaired; `NumberingService` is untouched. Authorization: `company.numbering.view` (existing code, company scope; no branch narrowing is invented), checked before validation (403 precedes 400). Company only from the session; `Cache-Control: no-store`; unknown or repeated parameters are `400 validation_failed` naming the field. Exports (csv, xlsx, pdf; `format`, `columns`, `lang`) go through the shared audited exporter.

## GET /api/v1/company/numbering-register
Query: `docType`, `branchId`, `fiscalYearId`, `state=issued|voided|all` (default all), `offset`, `limit` (1..200, default 50), `format`.
Rows (total order: document type, branch, fiscal year, value): `id`, `docType`, `number`, `value`, `branchId`, `fiscalYearId` (null when the numbering rule does not use that scope), `documentId`, `issuedAtUtc`, `issuedBy`, `state`, `voidedAtUtc`, `voidedBy`, `voidReason`. Users are ids only. An export returns every matching row (more than 50 000 is `409 export_too_large`).

## GET /api/v1/company/numbering-register/summary
Query: `docType`, `branchId`, `fiscalYearId`, `format`. One group per counter scope (document type, branch, fiscal year as the rule scopes it):
`issued` (every number ever issued, voided included), `voided`, `minValue`, `maxValue`, `firstValueIsOne`, `missingCount`, `missingValues`, `missingTruncated`, `perBranch`, `perFiscalYear` (the current rule flags, null for a type that is not a built-in numbering type).
- `missingValues` are the integers between `minValue` and `maxValue` that have NO row. A voided number keeps its row and counts as present (it is never reused).
- `missingCount` is arithmetic (`max - min + 1 - distinct values`), exact even for huge holes. `missingValues` lists at most 1000 values; `missingTruncated: true` when it was cut. A range is never materialized beyond the cap.
- Values below `minValue` are NOT counted as missing; `firstValueIsOne` states whether the sequence starts at 1. Facts only: no accounting rule, no repair.
- The state filter is not applied to the summary (voided numbers must stay present).

## What is verified
The product paths cannot create a gap (the counter and the register are guarded by PostgreSQL), so on real data `missingValues` is empty; gap detection is verified by a pure function against an independent brute-force oracle (300 random sets, the cap and a 10^12 hole). A real manufactured gap in PostgreSQL is NOT tested (writing to the register outside the product paths is not done).

## Errors
`401`; `403 forbidden`; `400 validation_failed {fields}`; `409 export_too_large`.

## ACTIVATION BOUNDARY
Permission used now: `company.numbering.view` (temporary fail-closed boundary, also for exports). Proposed for Cloud/owner review: `company.numbering.export` (not privileged, company scope). Routes stay functions only until the decision.
