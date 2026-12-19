# P-RPT (N2) progress (LOCAL EVIDENCE)

## Gap list: `IReportDesignStore` / `InMemoryReportDesignStore` versus the 0077 candidate (docs/strategy/mig/final/company/0077_company_report_designer.sql.candidate)

| 0077 rule | before | now |
|---|---|---|
| A1 a version only on an ENABLED design | GAP (a disabled design took versions) | fixed: `AddVersionAsync` answers `design_disabled` (Conflict) |
| A3 body JSON object, 2..65536 octets, schema_version 1 | GAP (no check) | fixed: `ReportDesignStoreRuleViolationException` (`body_json_object`, `body_2_to_65536_octets`, `schema_version_1`) |
| body hash = SHA-256(UTF-8 body), 64 lower-case hex | GAP | fixed (`body_hash_is_sha256_of_body`) |
| names trimmed 1..120, base definition 1..200 | GAP | fixed (`names_trimmed_1_120_base_1_200`) |
| versions contiguous from 1, header current = highest | held by construction | proven by test incl. 12-way parallel race |
| versions immutable | held (snapshots; `TamperBody` stays a test-only hook) | proven |
| owner, base definition, creation never change | base definition: GAP | fixed (`owner_base_definition_never_change`) |
| names change only with a new version (A2) | held (visibility/disabled never touch names) | proven |
| never deleted | no delete method | explicit `Delete` that throws `never_deleted` (parity with the delete trigger) |
| revision + version start at 1 | held | proven |
| deferred header/version agreement (A4) | held by construction | n/a for the in-memory store |

No finding needs Cloud (parity fixes are in the in-memory store only). The port `IReportDesignStore` is unchanged, so the future SQL store (N2-T3, PENDING-CLOUD) maps the `ReportDesignStoreRules` names to the trigger exceptions.

## Tests
`FullyQualifiedName~Tests.Reporting` = 79 passed (ReportDesignStoreVersioningTests, ReportDesignerFormulaSafetyTests incl. a 3000-input seeded fuzz and a source scan for file/network/process/reflection APIs, ReportDesignExportTests over the existing renderers, read-only). Existing `ReportDesign*|ReportExport*|Xlsx*` filter = 202 passed, 0 failed (no regression from the parity fixes).

Mutation proofs (applied together, then reverted; 4 failed, 75 passed): disabled check removed -> `A_disabled_design_takes_no_new_version...`, `A_rejected_version_leaves...`; hash check removed -> `Body_hash_must_be_the_sha256_of_the_body`; `FormulaLimits.MaxNodes` 120 -> 1200 -> `Node_limit_is_120`.

Decision: `ReportProducers.cs` and `Formula.cs` needed no change (limits and closed grammar already exist: 500 chars, depth 16, 120 nodes, 28 literal digits, no strings/members); only the proofs were added. Export is the existing `ReportDesignExport.ToDocument` over the existing CSV/XLSX renderers (formula-injection neutralisation is the renderers' own).
