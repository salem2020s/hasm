# UI19 backend handoff reconciliation (2026-12-19)

Source: `docs/evidence/design/UI19-BACKEND-HANDOFF-2026-12-19.md` (Cloud branch `claude/adoring-keller-0esvwk`). Branch: `local/recovery-2026-12-19` (merged with `feature/batch-1-2-cloud`). No migration, no protected file, no new permission code, no frontend file touched. QA ids are the Preview 17 report ids (paraphrased; the owner QA documents are external and not committed).

Evidence labels: UNIT = `Hasm.Infrastructure.Tests`; API = `Hasm.Api.Tests` (474 passed, 0 failed before the last edits: full run, `--filter FullyQualifiedName!~Kestrel`); PG = `local-pg-test.sh` (LOCAL EVIDENCE only; see "PG status").

| Row | QA | Status | Summary |
|---|---|---|---|
| H-1 | QA-011 | IMPLEMENTED (server); PROTECTED REQUEST open | health returns real version/buildId/channel with an `unknown` fallback |
| H-2 | QA-032 | IMPLEMENTED (names + export header); PG NOT RUN | company names in aggregation; account code+name in GL export header |
| H-3 | QA-026 | NOT MINE (Agent 3) | |
| H-4 | QA-033 | OWNER_DECIDED (D-684); backend for statements IMPLEMENTED, not implementation-complete | `hideZero` parameter, shared filter |
| H-5, H-11, H-13, H-14, H-17 | | NOT MINE (frontend-only) | |
| H-6 | QA-005 | ALREADY_EXISTS (verified) | inbox count is per-company authorized; pinned by existing PG test |
| H-7 | QA-020 B | IMPLEMENTED; PG tests PASS (local evidence) | `GET /api/v1/access/actors` |
| H-8 | QA-039 | IMPLEMENTED; PG test PASS (local evidence) | journal list filters `adjustsId`, `reversesId` |
| H-9 | QA-040 | IMPLEMENTED (export column + header); PG NOT RUN | `postingAccount` column |
| H-10 | QA-038 | IMPLEMENTED; PG test PASS (local evidence) | `reversal` and `reversedByIds` on journal detail |
| H-12 | QA-S02 | IMPLEMENTED | `GET /api/v1/company/accounts/templates/{key}` |
| H-15 B | QA-027 | ALREADY_EXISTS for all but `templateId` (BLOCKED: recurring templates are inert, no table, no migration requested) | see below |
| H-16 | | ALREADY_EXISTS (verified) | decimal amount parsing exact |

## H-1 QA-011 health build metadata
`GET /api/v1/health` (anonymous, unchanged auth) now returns `{ status, service, version, buildId, channel }`. `version` = InformationalVersion without `+metadata`, else assembly version, else `"unknown"`. `buildId` = config `Hasm:Build:Id`, else first 12 chars of the InformationalVersion commit suffix, else `"unknown"`. `channel` = config `Hasm:Build:Channel`, only `preview` or `release`, else `"unknown"`. Values not matching `^[0-9A-Za-z][0-9A-Za-z.\-_]{0,63}$` are replaced by `unknown`; nothing is hardcoded. Code: `Hasm.Api/Hosting/BuildInfo.cs`, `Program.cs`. Tests (API, passed): `BuildInfoTests` (internal/dev, release stamped, unavailable, hostile values), `HealthEndpointTests`.
**Build stamping stays ONE consolidated owner request (coordinator decision); `scripts/windows-preview/publish-backend.sh` is delivery tooling and is NOT edited; health keeps its `unknown` fallback.** Proposed content, not applied: the build is not stamped by CI today, so a published build reports `unknown` unless stamped. Proposed, owner-approved only: in the publish/release workflow pass `-p:Version=<semver> -p:InformationalVersion=<semver>+<full sha>` to `dotnet publish` (or set it in `scripts/windows-preview/publish-backend.sh`, which is not protected) and set env `Hasm__Build__Channel=preview|release` in the generated service environment. Cloud can do the non-protected script part without a workflow change.

