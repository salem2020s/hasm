# Contract: opening-data control-account analysis (LW-M19 M-A, T-MIG-001, Phase 3.27 M2b)

Status: IMPLEMENTED as functions only (`MigrationAnalysisRunner`, readers in `Hasm.Infrastructure/DataMigration/Reader`, endpoint class `Hasm.Api/LocalWork/MigrationAnalysisEndpoints.cs`). NOT WIRED, NOT OPERATIONAL. Design: `docs/PHASE-3.27-M2B-DESIGN.md` revision 3 (option C, register-bound set). Read-only: nothing is written, applied or posted; `applyAuthorized` is always false.

## POST /api/v1/company/data-migration/analysis?cutover=yyyy-MM-dd
`multipart/form-data` with optional file parts `trialBalance`, `receivables`, `payables`, `stock` (canonical v1 templates, CSV or XLSX, `docs/api-contracts/data-migration-templates.md`); any other part is 400 `invalid_request` field `parts`. `Cache-Control: no-store`.
Order of checks: 401 -> 409 `company_not_selected` -> 403 `forbidden` (temporary boundary `company.imports.approve`, company scope; BEFORE any input is read) -> 400 `invalid_request` (unknown query key, malformed `cutover`, not multipart, unknown part) -> the runner: 409 `migration_analysis_not_enabled` (gate default OFF) -> 409 `migration_context_not_available` (no company context source exists yet) -> analysis.
Answer 200: `{ passed, applyAuthorized:false, planHash, evidenceDigest, files:[{template, sha256}], issues:[{template, code, row, field, detail}], partyTotals:[{kind, account, party, currency, lines, fileFc, fileBase}] }`. `planHash` and `evidenceDigest` exist ONLY when `passed` is true; any finding (existing M2a codes or the M2b codes of design section 3) makes `passed` false. File content is never returned.
In production today the answer is always 409 (gate off); the contract of the 200 body is therefore NOT VERIFIED against a live server.
