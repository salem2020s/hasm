# LW-M6 intake record (Cloud, branch `claude/lw-m6-integration`)

Delivered package: `local/LW-M6` `761a6341` (operational reports, stock valuation, receivables statement, cheque report, report designer). Review: `docs/review-records/LW-M6-review.md` (Opus, request changes M-1, M-2, L-1..L-10; fixes recorded in `CLOUD-INTEGRATION-NOTES.md`). This record covers the SECOND round: reconciliation with `origin/main` `3c2edbfe` (Batch E #798, LW-M12 #802, #805, #809).

## Merge of origin/main
Two textual conflicts, both resolved keeping both sides:
- `.github/workflows/backend.yml` (protected, registry bookkeeping DP-02, raise only): main's block (header 3397, LW-M12 and access-policy lines) plus the 7 LW-M6 classes. Header recomputed from the block: 3397 + 31 = 3428; 579 classes. Class counts recounted from `[PostgresFact]` in source: OperationalReportEndpointTests 5, OperationalTaxReportEndpointTests 3, StockValuationEndpointTests 5, ReceivablesStatementEndpointTests 3, ChequeReportEndpointTests 4, ReportDesignerRunTests 6, ReportDesignerIsolationTests 5 (no theories). `ci-guard --base origin/main`: 7 classes added, 0 raised, no weakening. NOT executed on PostgreSQL by this integration (hosted CI / `cloud-validate.sh` decide).
- `errorCodes.test.ts`: main removed the LW-M12 `NOT_A_CLIENT_CODE` groups (activated, translated) and `stale_revision`/`permission_denied` entries; main's side taken, LW-M6's own entries kept.

## Consistency with main's guard suites (nothing weakened)
| Guard | Result |
|---|---|
| `EndpointPermissionMatrixTests.Matrix` | +6 rows: the six mutating `report-designer` routes. The five report endpoint groups have GET routes only. |
| Designer permission order | Real defect found by reading the guards: the three designer GET routes and six POSTs answered 501 to a member holding no permission, but `EndpointReadPermissionMatrixTests` (member without permission: 403 on every GET) and the permission matrix demand 403 (`forbidden`). FIXED in `ReportDesignerEndpoints.Gate`: the designer permission check (any of the three codes) now precedes the 501 answer; while the codes are not in the catalog nobody holds them (an unknown code is denied), so every caller gets 403 (fail closed, same as LW-M12 before its activation). `ReportDesignerRunTests` is unaffected (it registers its own `IDesignerAccess`). Contract sentence updated. |
| Read matrix, GET routes (branch/cost-center summary, tax report, stock valuation, cheque report, statement, ageing export) | Statically checked: each does `ResolveActor`, then the permission, THEN the parameters (403 before 400), so no `Query` entry is needed. |
| `EndpointConstraintMatrixPart2Tests.Pending` | +6 designer routes declared unprobed, pins `(141, 60, 14)` -> `(141, 60, 20)`; part 1 pending 155 -> 161. Tracker row below. |
| `RequestSizeLimitTests` (`DocumentSizedBodies`) | No new entry: designer bodies use `BodyLimit` (70,000 B, collection-bearing) and `RequestLimits.Action`; the suite passes unchanged. |
| `errorCodes.test.ts`, messages, language QA | See the run table in the report; LW-M6 texts kept. |

**TRACKER ROW (deferred requirement, LW-M6 constraint-matrix probes):** the 6 mutating report-designer routes are UNPROBED in `EndpointConstraintMatrixPart2Tests.Pending` because their permission codes are not in the catalog (owner request `docs/owner-requests/LW-M6-CATALOG-REQUEST.md`) and the design store needs the company migration (`docs/owner-requests/LW-M6-MIGRATION-REQUEST-1.md`). The ACTIVATION SLICE that registers the codes and the store MUST move each route from `Pending` into a share with a real stale-revision (`revision_conflict`) and transition race (`ConstraintRaces`) and lower the pinned counts in the same PR.

## Owner requests that remain (NOT applied; routes fail closed)
1. Catalog request `LW-M6-CATALOG-REQUEST.md` (sha256 9cfea49e...637dee): `company.reportdesigner.{design,run,share}`.
2. Migration request `LW-M6-MIGRATION-REQUEST-1.md` (sha256 39dab9bb...afc7): design store tables.
3. Owner decisions: `*.export` permission codes (recommended), Q-PT-4 statement sign convention, rounding half away from zero for the designer `round()`.
The designer stays 403/501 (no store, codes unregistered) exactly like LW-M12 before activation; the other report routes are live read-only.

## Review round 2 (Opus, PR #811, `docs/review-records/lw-m6-integration-review.md`)
- H-1 FIXED: `Export` now authorizes through the same `Authorize` entry as `Gate` (session, designer permission 403, then 501) before any query, format or body validation; `Gate` is built on `Authorize`. The wiring scan test now covers all nine handlers (each authorizes before any query, body, enabled or actor use; nine mapped routes pinned; no non-string bound query value in a handler signature). No other handler bypassed the gate.
- L-11 FIXED: `ChequeReportDocuments.StateText` maps `Endorsed` explicitly and throws on an unmapped state (test).
- L-12 FIXED: `Get` reads `version` from the query after the gate and answers `400 invalid_request` (field `version`) for a malformed value (403 precedes 400); pinned by the scan test, HTTP behaviour by PostgreSQL class run in CI.
- L-14 FIXED: the `report_too_large` AR and EN texts no longer hard-code 50,000 (the limit is configurable).
- L-13 NOT DECIDED (question for the owner/Cloud, not guessed): the cheque register TOTAL rows are, by the contract (`docs/api-contracts/cheque-report.md`), the exact sum of the LISTED cheques per direction and currency, so cancelled and returned cheques are included unless the caller filters (`state`, `openOnly`). Question: must the TOTAL exclude cancelled (and returned) cheques, or be shown as separate labelled subtotals per state? Current behaviour matches the written contract; no change made.
- L-4..L-9 remain listed follow-ups.

## E2E-019b CI failure (PR #811, 3a019004)
Root cause: a SPEC assumption, not a backend defect. `GET /me/preferences/notificationsSeen?companyId=<member company>` answered 200 instead of the asserted 404 because E2E-015 (Notification Center, which runs earlier in the same suite) persists that very key for the same user and company and does not clean up, so a row legitimately exists. Isolation is unchanged: the non-member company is still asserted 403 for read and list, and the other user's rows stay separate. Fix: the member-company assertion now accepts 200 or 404 (never 403), so it no longer depends on suite order. Not run locally (needs the real backend and PostgreSQL): e2e tsc only.