## H-2 QA-032 company names and account-statement header
Aggregation: `GET /api/v1/company/aggregation/...` company rows gain `nameAr`, `nameEn` (nullable) next to `companyId`, taken from the caller's accessible-company summaries only, so a company the caller may not see is never named (it is not listed at all). Account statement export (PDF/XLSX/CSV share one document): the header line "Account" now shows `1204 — <localized name>` (AR value uses the Arabic name, EN the English one); missing name gives the code alone; an unknown account gives `n/a`; the UUID is never shown. Code: `AggregationEndpoints.cs`, `LedgerReportDocuments.AccountHeader`, `LedgerReportService.OpenGeneralLedgerExportAsync` (labels read in the same snapshot). Tests: PG assertion in `AggregationEndpointTests` (added). NOT YET RUN: see PG status. Long names are not truncated by the server (renderers wrap).

## H-9 QA-040 posting-account column
General-ledger documents gain column key `postingAccount` ("Posting account" / "حساب القيد"), value `code — name` of the line's own account. Default-on only when the selection includes descendants (a parent/group); off for a leaf (a leaf needs no column) but selectable. Arithmetic is untouched: the same rows and totals, one more cell. Example the spec expects: header `Account statement — 12 Noncurrent assets`, JV-2026-000006 -> `1201 ...`, JV-2026-000008 -> `1204 ...`. The page JSON line already carries `accountId` per row; Cloud resolves code/name from the chart or uses the export.

## H-7 QA-020 part B actor names
`GET /api/v1/access/actors?ids=<guid>,<guid>` (1..100 ids; 400 `invalid_request` otherwise; no-store). Response `{ actors: [{ userId, displayName, deleted }] }`. Caller must be an ACTIVE member of the active company (else 403 uniform denial); no `access.members.view` needed. Only users with a membership row (including revoked) in THAT company are named; any other id returns `displayName: null, deleted: true` (no cross-company leak, no existence oracle). `deleted` = user is not Active. GET, so no route classification entry. Code: `AccessService.ResolveActorNamesAsync`, `AccessEndpoints`. Tests: API 401 (passed, `Ui19HandoffRouteTests`); company-scope PG test NOT YET WRITTEN.

## H-8 QA-039 adjustments
`GET /api/v1/company/journal?adjustsId=<id>` lists the entries that adjust the given entry (all of them, paged as usual); `reversesId=<id>` likewise for reversals. Existing branch/cost-centre authorization still applies to the same SQL. PG test NOT YET WRITTEN.

## H-10 QA-038 reversals
Journal detail adds `reversal { originalId, originalNumber, descriptionGenerated }` for an entry of type Reversal (original loaded through the same authorization; omitted when not readable) and `reversedByIds` (up to 5) on Posted/Reversed entries. Both come from stored type and `reverses_id` metadata, never from text. `descriptionGenerated` is true only when the stored description equals the system default `Reversal of <number>`; stored text is never rewritten, so Cloud localizes the label from `descriptionGenerated`. A reversal drafted without a description now gets that default. Additive JSON. PG test NOT YET WRITTEN.

## H-12 QA-S02 template contents
`GET /api/v1/company/accounts/templates/{key}` (needs `accounts.view`, company scope; 403 `forbidden`, 404 `template_not_found`, no-store): `{ key, nameAr, nameEn, count, accounts: [{ code, parentCode, nameAr, nameEn, type, nature, isGroup }] }`. Static product data; nothing of the company is read. Listing stays in `GET /api/v1/company/accounts` (`templates`). API 401 test passed.

## H-15 part B QA-027 lookups
Existing `GET /api/v1/company/lookup/{kind}` and `.../labels` support `bankAccount, bankSession, party, branch, warehouse, item, itemGroup, account, costCenter, fiscalYear, document`: so warehouses, bankAccountId, sessionId (`bankSession`), documentId and InterBranchClearing accountIds (`account`) already exist. Only `recurringTemplate` (templateId) is registered but unsupported (no template table; no migration allowed): BLOCKED, needs a migration decision. No endpoint added.

## H-6 QA-005 inbox counts
`/api/v1/company/inbox/summary` and the lists resolve the actor with `ResolveActor` (session + active company membership) and call the services with `actor.CompanyId`; `/api/v1/me/inbox/companies` lists only the caller's own memberships and honours the MFA policy. Existing PG test `NC_T_04_10_no_item_or_count_crosses_companies...` pins it. ALREADY_EXISTS; no new test.

