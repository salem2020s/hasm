# M-A DONE: document movement report (3.13 / REPORTING-REQUIREMENTS item 5)

Status: IMPLEMENTED: yes (code and tests, counts below). WIRED: not wired (Cloud-owned; see CLOUD-REQUESTS.md). OPERATIONAL: no (not claimed by Local).

## Delivered vs planned
P1 service (`DocumentReports/*`: `DocumentSnapshotVerifier`, `DocumentMovementModel` incl. pure calculator, `DocumentMovementService`, `DocumentMovementManagementService`), P2 documents and definitions, P3 endpoint `DocumentMovementEndpoints.cs` (`AddHasmDocumentMovementReport`, `MapDocumentMovementEndpoints(IEndpointRouteBuilder)`), P4 tests, P5 contract. All planned items delivered.

## Tests (real results seen)
- Unit `DocumentMovementUnitTests`: 8 passed / 8.
- PostgreSQL `DocumentMovementEndpointTests`: executed 7, passed 7, failed 0, skipped 0. `DocumentMovementIsolationTests`: executed 2, passed 2, failed 0, skipped 0.
Defects found and fixed during the run: test fixture used the commercial revision where the purchase price set needs the header revision; tamper statements violated hash-format check constraints (fixed to valid-looking hashes); endpoint silently accepted `columns`/`lang` for JSON reads (now `400 validation_failed`).

## ACTIVATION BOUNDARY
Permission used now: `company.commercialdocs.view` + `company.purchasing.view` / `company.sales.view` (per branch) for the read AND for the export (no export code exists): a TEMPORARY fail-closed boundary, not a permanent authorization of the export function. Proposed new code for Cloud/owner review: `company.documentreports.export` (resource: document reports; privileged: no; reason: separate the right to download complete datasets from the right to view; scope: branch). Routes remain functions only (unmapped) until Cloud/owner decide.

## NOT VERIFIED
Visual quality of the PDF/XLSX by a human. Behaviour with documents whose purchase line prices were sealed by a different snapshot version (only `purchase-pricing-snapshot-v1` exists). Origin/LW-M13 overlap (fetch denied, NEEDS N-0).

## Open questions
None blocking. Assumption D-048: purchase line verification by hash and net only (see contract).
