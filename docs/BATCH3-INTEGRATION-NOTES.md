# Batch 3 migrations: integration notes (branch `batch/3-migrations`)

Local integration branch (no PR, no hosted CI). Base: `origin/main` fe6b18ec. Merge commits (no rebase), in dependency order:

| Order | Branch | Head merged | Migrations |
|---|---|---|---|
| 1 | feature/3.14-pa7-local | 8358db2e | system 0046_cash_approver_preset |
| 2 | feature/4.1-s5-s6-local (stacked on 3.14) | 0b1f4394 | system 0047_security_notice, 0048_emergency_flag |
| 3 | feature/3.15-s5-local | f310483e | company 0067_company_receipt_valuation |
| 4 | feature/3.16-sales-local (stacked on 3.15 S5) | 84ae721f | company 0068_company_sales_foundation |
| 5 | feature/3.17-r3-local | f790919b | company 0069_company_due_date_seal, 0070_company_allocation_records |
| 6 | feature/3.19-register-local | a34d62e3 | company 0071_company_cheque_register |

Numbers are contiguous: system 0045 (main) then 0046-0048; company 0066 (main) then 0067-0071. 0072-0075 and the 3.15 S6-S10 stack are NOT included.

## SQL bytes (sha256sum of the files in this tree, all equal to the authorized hashes)
0046 a92baf0b...8a6b, 0047 4641a08a...0a55, 0048 8f62eb0f...57b2, 0067 19274410...bc04, 0068 a45738af...10bb, 0069 44105895...0a36, 0070 c8254d53...44ba, 0071 8a70d4ea...e62d. No authorized SQL byte was changed by a merge resolution.

## Conflict resolutions (non-SQL, routine)
* `CompanySchemaTests` pinned version lists: system 1..48, company 1..71.
* `AccessModelTests` company-administrator permission set: both exclusions kept (`cashApproverOnly` of 3.14 and `noPresetSales` of 3.16).
* `CompanySchema.cs` map union: ReceiptValuation, SalesFoundation, DueDateSeal, AllocationRecord, ChequeRegister.
* `CompanyRuntimePrivileges.cs` and `docs/DECISIONS.md`: union of both sides.
* Audit event code collision: `SalesAuditEvents.HeaderSaved` and `ChequeAuditEvents.Registered` were both 2500. Sales keeps its documented block 2500-2599 (PHASE-3.16 Q-S12); cheque events moved to 2600-2602 (no SQL, no persisted data, so no authorization effect). The lead owns the audit register entry.
* Pins raised only: approved company tables (+ allocation record, cheque, cheque transition, cheque policy version) and the UPDATE-granted table list (+ cheque).

## Protected changes A and B: owner-authorized, present in the tree
The owner authorized, by direct session message of 2026-12-11 (patches at `origin/docs/protected-diffs-batch3` @ 961b8a21), protected change A (the 0046 `ApprovedTriggerSwitches` entry, bound to sha256 a92baf0b...8a6b and the triggers `t_359332ac/r_d3408f58`, `t_3e3d4119/r_2601e368`) and protected change B (the 0048 `MigrationGuardTests` pg_has_role pin). Both arrived in this tree through the merged feature branches; the tree now carries exactly the authorized bytes: A with the refreshed wording of 961b8a21 (verified byte-identical to origin/main plus the patch) and B unchanged (verified byte-identical to origin/main plus the patch). `MigrationTriggerSwitchAllowlistTests` (not protected) carries the matching count (29) and entry.
Patch C: the reduced 8-step subset of the owner-authorized Patch C (generator `--check` steps for system 0046-0048 and company 0067-0071, `docs/protected-diffs/generator-check-steps-batch3-8.patch`) IS APPLIED to `.github/workflows/backend.yml` (additive steps only); the owner-applied `ci-change-approved` label on the batch PR covers exactly this reduced subset (the 0073/0075 steps go with their own batch). `git apply --check` passes; all eight generators pass `--check` locally.

## errorcodes-parity (fixed, nothing weakened)
Reach was checked in `src/backend/Hasm.Api`: only `CommercialDocumentService` is wired (CommercialEndpoints); no Cheques/, Receivables/ or Sales/SalesDocument*Service class is referenced by any endpoint.
* (a) Texts for codes of the WIRED CommercialDocumentService (reachable by a client only once a sales type is registered; production registers only `purchase_order`, and the sales gate refuses first with 403): bilingual texts added to `messages.commercial.ts` (keys `commdoc.error.*`): `customer_required` (thrown by the generic commercial service when a sales document names a non-customer party) and `credit_limit_outcome_unsupported` (approval of a credit sales document, seam outcome other than NotEvaluated).
* (b) Not client-reachable yet (inert, no endpoint), reviewed INTERNAL reasons in `errorCodes.test.ts`:
  * Cheques/ (Phase 3.19): accounts_not_distinct, cheque_not_found, endorsement_not_supported, illegal_transition, policy_activation_not_authorized.
  * Receivables/ (Phase 3.17): ageing_buckets_invalid, allocation_already_answered, allocation_approver_not_independent, allocation_currency_mismatch, allocation_direction_mismatch, allocation_not_found, allocation_party_mismatch, allocation_request_not_found, allocation_unallocation_exceeds_remaining, allocation_unallocation_request_not_found, allocation_voucher_party_missing, currency_unknown.
  * Sales/SalesDocument*Service (Phase 3.16): sales_document_not_found, sales_type_not_registered, representative_inactive_or_unknown.
  * Plus ten superset-only literals in NOT_A_CLIENT_CODE: before_issue_date, duplicate_cheque, allocation_document_not_found, allocation_document_type_not_a_source, allocation_document_type_not_a_target, allocation_document_type_not_classified, allocation_source_not_found, nothing_open, customer_reference_invalid, representative_invalid.