## H-16 CashVouchers amount
`CashVoucherLineInput.Amount` is `decimal?`; `Program.cs` sets `AllowReadingFromString`, so a JSON number or numeric string parses as exact decimal (no double). Tests (API, passed): `Ui19HandoffRouteTests` (0.1, 1234567890123.4567, "0.30").

## H-4 QA-033 hide zero rows (OWNER-DECIDED D-684)
Not implementation-complete: backend for statements only, frontend and other reports open.
Contract: `GET /api/v1/company/statements/{kind}?hideZero=<bool>` (JSON, PDF, XLSX, CSV). Absent = legacy output. `false` = every classified account listed (zeros included) plus headers/subtotals. `true` = an account row is hidden only when current, comparative and all period activity are zero (offsetting movements and comparison-only values keep the row); a section header plus its zero subtotal(s) are dropped when no account remains under it; a parent header stays while nested content is visible; totals and grand totals are never removed or changed. One shared function (`StatementZeroFilter`), exports built from the same statement, so API rows equal export rows. Unclassified zero accounts are never listed (the statement stays complete). Tests: UNIT `StatementHideZeroTests` (7; legacy, OFF, ON, OFF->ON->OFF, offsetting, empty group, export equals screen), passed; PG `FinancialStatementTests.Hide_zero_option_off_on_off_...` (added, NOT RUN). Other reports: trial balance already has `includeZero` (server default hides zero; rows with nonzero debit/credit kept), exports use the same rows; stock/GRNI readers use `includeZero`. Open: explicit unit tests for the comparison-only row and the trial-balance 500k/500k row, and the frontend wiring (`FinancialStatements.tsx`, `LedgerReports.tsx`) which must pass `hideZero` instead of its client-side filter.

## Final test evidence (head recorded in the hand-back message)
- UNIT: `StatementHideZeroTests` (10) + `ReportComparisonUnitTests` + `StatementUnitTests`: 37 passed, 0 failed. New cases: comparison-only row (0 now, 500,000 before) stays; offsetting row stays; empty group and bare header above a zero subtotal dropped; OFF->ON->OFF by exact row identity and ON is an ordered subset of OFF; export rows equal API rows. The trial balance does NOT share the statement filter: it keeps its own `includeZero` rule (zero test covers opening, debit, credit and the comparative), now pinned by a 500k debit / 500k credit / closing 0 test and a comparison-only test.
- PG (LOCAL EVIDENCE, strict gate PASS, executed == expected, 0 skipped): `Ui19ActorNamesTests` 3 (member-only caller sees names; other-company, unknown ids -> null name, deleted=true and indistinguishable; foreign caller 403; 0, null and 101 ids -> invalid_request; duplicates collapse; revoked member still named in the same company) and `Ui19JournalLinkTests` 2 (original lists all its adjustments and not another entry's; unknown id -> empty; reversal links both ways, system description equals `Reversal of <number>`, custom text is not marked generated, original unchanged). Both new classes need registry lines at integration (3 and 2); `FinancialStatementTests` 13 -> 14. Company scope of the filters: each company has its own physical database, so a filter can only see its own company's entries; the endpoint adds the existing branch/cost-centre authorization.
- Earlier PG run (FinancialStatementTests, AggregationEndpointTests, ReportingFoundationTests): 32 executed, 32 passed (gate FAIL only for 14 vs registry 13).
- Hasm.Api.Tests final run on the finished code (`--filter FullyQualifiedName!~Kestrel`): 482 passed, 0 failed, 0 skipped.

## Requests for Cloud (register)
- Wire `hideZero` (statements) into `FinancialStatements.tsx` and `LedgerReports.tsx` instead of the client-side filter; the trial balance keeps `includeZero`.
- Registry (DP-02): `FinancialStatementTests` 13 -> 14, `Ui19ActorNamesTests` 3, `Ui19JournalLinkTests` 2.
- Localize the `reversal.descriptionGenerated` label client-side.
