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

## Known failing check (frontend, not fixed here)
`errorcodes-parity` (apps/web `errorCodes.test.ts`, 2 tests) FAILS: the merged services throw client-visible codes that have no Arabic/English text and no reviewed internal reason: accounts_not_distinct, ageing_buckets_invalid, allocation_* (11 codes), cheque_not_found, credit_limit_outcome_unsupported, currency_unknown, customer_required, endorsement_not_supported, illegal_transition, policy_activation_not_authorized, representative_inactive_or_unknown, sales_document_not_found, sales_type_not_registered. Fixing needs bilingual texts (language QA) or reviewed INTERNAL reasons; deferred to the frontend/localization owner. Not worked around.

## Inactive / fail-closed
No registration of sales types, no preset grants for sales/cheque/allocation, cheque policy empty (disabled), allocation not wired: unchanged from the branches.

## Local validation
See the batch report: local-ci.sh docs-traceability, ci-guard, secret-scan, guard-selftest pass; errorcodes-parity FAIL (above); backend-build-test: Hasm.Infrastructure.Tests 3621/3621 after the pin fixes, Hasm.Api.Tests 397/397; targeted PostgreSQL run via run-isolated.sh on classes AllocationRecord, ChequeRegister, DueDateSeal, ReceiptValuation, S5S6DraftMigration, SalesFoundation, SalesGate, SalesSkeleton, SalesCreditLimitSeam, CashPresetRoles, MigrationGuardPostCheck, PlanExecutionMigrationCompatibility: 64/64 passed (subset, not the full registry run). Frontend, e2e, desktop and hosted-only checks were not run.
