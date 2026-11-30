# Independent review record

* **Pull request:** #332 (Phase 3.13 S3h sub-slice 1; confirmation review of the fix for H-1 of PR-332-review-S3h-1-delta.md, on the full diff against `origin/main`)
* **Head SHA reviewed (full 40 characters):** d262a437946bd78ed17ec2371415b08010753c20
* **Reviewer context:** separate agent (independent reviewer subagent, own detached worktree at the origin tip, not the author's context); model family Claude Opus (claude-opus-5-5); prompt: confirm H-1 fixed with unchanged test strength via mutation, no other test references the old registry expression, run Infrastructure unit tests and the API ProductionGate tests, report hosted check-runs.
* **Scope read:** full `git diff origin/main...HEAD` (23 files: CommercialEndpoints.cs, CommercialComposition.cs, CommercialDocumentModel.cs, CommercialDocumentService.cs, CommercialDocumentService.Sources.cs, PhysicalEventReader.cs, backend.yml expected count 2086 -> 2098, docs, unit and integration tests); commit d262a437 in detail; grep of tests/ for `CommercialDocumentTypeRegistry([`, for source-text assertions on CommercialEndpoints.cs and for host registry replacements.
* **Checks run (commands and results):** see the list below (all executed by this reviewer).
  * `bash scripts/session/disk-guard.sh ensure 15`: 52 GB free.
  * `dotnet test tests/unit/Hasm.Infrastructure.Tests`: Passed 2269, Failed 0, Skipped 0.
  * `dotnet test tests/integration/Hasm.Api.Tests --filter ProductionGate` (no PostgreSQL): Passed 6, Failed 0.
  * Mutation: CommercialEndpoints.cs registry role changed `PhysicalRole.None` -> `PhysicalRole.ExecutesAlways`; PurchaseFoundationUnitTests.Production_is_inert... and ExecutionIntegritySchemaDerivationTests.Activation_condition... both FAILED (2 failed / 20); mutation reverted, worktree clean.
  * grep: the only source-text assertions on the production registry (PurchaseFoundationUnitTests.cs:119, ExecutionIntegritySchemaDerivationTests.cs:118) both carry the new full expression; every host registry replacement in integration tests (PlanExecutionDisabled, EndpointPermissionMatrix, ApiInputHardening, ShortClose, EndpointConstraintMatrixPart2, CrossModuleScenario) declares a role, so the start-up composition check will not refuse them.
  * `gh api .../commits/d262a437.../check-runs`: ci-guard, dependency-scan, docs-traceability, guard-selftest, secret-scan success; backend-build-test, postgres-integration, e2e-fullstack in_progress at review time (paired path-filter "skipped" entries also present). PR mergeable=true (state unstable while checks run).
* **Findings:** H-1 fixed in d262a437; one new Low (L-1); no Critical, High or Medium.
  * H-1 (previous record): FIXED in d262a437. The assertion matches the full new expression (strength unchanged: still an exact-substring check of the production composition, and it fails on a role mutation).
  * Low L-1, PurchaseOrderActivationTests.cs:28: the `ProductionLike` registry is `new CommercialDocumentTypeRegistry([PurchaseDocumentTypes.PurchaseOrder])` without the explicit role-0 declaration, so it no longer mirrors the production shape exactly. Behaviour is identical (RoleOf returns None; the services are constructed directly, no host start-up check), so no test fails. Follow-up: add `null, null, [(PurchaseDocumentTypes.PurchaseOrder, PhysicalRole.None)]` in a later slice.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** PostgreSQL integration tests (2098 expected) and e2e were not run locally (port 5432 forbidden; isolated 5433 cluster not used); hosted backend-build-test, postgres-integration and e2e-fullstack were still in progress on this SHA and must be green (verify-head) before merge.
* **Verdict:** approve
