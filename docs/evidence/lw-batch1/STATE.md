# LW-BATCH1 STATE

BASE-SHA: a7bcfa4ec3ca28f7569642cd5630ee0af75661b5 (refreshed base; the older c0f0b6fa references below are historical)
LOCAL-COMMIT: 312388900 (local(LW-M16): declarative report kit and report screens); use `git rev-parse HEAD` for the exact head
LAST-VALIDATED-HEAD: see the final commit of branch local/LW-BATCH1; backend unit 6135/6135 and Api 458/458 were run before the two PG seam test files; earlier a11807342 (unit 6113, Api 455); the whole frontend suite was NOT run. Targeted runs this session: Lw19 19 tests, ReferenceConformance unit 12/12 and Api 6/6, Lw20 LinuxDeploymentFiles 23/23, PG MigrationReferenceDataReaderTests 3/3 (0 skipped), frontend Lw16 + guards 39/39, typecheck clean.
DELIVERY-READY: LW-M15, LW-M17, LW-M19, partial LW-M18 and LW-M20 (see milestone table); head = the final evidence commit of branch local/LW-BATCH1
PUSH-REQUEST: local/LW-BATCH1 at its current head (owner pushes; Local never pushes)
REMOTE-VERIFIED: none
FRONTEND-VALIDATION-REQUEST: none

