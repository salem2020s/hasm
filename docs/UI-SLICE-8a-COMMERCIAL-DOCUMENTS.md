# UI slice 8a: commercial documents list on the shared DataTable and Pagination

Roadmap slice 8 (incremental module adoption), decision D-374. Frontend only: no backend, migration, schema or accounting change; Web and Tauri share the one implementation.

## Module choice
The roadmap lists accounts, invoices, stock receipts, trial balance. The chart of accounts is a tree and the trial balance a bounded report (PAGINATION-ASSESSMENT: not paged); stock documents already use the shared Pagination (slice 4c). The commercial documents list (the invoice and order family) is the first module in that order whose endpoint already returns the exact `total`, so it is adopted here.

## What changed
- `packages/api-client`: `listCommercialDocuments` returns the page `{ documents, total }` (same request URL).
- `CommercialDocuments.tsx` list: `DataTable` (labelled focusable region, sticky header, compact density, numeric gross column at the end edge, empty state, the existing column chooser kept) plus `Pagination` (range, page numbers, page size 25/50/100/200, default 50). `usePagination([type, status, branch])` returns to page 1 on any filter change; `useLatestRequest` drops stale responses (also for the party-name lookup); a response without a numeric `total` fails closed (`requireTotal`).
- Tabs: unchanged. The editor already uses the shared Tabs (Document, Lines, History); the list is a simple screen and gets none.
- Compact input sizing and accessible active-tab styling come from the shared components, unchanged.

## Tests
`commercialDocuments.test.tsx` (existing assertions kept; page-size expectation 25 -> 50 and mock shape updated; new paging and fail-closed total tests), `uiRemediationSlice4.test.tsx` (mock shape), `packages/api-client` index test (page shape), `e2e-qa/pagination.spec.ts` (commercial documents, AR and EN, three viewports: first, middle, last page, page size 25, arrow mirroring).

## Not run / limits
Tauri compile check not run in the Linux sandbox (no Rust or Tauri change). No PostgreSQL tests (no backend change). Offset paging can shift under concurrent changes (unchanged known limit).
