# F-184: Transaction-table lists compute `count(*) OVER ()` over the whole filtered set and use leading-wildcard ILIKE search with no supporting index

- **Finding ID:** F-184
- **Severity:** Low
- **Classification:** Improvement opportunity (becomes Medium on companies with millions of journal entries/documents)
- **Area:** 5 Performance / scalability (query shape, missing index)
- **Source commit:** 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0

## Affected components
- `src/backend/Hasm.Infrastructure/Ledger/JournalService.cs:73-83` (`ListPagedAsync`)
- Same pattern: `Cash/CashVoucherService.cs:152`, `Cash/CashTransferService.cs:113`, `Commercial/CommercialDocumentService.cs:157`, `Parties/PartyRoleService.cs:209`
- Search predicates: `Ledger/JournalService.cs:76` (`e.number ILIKE @q OR e.desc ILIKE @q`), `Inventory/StockDocumentService.cs:128`, `Inventory/StocktakeService.cs:166`, `Parties/PartyService.cs:109`, `Inventory/CompanyInventoryService.cs:567`
- Indexes on the journal header: `CompanyDatabase/Migrations/0008_company_general_ledger.sql:439-440` (`k_ac858588` on (`c_4cb99522` date, `c_4e4c6448` status); `k_4e35cc09` on (status, branch `c_59a672dc`)); no `pg_trgm`/GIN index exists in any company migration (`grep pg_trgm|USING gin` over `CompanyDatabase/Migrations` returns nothing)

## Evidence
```
// JournalService.cs:76, 83
AND (@q::text IS NULL OR e.{JE.Number} ILIKE @q OR e.{JE.Desc} ILIKE @q)      // @q = '%' + text + '%'
SELECT {HeaderColumns}, count(*) OVER () FROM {JE.Table} e {whereSql}
ORDER BY e.{JE.Date} DESC, e.{JE.CreatedAt} DESC, e.{JE.Id} LIMIT @l OFFSET @o
```
Because the total comes from a window function, PostgreSQL must produce and count every row that passes the filter before it can return the first page; the sort key (date DESC, created_at DESC, id) is not covered by the (date, status) index, so every page request sorts the full filtered set. For restricted users the authorization predicate adds correlated `EXISTS` subqueries over `journal_line`/`journal_allocation` per candidate entry (lines 77-79), also evaluated across the whole filtered set. A `%text%` ILIKE cannot use a btree index, so text search is a sequential scan. Page size is bounded (max 500), and tables like items/units/groups are small, so only the transaction tables (journal entries, commercial/stock documents, vouchers) are at risk.

## Impact
List screens for the largest tables degrade linearly with total row count even for page 1 with no filters; a text search is a full table scan. Not a correctness issue; the 30 s command timeout bounds the damage as a failed list load.

## Recommended action
Short term: with an empty filter, take the total from an approximate or cached count or a separate `count(*)` limited by the date index; keep `count(*) OVER ()` only for filtered requests. Medium term: a keyset (date, created_at, id) cursor with an index matching the sort, and a `pg_trgm` GIN index for number/description search. An index or extension is a migration (company schema, contiguous numbering, additive Class A in the owner's migration framework proposal).

## Owner approval required
Yes for the index/extension migration (migrations need explicit approval, owner package item on standing migration authorization is still pending); no for query-shape changes.

## Confidence
Medium (query shapes and the missing indexes are verified from code and migrations; timings are not measured).

## Proposed verification tests
- Seed 2M journal entries on 5433; EXPLAIN (ANALYZE) page 1, no filter and with text filter; assert plan and time budget before/after.
- Contract tests: unchanged `total`, ordering and permission scoping for restricted users.

## Duplicate check
Searched DECISIONS, INTEGRATION-STATUS, RESTART-HANDOFF, ROADMAP, OWNER-DECISION-PACKAGE-2026-12-05 for count(*) OVER, trigram, search index, list performance: nothing (only #90/#96/#98/#101 list paging delivery and the unindexed 0043 column note in RESTART-HANDOFF, unrelated).