## Milestones
| id | status | current step | notes |
|---|---|---|---|
| LW-M15 | DELIVERED-VALIDATED (solution build clean, unit 5933 and api 449 passed; reserves R-1..R-3 optional and not done; the 89 undocumented routes belong to groups with existing contracts or out of scope such as Purchase*, see COVERAGE.md) | consolidation | All route groups M-A to M-H are written (ledger, cash, inventory, parties, pricing, tax, commercial, imports, attachments, retention, inbox, branches, cost centres, policies, company configuration, access, auth, preferences, notes, security notices). M-I CLI reference + test, M-J permissions.md (per resource and per code) + error-codes.md + three tests written. COVERAGE.md and CLOUD-REQUESTS.md written. Text-scan estimate: 486 routes found, 397 documented, 89 not documented (see COVERAGE.md); every one of the 397 documented rows matched a route in source by the scan. |
| LW-M16 | IN-PROGRESS (7 slices built: numbering register + continuity, statement (gated), ageing export, clearing balance, commercial reconciliation, stock valuation export, cheque report) | remaining slices: operational reports, document flow, daily transactions, tracking reports, bank-reconciliation report; movement report blocked by contract gap C-9 | vitest 39 passed; Playwright/geometry/screenshots NOT RUN; see lw-m16/CLOUD-REQUESTS.md |
| LW-M17 | DELIVERED-VALIDATED (partial by blockers N-2, N-4, N-5; PG gap noted) | M-A, M-B, M-C (analysis), M-D done | open-items export and negative-stock alert source, inert; see VALIDATION.md |
| LW-M18 | IN-PROGRESS (M-A enumeration done, M-C drill tests 10 + runbook draft done and passing in filtered runs; M-A contracts/catalog/sealed-document batches not started; M-B blocked N-7) | full validation pending (run whole unit and api projects before marking validated) | evidence in lw-m18/ |
| (old M17 row) | | | | contract docs/api-contracts/lw-open-items-export.md, WIRING-REQUEST and PERMISSION-NOTES written |
| LW-M19 | DELIVERED-VALIDATED (inert; partial by blockers N-8) | M-A readers+runner+endpoint, M-B closing-rate confirmation, M-C reservations | see VALIDATION.md; MIGRATION-REQUEST-1/2, WIRING/PERMISSION/PG-REGISTRY requests in lw-m19/ |
| LW-M20 | PARTIAL (M-A, M-B delivered as evidence; M-C..G blocked, N-9) | lw-m20/TRACEABILITY-REFRESH.md, T-QA-005-SCENARIO-SPEC.md, CLOUD-REQUESTS.md | docs only; no build impact |
| LW-M21 | PARTIAL: M-D inert allocation write seam (D-637 corrected: approval fail-closed via IAllocationApprovalAuthority; unit 11/11, Api 3/3, PG AllocationWriteSeamTests 1/1); M-B contract check done; M-C 8 more Lw14 PG classes pass, CommercialPrintSourceTests 4/5 (N-27, Cloud test-helper defect); M-A: catalogue and labels already on base, only Cloud registration remains (N-26) | contract docs/api-contracts/lw-allocation-writes.md, lw-m21/*-REQUEST.md | no gate opened |
| LW-M22 | PARTIAL: M-D sales return eligibility (unit 6/6), M-F tracked return rule (unit 5/5), both pure and inert; M-A persistence blocked by absent 0077 (N-15), M-B needs T-TAX-001, M-G Cloud trigger; the rest already on base (N-25) | no journal shapes invented | |
| LW-M23 | PARTIAL: M-C inert cheque write seam; M-E settlement planner (unit 6/6); M-A, M-B, M-D in-memory ports next; M-F needs Q-ACC-010/011 review (N-25) | in-memory ports only; lw-m23/WIRING-REQUEST.md | |
| LW-M24 | BLOCKED (N-23: every milestone needs SQL/schema or unbuilt M23 M-D) | schema-free analysis only; none remains | |
| LW-M25 | PARTIAL: M-A scheduler sweep + lease port + in-memory lease (commit 664bfe0a4; Lw25 9/9 passed); M-B..M-D BLOCKED (N-24) | N-16 | |
| LW-M26, LW-M27 | TO RE-EVALUATE (N-12 is STALE) | read-only screens and gated states | not started |
| LW-M28, LW-M29 | IN PROGRESS (local evidence only, not claimed delivered) | M-A cost-of-sales derivation unit 5/5; M-B CashPostingD214QaTests PG 2/2 on loopback 5433; more scenarios next | M29 needs a lead-named task |

## Continuation of 2026-12-15 (LEAD-UNLOCK: LW-M15 R-2 R-3, LW-M18 M-B, LW-M20 M-C)
- LW-M15 R-2 DONE: `docs/api-reference/GLOSSARY.md` (51 terms, generated from docs/QA/GLOSSARY.md by tools/gen-glossary.js). No human Arabic sign-off claimed; Q-UI-001 and Q-UI-002 stay OPEN.
- LW-M15 R-3 DOCUMENTATION PASS COMPLETE (request-field sections written from source; unread rules marked NOT re-verified), 39 of 39 group files done (attachments, auth, access, imports, company-configuration, commercial-documents, commercial-accounting, flow-mode, security-notices, inbox, statements, reports, stock-tracking, master-data, parties, pricing, cash-accounts, cash-transfers, cash-vouchers, warehouses-and-min-stock, negative-stock, cost-center-policies, attachment-retention, stocktakes, stock-documents, stock-posting-and-adjustments, rates-and-numbering, accounts, journal, stock-balances, inventory-accounting, party-roles, cost-centers, branches, personal-notes, preferences, approval-policies, fiscal, taxes); 0 remain. LW-M26 read-only screens delivered since: print template library, recurring run ledger, report designs list (gated while no design store exists).
- (earlier note) request-field table of `cash/cash-accounts.md`. The other group files have no request-field section yet (R-3 is open and optional; counted from this checkout: none of the other 38 group files (39 files under the six group folders) have one). Route and permission recounts wait for the refreshed base.
- LW-M18 M-B DONE as evidence: `lw-m18/T-QA-003-INVARIANTS-MATRIX.md` (8 invariants: 4 EXISTING, 4 PARTIAL; 10 scenarios: 6 EXISTING, 4 PARTIAL; gaps G-1..G-8 with reproductions), pinned by `Lw18/InvariantMatrixConformanceTests` (2 passed). Final acceptance owner-reserved.
- LW-M20 M-C DONE as procedure and pin: `lw-m20/T-QA-006-DRILLS.md`, `Lw20/RestoreDrillProcedurePinTests` (8 passed); reference PG classes CompanyRestoreIsolationTests 2/2 and PhysicalNamingAcceptanceTests 3/3 passed (local gate, subset). No drill executed; real validation is Cloud's.
- Also run: unit ReferenceConformance 12/12, Api ReferenceConformance 5/5 (after the doc edits). Full unit and api suites were not re-run in this step.
- Still blocked (unchanged): LW-M16 M-B.., M17 remainder, M18 M-A remainder (N-14), M19 production adapters, M20 M-D..G, M21..M29. Not ALL_TASKS_COMPLETE: blockers remain, this is dependency exhaustion, not completed implementation.

## Remaining for LW-M15
- Compile and run (needs N-1): fix compile errors and every failing row in ApiReferenceConformanceTests, AdminCliReferenceConformanceTests, PermissionCatalogReferenceConformanceTests, ErrorCodesReferenceConformanceTests.
- Reserves: R-1 ROUTE-INDEX.md, R-3 request field tables, R-2 glossary (skip if none exists).
- Per-step PLAN/RESULTS/DONE files under docs/evidence/lw-batch1/lw-m15/ and the batch-level VALIDATION.md, METRICS.md, FIXES.md (VALIDATION stays "not run" until N-1 is resolved).

## UNLOCKS
(none)

## Tools (run from the repository root with node)
- docs/evidence/lw-batch1/lw-m15/tools/gen-permissions.js (per-code table of permissions.md)
- docs/evidence/lw-batch1/lw-m15/tools/gen-error-codes.js (error-codes.md)
- docs/evidence/lw-batch1/lw-m15/tools/gen-coverage.js (COVERAGE.md)

## Continuation
1. Owner: `/run dotnet restore src/backend/Hasm.slnx` (NEEDS N-1). Then Local: `dotnet build src/backend/Hasm.slnx --no-restore -c Release`, build the two test projects, run the Lw15 filters, fix compile errors and failing doc rows (machine-checked rows: exactly 6 cells, upper-case method, permission codes in backticks must exist in PermissionCatalog.Default).
2. While blocked: continue with milestones whose work needs no compilation to be authored (M16 M-A audit table, contracts, evidence), keep checkpoints.
3. Known doc weaknesses to re-check once tests run: per-route 404/409 statuses derived from the shared ConfigResult mapping; parties/sync permission; lookup routes of stock documents and stocktakes; inventory-accounting method mapping; taxes resolve query names; cost-centre policies service permission mapping.
Environment notes: guard refuses `;`, `$`, backticks in Bash, multi-line commit messages, Grep with brace globs or a directory plus glob (use a file path); `git add` needs explicit file paths. `node` scripts run fine.
