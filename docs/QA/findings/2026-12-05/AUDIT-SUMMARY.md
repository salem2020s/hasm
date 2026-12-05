# Read-only quality audit 2026-12-05 — findings index

- Branch: `audit/weekly-budget-2026-12-05` (base: `origin/main` 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0)
- Authorized by the owner with the remaining weekly allowance. READ-ONLY: no production code, migration, test, CI/workflow, handover or lock changes; no PR merges; no owner decisions approved.
- Status of every finding is **unvalidated** until the next development session re-verifies it, de-duplicates it and decides whether to add it to the roadmap.
- Classification: **Confirmed defect** (reproduced from code/evidence), **Suspected issue** (plausible, not proven), **Improvement** (no defect).
- Severity scale: Critical, High, Medium, Low (repository scale).
- Each finding: one file `F-<nnn>-<slug>.md` in this folder.

## Index
| ID | Severity | Class | Area | Title | Owner approval needed |
|---|---|---|---|---|---|

## Candidates examined and discarded (do not re-investigate)
- Heuristic scan "company endpoint handlers without `ResolveActor`" (101 hits): FALSE POSITIVE. Handlers such as `JournalEndpoints.Post/Submit/Reverse` delegate through a local `Run(...)` helper that calls `AccessEndpoints.ResolveActor` and reads `If-Match` (JournalEndpoints.cs ~L126-L140). Pattern used across the Company endpoints; a per-file check is still worthwhile for files with no `Run` helper.

## Coverage log (checked at base 3dfb0f15; no defect found in these checks)
| Area | Check performed (read-only) | Result |
|---|---|---|
| 8 Security / isolation | Every `src/backend/Hasm.Api/Company/*.cs` file with Map* routes also contains `RequireAuthorization` and `AccessEndpoints.ResolveActor`; no `AllowAnonymous` anywhere in `Hasm.Api`. | No finding. Limit: this proves presence per file, not per handler or per permission; permission codes are evaluated in services (not reviewed here). |
| 1 Accounting integrity | `0008_company_general_ledger.sql` enforces base-currency balance (L531), posted/reversed/cancelled entry immutability (L609-L621) and numbering immutability with DEFERRABLE constraint triggers. | Enforced in the database, not only in services. No contradiction found. |
| 4 Accessibility of features | Each of the 34 `/api/v1/company/*` route groups is referenced by at least one non-test file under `src/frontend`. | No orphan group. Limit: a reference is not proof of a reachable screen. |
| 6 Windows | `scripts/windows-preview/upgrade-hasm.ps1` / `setup-test-environment.ps1` read: backup + mandatory restore verification, STOP RULE before modification, DPAPI-protected runtime password, name-constrained test CA, secrets read as SecureString. | No defect found. Observation (not a defect, documented in the script L711-L712): `pg_dumpall --globals-only --no-role-passwords` means roles are not part of the backup, so a database restore onto a NEW PostgreSQL instance needs the runtime role recreated by setup first. Native Windows 11 install remains NOT VERIFIED (see handover). |
| 7 Docs vs implementation | Migration heads: company 0053 and system 0044 match the handover; `backend.yml` registry total 2464 matches the handover. | Consistent. |

## Outcome
No Confirmed defect and no Suspected issue was recorded in this run. The audit was stopped by the allowance budget; areas 2 (test coverage), 3 (Revisions 4/5/6 completeness), 5 (performance) and the permission-code level of area 8 were NOT examined. Suggested first targets for a next audit session:
1. Permission-code coverage: every service method that mutates data calls `PermissionCatalog` check (grep each `*ManagementService` public async method).
2. Revision 6: compare `messages.de.pilot.ts` key set to `messages.base.ts` and confirm the unbundled German pack cannot be selected in production.
3. Performance: list endpoints without pagination (`messages.pagination.ts` exists; check each `MapGet("")` handler for a page/limit parameter).
