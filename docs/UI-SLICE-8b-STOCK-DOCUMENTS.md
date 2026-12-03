# UI slice 8b: stock documents list on the shared DataTable

Roadmap slice 8 (incremental module adoption), decision D-378. Frontend only: no backend, migration, schema or accounting change; Web and Tauri share the one implementation.

## Module choice
After 8a (commercial documents) the roadmap order continues with stock receipts. The chart of accounts is a tree and the trial balance a bounded report (not paged). The stock documents list already used the shared Pagination (4c), `usePagination`, `useLatestRequest` and, in the editor, the shared Tabs; its endpoint returns the exact `total`. Only the hand-written `<table>` and the unchecked total remained.

## What changed
- `StockDocuments.tsx` list: `DataTable` (labelled focusable region, sticky header, compact density, numeric line-count column at the end edge, empty state, existing column chooser kept; the actions header is visually hidden text) in place of the plain table. Row markup, test ids, filters, debounce and editor are unchanged.
- `requireTotal`: a list response without a numeric `total` fails closed (error state with Retry); the total is never guessed.
- Already present and kept: page reset on any filter change (`usePagination([...filters])`), stale-response protection (`useLatestRequest`), default page size 50 (D-365).
- Tabs: unchanged (editor tabs); the list is a simple screen and gets none.

## Tests
`stockDocuments.test.tsx` (all 31 pass: existing assertions kept, including column-chooser alignment and empty-row colspan; two new tests: DataTable region/density/numeric alignment, fail-closed total), `paginationRaces`, and `e2e-qa/pagination.spec.ts` (stock documents, AR and EN, viewports; screenshots inspected).

## Not run / limits
Tauri compile check not run in the Linux sandbox (no Rust or Tauri change). No PostgreSQL tests (no backend change). Offset paging can shift under concurrent changes (unchanged known limit).
