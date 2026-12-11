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

## Protected changes NOT applied (another agent prepares the patch)
Nothing needed in this tree made a protected-file change necessary for the unit suites: they pass without edits to `ApprovedTriggerSwitches` or the `MigrationGuardTests` pin. Still outstanding by design, none applied here:
* `.github/workflows/backend.yml`: no `node tools/schema/<generator>.cjs --check` steps exist for system-0046/0047/0048 and company-0067/0068/0069/0070/0071. All eight generators were run locally with `--check` and report OK.
* Any `ApprovedTriggerSwitches` entry for 0046 and the `MigrationGuardTests` pin for 0048 stay with the protected patch if the hosted guard requires them; they are not applied here.

## errorcodes-parity (fixed, nothing weakened)
Reach was checked in `src/backend/Hasm.Api`: only `CommercialDocumentService` is wired (CommercialEndpoints); no Cheques/, Receivables/ or Sales/SalesDocument*Service class is referenced by any endpoint.
* (a) Client-reachable, bilingual texts added to `messages.commercial.ts` (keys `commdoc.error.*`): `customer_required` (thrown by the generic commercial service when a sales document names a non-customer party) and `credit_limit_outcome_unsupported` (approval of a credit sales document, seam outcome other than NotEvaluated).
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

## 0048 emergency-flag MAC (D-572, branch feature/4.1-emergency-mac)
* C# only; the 0048 SQL (sha256 8f62eb0f...57b2) is unchanged. The user-row tag now covers `is_emergency` (appended only when true; existing tags unchanged, golden-vector pinned). `UserRow.Columns` selects the flag, so code reading user rows REQUIRES system migration 0048 applied: it cannot integrate without 0048.
* Registry bookkeeping for the lead (DP-02, `.github/workflows/backend.yml`, not edited here): add `"EmergencyFlagIntegrityTests": 5` (new PostgreSQL role-cluster class) and raise the header total by 5. No existing class count changes.
* Local results (2026-12-11, this branch): Hasm.Infrastructure.Tests 3626/3626 (5 new in `UserRowEmergencyMacTests`); run-isolated.sh PostgreSQL filter EmergencyFlagIntegrity, UserIntegrity, IdentityAnchor, SecondAdministratorBootstrap, ApprovalFramework, S5S6DraftMigration: 77 passed in the first run with 2 test-only defects in the new class, fixed, then EmergencyFlagIntegrityTests 5/5. Mutations (each killed): false encoded explicitly, tag ignores the flag, report digest ignores the flag, flag trusted from an unverified row (unit); bulk tagging blesses the flag, approval framework ignores the flag (PostgreSQL). Not run: the full PostgreSQL registry, Hasm.Api.Tests, hosted CI; no dedicated test for the OperatorMfaProof and SecondAdministratorBootstrap emergency exclusion (code review only). Independent review pending.
