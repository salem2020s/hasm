# Universal pagination: read-only technical assessment (2026-12-02)

Status: ASSESSMENT ONLY (source reading of main 90ea331c; no query or test was run; items marked UNVERIFIED need checking by the implementer). It proposes no visual design: the visual component and interaction prototype come from Codex and the owner. The calculator is untouched and keeps its current behavior until a replacement design is approved.

## Reusable infrastructure
- Backend: `Hasm.Infrastructure/CompanyConfiguration/ListPaging.cs` (default 50, max 500, ClampLimit/ClampOffset, literal LIKE search, 100-char search cap) and `Hasm.Api/Company/ListParameters.cs` (string validation, standard 400 `invalid_request` naming the field). Used by about 6 endpoint files (party roles, inventory items/units/groups, customer groups, commercial documents, retention preview, parties).
- No shared page DTO: each service has its own `XxxPage` record (`total`, `items`, `parties`, `documents`, `entries`).
- Totals: `count(*) OVER ()` in most lists; separate `SELECT count(*)` in parties, items, stock documents, stocktakes, min stock.
- Keyset exists once (audit, `AccessService.cs:792`, max 200); the stock ledger uses offset.
- Export engine `Reporting/ReportExport.cs` / `ReportModel.cs` (500,000 rows, PDF 50,000, 409 `export_too_large`); GL and stock-movement exports ignore limit/offset, honour filters and `columns`, need the separate export permission, read one RepeatableRead snapshot.
- Frontend: no Pagination or Table component in `packages/ui`. Previous/Next is copy-pasted (Parties, StockDocuments, `inv.items.previous/next/paging` messages); CashVouchers/CashTransfers use "load more"; LedgerReports hardcodes 200. Per-screen `offset?/limit?` query types in api-client (about 12) plus a generic `ListQuery`. Column choice via `cols.visibleKeys`.

## Gaps
- Journal, cash voucher and cash transfer lists return no total (no "x of y").
- `limit` not validated on several endpoints (`int.TryParse` in StockBalance, MinStock, stock ledger: bad value silently becomes default/0). Clamps differ: 500 (ListPaging, journal), 5000 (GL), 200 (audit, company configuration).
- Non-paged: trial balance, statements, accounts, branches, warehouses, cost centers, exchange rates (limit only), approval policies, taxes, reconciliation (not each checked).
- No sort parameter anywhere (fixed SQL order). No explicit index definitions found for journal/list sort keys (UNVERIFIED: may be in migration SQL).

## Performance risks
- Offset paging everywhere (deep pages scan and discard).
- GL recomputes `SUM() OVER (UNBOUNDED PRECEDING)` for the whole scoped set per page (`LedgerReportService.cs:188-202`); group accounts pull all descendants.
- Journal re-runs cost-center/branch authorization EXISTS subqueries per page; `ILIKE '%q%'` has no index support.
- Correlated per-row `count(*)` in stock documents, stocktakes, commercial documents; separate count doubling work and rerun on every Next click.

## Deterministic ordering
- Unique tiebreaker present: journal, cash vouchers/transfers, parties, commercial documents, party proposals, stock balances.
- To verify or fix: units/groups (`Code` only: unique?), GL (`d, number, line_no`: number unique per entry?), stock ledger (`effective_date, seq`), party roles. Rule: every paged query ends with a unique key (preferably the primary key); a test per query.

## Permission-scoped counts
- Journal restricts inside the query before ORDER/LIMIT; any new total MUST reuse the identical WHERE (otherwise hidden-entry counts leak). GL totals/opening/running balance use the same scoped CTE (restricted user sees a consistent visible-only balance). Separate count queries must share the exact WHERE fragment; add explicit restricted-user tests. Company isolation is per-company database via `resolver.OpenAsync`.

## Filtering and export
- Changing any filter or sort resets the offset to 0. Exports ignore the page and follow filter, sort and chosen columns, need the export permission and keep the row limits; journal, cash, party and commercial lists have no export today. Page totals vs range totals must be distinguished in reports; each page is its own transaction, so postings between requests can shift pages (no snapshot token).

## Tests present / missing
- Present: `ListParametersTests`, DB tests for min stock, stock movement/export, customer groups, imports, retention; about 12 frontend tests mentioning offset.
- Missing: cross-page stability, tie ordering, GL running-balance continuity across a page boundary, permission-scoped totals.

## Future implementation item PAGINATION-1 (dependency-ready after the Codex component design is approved; not started; no agent dedicated)
1. Shared contract `Paged<T>` (`items,total,offset,limit`) + unified `ListParameters` with one max; ordering/tiebreaker tests.
2. Audit tiebreakers and sort-key indexes (company migration only with owner/DB-safety process; query-plan tests).
3. Totals for journal/cash lists via the shared scoped WHERE, with restricted-user leak tests.
4. Move `TryParse` endpoints to `ListParameters`.
5. Shared frontend Pagination component + page-state hook on the approved design (UI-1, Web and Tauri, AR RTL/EN LTR, Visual/Localization QA), then migrate copy-pasted screens incrementally.
6. GL running balance/opening efficiency across pages (keyset or snapshot token) with continuity tests.
7. Export verification (ignore page; filters, columns, permission, limits).
8. Decide whether trial balance/statements need paging (likely not: bounded by accounts).
Owner items: page-size choices and whether a snapshot token is wanted. Migrations and accounting rules are not changed by this assessment.
