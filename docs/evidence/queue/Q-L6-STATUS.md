# Q-L6 STATUS

- Work item: Q-L6 (V4 follow-up E2E, real-backend API specs)
- Implementation owner: Claude Local (CLI)
- Responsible: Q-L6 implementer agent under the Local lead
- Working branch: local/q-l6-e2e-followup
- Starting commit: 61887d17cda02dcfd4c8741f3126d841c7d2b149 (origin/local/cli-master-04, authorized start source)
- Functional scope: three NEW specs under src/frontend/e2e-fullstack/specs + this evidence
- Shared-file reservations: none
- Start (UTC): 2026-12-17T00:22Z
- Status: DELIVERED (specs typechecked and discovered; real-backend run NOT RUN)

## Delivered (14 scenarios, 3 new files; no existing file edited)
| Spec | Scenarios | Routes |
|---|---|---|
| e2e-lwv3-print-and-lookup.spec.ts | 7 (PRL-01..07) | print template get/versions/check/publish/retire/reactivate/create, POST print/documents/{type}/{id}/print, GET lookup/{kind}, lookup/{kind}/labels |
| e2e-lwv3-discovery-and-migration-templates.spec.ts | 4 (MIG-01..04) | GET data-migration/templates, GET data-migration/templates/{code}?format=csv/xlsx |
| e2e-lwv3-write-gates.spec.ts | 3 (WG-01..03) | POST cheques, POST cheques/{id}/transitions, the four allocation write routes (order before the closed gate) |

Expected counts for the Cloud run (Q-C2): these three files 7 + 4 + 3 = 14; whole fullstack suite from `--list`: 87 tests in 29 files (73 in 26 before this item). Zero skipped expected.

## Pre-start duplicate check (done before writing)
Read the 7 existing e2e-lwv3-* specs and e2e-017. Already covered and NOT repeated: 401 and 403 of the R18 list and R19 standard templates and the print holder's R18 200 (reports-denials DEN-04); 401 and administrator/receivables-holder 403/404 of the four allocation writes (operations OPS-04); allocation reads, cheque reads, due alerts.

## Not covered, with reason (never claimed)
- Report discovery: `MapReportDiscoveryEndpoints` does not exist on this base (no `ReportDiscovery` in src/backend, not in Program.cs, not in packages/api-client/src/lw/routes.ts). PART-B says it was merged by m3-wiring; that merge is not on this start commit. No route, so nothing asserted. Re-evaluate after Cloud intake.
- 501 `cheque_writes_not_enabled` and `allocation_writes_not_enabled`: reachable only for a holder of company.cheques.register/.transition and company.allocations.allocate/.unallocate.*; none is in the harness allowlist (fixture-permissions.mjs allows view/export/print/run suffixes only). The specs assert the documented order before the gate (401, canonical-id 400, 409, syntactic 400, 403). Cloud request below.
- R19 standard templates success: needs company.printtemplates.design (authorizes a write, deliberately not allowlisted). Denial stays asserted by DEN-04.
- PDF print success, template create/publish/retire success, 429 export gates: need design/publish/retire permissions or a final document plus a published template.
- 405 for non-GET on the migration template routes (framework routing; contract only).

## Executed
- `npm --prefix src/frontend run typecheck` (web, api-client, ui, typecheck:e2e): exit 0.
- `cd src/frontend && HASM_E2E_STATE_FILE=<stub {}> npx playwright test -c playwright.fullstack.config.ts --list`: exit 0, `Total: 87 tests in 29 files`; new titles discovered: PRL 7, MIG 4, WG 3. The stub state file is only for discovery (support.ts reads it at import).

## NOT RUN
- `scripts/e2e-fullstack/run.sh` (real backend + PostgreSQL): needs root/unshare, not runnable by Local. All assertions are derived from the endpoint source and contracts and are NOT VERIFIED against a real backend; a failure there is either a spec error (fix in these files) or a product defect (report route and code, never worked around).

## Internal adversarial self-review (findings fixed)
- Removed a decorative junk destructuring and an overclaiming "changed nothing" assertion (WG).
- Every assertion is tied to a code path read in the endpoint source; ordering claims limited to documented ones (401, canonical-id filter, 409, 403 before 400 where the source says so). Lenient [403, 404] only where the source documents both (allocation guard).
- Idempotency and shared state: all calls are reads or refused writes; the only writes are new users, roles and assignments with random names per run (print reader), same recipe as reports-denials; no seed data dependency except the main branch (always present, as e2e-017 asserts) and the account kind used only for shape.
- Flakiness: no waits or UI; at most 2 requests reach the per-user export gate (limit default 30 per minute).
- Dependency: MIG-03 reads the list captured by MIG-02 (serial describe); running MIG-03 alone with --grep would fail by design.

## Cloud requests (for docs/evidence/queue/CLOUD-REQUESTS.md, which Local must not create on this branch per scope)
1. Harness allowlist (existing file, Cloud): to reach the 501 gates and R19 success, `fixture-permissions.mjs` would need company.cheques.register, company.allocations.allocate (and design for R19); these are write permissions and the file's own rule forbids write suffixes, so this is an owner/Cloud decision, not a Local change. (Queue row Q-C6 already lists company.printtemplates.design.)
2. Run `scripts/e2e-fullstack/run.sh` for the three new files on the Cloud VM and compare with the counts above.