* The mechanism was extended in the same way as for earlier inert engines: new internal areas (`Cheques/`, `Receivables/`, `Sales/SalesDocument(Management)?Service.cs`) and the service class names in the API tripwire, so wiring any of them into Hasm.Api fails the test until its codes are translated.

## Codex contract list (for the lead; docs/COORDINATION.md not edited)
When an endpoint is added for any of these services, the frontend owner must add AR/EN catalog texts for every (b) code above and remove its INTERNAL entry (the stale check enforces removal): cheque register and policy endpoints (Phase 3.19), allocation request/approval/un-allocation and ageing/open-item endpoints (Phase 3.17), sales document endpoints and sales type registration (Phase 3.16). Also (a) texts exist now but no screen shows them in a sales flow yet.

## Inactive / fail-closed
No registration of sales types, no preset grants for sales/cheque/allocation, cheque policy empty (disabled), allocation not wired: unchanged from the branches.

## Local validation
See the batch report: local-ci.sh docs-traceability, ci-guard, secret-scan, guard-selftest pass; errorcodes-parity fixed (apps/web vitest 2849/2849, check-qa OK, web typecheck clean); backend-build-test: Hasm.Infrastructure.Tests 3621/3621 after the pin fixes, Hasm.Api.Tests 397/397; targeted PostgreSQL run via run-isolated.sh on classes AllocationRecord, ChequeRegister, DueDateSeal, ReceiptValuation, S5S6DraftMigration, SalesFoundation, SalesGate, SalesSkeleton, SalesCreditLimitSeam, CashPresetRoles, MigrationGuardPostCheck, PlanExecutionMigrationCompatibility: 64/64 passed (subset, not the full registry run). Frontend, e2e, desktop and hosted-only checks were not run.

## 0048 emergency-flag MAC (D-575, branch feature/4.1-emergency-mac)
* C# only; the 0048 SQL (sha256 8f62eb0f...57b2) is unchanged. The user-row tag now covers `is_emergency` (appended only when true; existing tags unchanged, golden-vector pinned). `UserRow.Columns` selects the flag, so code reading user rows REQUIRES system migration 0048 applied: it cannot integrate without 0048.
* Registry bookkeeping (DP-02, raise-only, done on this branch at the lead's instruction): `"EmergencyFlagIntegrityTests": 5, "EmergencyExclusionAdminToolTests": 3` added (the latter adopted from the independent review, L2), header total 3015 -> 3023 (sum of the registry recomputed: 513 classes, 3023). No existing class count changes. Note: `S5S6DraftMigrationTests` (already on batch/3) has no registry line either; not added here.
* Local results (2026-12-11, this branch): Hasm.Infrastructure.Tests 3626/3626 (5 new in `UserRowEmergencyMacTests`); run-isolated.sh PostgreSQL filter EmergencyFlagIntegrity, UserIntegrity, IdentityAnchor, SecondAdministratorBootstrap, ApprovalFramework, S5S6DraftMigration: 77 passed in the first run with 2 test-only defects in the new class, fixed, then EmergencyFlagIntegrityTests 5/5. Mutations (each killed): false encoded explicitly, tag ignores the flag, report digest ignores the flag, flag trusted from an unverified row (unit); bulk tagging blesses the flag, approval framework ignores the flag (PostgreSQL). Not run: the full PostgreSQL registry, Hasm.Api.Tests, hosted CI; no dedicated test for the OperatorMfaProof and SecondAdministratorBootstrap emergency exclusion (code review only). Independent review pending.

## Update 2026-12-11 (review request-changes round; head recorded in the report)
* H-1: every stale company pin raised to 71 (journal counts, Applied lists, version filters, extra-probe scripts renamed 0072); the pre-migration drills create the new tables as placeholders; preset role counts 12/13; identity user-table column (0048); the audit-table foreign key of 0047 handled in the three tests that truncate/drop the audit event table (constraint dropped first, disposable database only); cash transfer preset holder test now names the Cash Approver; N18 restore re-print entries for the 0071 CHECK of the transition log and the policy versions (each named, not a broad filter).
* Full PostgreSQL suite via `scripts/test-pg/run-isolated.sh` (isolated cluster, one run, 7813 s): 3150 executed, 3148 passed, 2 failed (the two tests above, fixed afterwards and re-run: 10/10 with `CashApproverMigrationTests`); registry check with `tools/verify/pg-trx-check.js`: found 3094 = expected 3094, only the two failures in the outcome count. The merged MAC branch (D-575, aa7c1d61) is in the tested head.
* H-2: DP-02 registry lines (raise-only) for the 13 classes (67 tests) and `CashApproverMigrationTests` (4), total 3023 -> 3094, counts verified against the TRX.
* H-3: protected A refreshed to the authorized wording (byte-identical to main + patch), B unchanged; the owner's conditional on A (both triggers restored) is covered by `CashApproverMigrationTests`: success path, failing run (rolled back, both triggers `O`), edited copy refused, and the entry binding checksum a92baf0b...8a6b.
* M-1: reduced Patch C (8 steps) is now APPLIED to `.github/workflows/backend.yml` (additive steps only) as the owner authorized; the owner-applied `ci-change-approved` label covers exactly this reduced 8-step subset.
* L-1: stale DRAFT / NOT AUTHORIZED comments refreshed in C# and tests (SQL untouched); L-2: reachability wording corrected above.
