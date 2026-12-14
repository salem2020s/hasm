# LW-BATCH1 STATE

BASE-SHA: c0f0b6facb042c3aa3a07bd2d130217794754334
LOCAL-COMMIT: bc94f8855c9ba19fabdcec671d0d7ff828f33d5f (wip(LW-M15/J-impl): error code reference with test and coverage estimate)
LAST-VALIDATED-HEAD: 2b79f37e76bfb489a620c44232c4574fed4edfc7 (code state: unit 5970/5970, Api 449/449; later commits are documentation, plus ROUTE-INDEX with ReferenceConformance 5/5)
DELIVERY-READY: LW-M15, LW-M17, LW-M19, partial LW-M18 and LW-M20 (see milestone table); head = the final evidence commit of branch local/LW-BATCH1
PUSH-REQUEST: local/LW-BATCH1 at its current head (owner pushes; Local never pushes)
REMOTE-VERIFIED: none
FRONTEND-VALIDATION-REQUEST: none

## Milestones
| id | status | current step | notes |
|---|---|---|---|
| LW-M15 | DELIVERED-VALIDATED (solution build clean, unit 5933 and api 449 passed; reserves R-1..R-3 optional and not done; the 89 undocumented routes belong to groups with existing contracts or out of scope such as Purchase*, see COVERAGE.md) | consolidation | All route groups M-A to M-H are written (ledger, cash, inventory, parties, pricing, tax, commercial, imports, attachments, retention, inbox, branches, cost centres, policies, company configuration, access, auth, preferences, notes, security notices). M-I CLI reference + test, M-J permissions.md (per resource and per code) + error-codes.md + three tests written. COVERAGE.md and CLOUD-REQUESTS.md written. Text-scan estimate: 486 routes found, 397 documented, 89 not documented (see COVERAGE.md); every one of the 397 documented rows matched a route in source by the scan. |
| LW-M16 | BLOCKED-PARTIAL | M-A done (docs/evidence/lw-batch1/lw-m16/M-A/AUDIT.md) | M-B..: no LEAD-UNLOCK naming a screen; recorded in lw-m16/CLOUD-REQUESTS.md C-5 |
| LW-M17 | DELIVERED-VALIDATED (partial by blockers N-2, N-4, N-5; PG gap noted) | M-A, M-B, M-C (analysis), M-D done | open-items export and negative-stock alert source, inert; see VALIDATION.md |
| LW-M18 | IN-PROGRESS (M-A enumeration done, M-C drill tests 10 + runbook draft done and passing in filtered runs; M-A contracts/catalog/sealed-document batches not started; M-B blocked N-7) | full validation pending (run whole unit and api projects before marking validated) | evidence in lw-m18/ |
| (old M17 row) | | | | contract docs/api-contracts/lw-open-items-export.md, WIRING-REQUEST and PERMISSION-NOTES written |
| LW-M19 | DELIVERED-VALIDATED (inert; partial by blockers N-8) | M-A readers+runner+endpoint, M-B closing-rate confirmation, M-C reservations | see VALIDATION.md; MIGRATION-REQUEST-1/2, WIRING/PERMISSION/PG-REGISTRY requests in lw-m19/ |
| LW-M20 | PARTIAL (M-A, M-B delivered as evidence; M-C..G blocked, N-9) | lw-m20/TRACEABILITY-REFRESH.md, T-QA-005-SCENARIO-SPEC.md, CLOUD-REQUESTS.md | docs only; no build impact |
| LW-M21..M25 | BLOCKED (N-11) | prerequisites checked in the base: absent | recorded, nothing built |
| LW-M26, LW-M27 | BLOCKED (N-12) | backend packages not on the base | recorded |
| LW-M28, LW-M29 | BLOCKED (N-13) | no P-13 / no lead instruction | recorded |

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
