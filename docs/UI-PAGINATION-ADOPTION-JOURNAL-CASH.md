# UI pagination adoption 8-pag: journal list, cash voucher list, cash transfer list

Status: implemented on `feature/ui-pagination-adoption-journal-cash` (Draft PR; independent review required before any merge). Builds on slice 4c (`docs/UI-SLICE-4C-PAGINATION.md`), D-365 (sizes 25/50/100/200, default 50) and D-367 (permission-scoped `total`, `offset`, `limit` of the three lists). No backend, migration or API contract change; no new decision.

## What changed
- `Journal.tsx`, `CashVouchers.tsx`, `CashTransfers.tsx`: the shared `Pagination` / `usePagination` replace "Load more" and the fixed limits (cash: 100 per request, appended). Each request now sends `offset` and `limit` of the pager and shows the SERVER `total` ("a-b of n", "Page x of y"); nothing is counted on the client.
- Reset to page 1 on any filter change (journal: the APPLIED filters, so typing in the filter form does not page; cash: status, kind, account). Page size change returns to page 1. The pager state lives in the list screen, so filters, the unapplied filter text, an open cash editor and its typed input are untouched by paging (tested). Opening a journal entry and returning keeps the page.
- Total shrinking while on the last page: the shared clamp moves to the last existing page (tested for all three).
- Cash lists: after the editor creates a document the list is reloaded from the server (previously the new row was prepended locally, which would break the page size and total); an edited document on the page is replaced in place.
- `api-client`: `listJournal` accepts `limit` (the backend already supported it; `offset` existed). Cash list calls already took `limit` and `offset`.
- Removed the now unused string `cashd.reload_more`.
- Page sizes: the shared sizes 25/50/100/200 are all within both server maxima (journal 500, cash 200), so nothing is hidden on the cash screens; a test asserts that the offered sizes and every request limit stay within the endpoint maximum.
- Mock handlers (`e2e/mockApi.ts` journal list, one cash voucher route in `e2e-qa/screens.spec.ts`) only gained the new response fields; no assertion changed.

## Findings
- No grand totals: none of the three lists shows a total of the visible rows (the journal list shows each entry's own base total; the cash lists each document's total or amount), so there was nothing to relabel. No page sums were added.
- None of the three lists has an export; none was added.
- The journal editor (slice 3a) and the guide (slice 7b) are not modified.

## Deviations
1. A list response WITHOUT the server `total` is invalid: the screen shows the generic error with Retry (`requireTotal`, apps/web `components.tsx`); no total is ever estimated on the client (review L1; chosen over hiding "of n" because an understated count would hide rows). Existing test mocks of the journal and cash lists gained `total` (only that field).
2. The cash lists keep their filter-aware "no rows" table row and also show the pagination bar (which then says "No records", controls disabled).
3. Journal: the list keeps showing the previous page while the next one loads (no separate loading state), as for Parties.

## Tests
- `apps/web/src/paginationJournalCash.test.tsx` (24 tests): for each screen, Arabic RTL and English LTR, first/last/next/previous, page size change (and that the offered sizes and limits stay within the endpoint maximum), filter reset to page 1 and filter preserved when paging, total shrink on the last page, empty state, error state; unapplied journal filter text and an open cash editor survive paging.
- `packages/api-client/src/index.test.ts`: paging parameters of the three list calls.
- Visual: `e2e-qa/pagination.spec.ts` now covers the three lists (AR and EN; 1920x1080, 1366x768, 960x600; first, middle, last page, size 25) and asserts the mirrored arrows; screenshots were opened and compared with the Revision 3 package `pagination` captures: same bar placement, range at the inline start, numbered group with the filled current page, "Page x of y", rows selector at the end, mirrored arrows in Arabic. Deviations from the package are those of slice 4c.
- Not run: real-backend `e2e-fullstack` (no list paging scenario exists), Tauri compile check (Linux sandbox lacks the GTK/WebKit libraries; no Rust or Tauri configuration changed), PostgreSQL integration tests (no backend change).

## Review 1 follow-ups (M1, L1, L2)
- M1 latest-wins: `useLatestRequest()` (`packages/ui/src/Pagination.tsx`, one implementation). `const live = begin()` before a request and `if (!live()) return` after every await, before rows, total, error or notice state. A superseded response (older page, filter or reload, including the reload after a create) and any response after the screen was left are ignored, failures included. Applied to the journal, cash voucher, cash transfer, Parties and Stock documents lists. The api-client takes no AbortSignal, so this is a sequence guard only.
- Tests: `paginationRaces.test.tsx` (25: stale page, stale filter, stale failure, response and a 401 after leaving the screen for all five lists; stale reload after a create for both cash lists; missing total for the three lists) and two hook tests in `Pagination.test.tsx`. Mutation: with the guard replaced by `() => true` all 22 race tests failed; restored.
- L2: after a create the list reloads the CURRENT page (the new row may be on page 1; the existing "created" notice tells the user). Tested.
