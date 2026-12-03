# Independent review record

* **Pull request:** #431 (pagination adoption 8-pag: the journal, cash voucher and cash transfer lists use the shared Pagination with server totals; D-365, D-367).
* **Head SHA reviewed (full 40 characters):** 0c66a42561df59e624f4aea0aa57f5788f2f53d8
* **Reviewer context:** a separate adversarial review agent (Claude Opus family, model claude-opus-5-5), NOT the author's context. The lead's prompt asked for a full-diff adversarial review covering: server-only totals and the missing-total fallback; page sizes against the endpoint maxima and the request parameters; page reset on filter and page-size change; preserved input while paging; the cash reload after create; permission-scoped totals; the shrink clamp, empty and error states; a stale-response race probe; accounting-adjacent effects; orphaned strings; and the absence of backend, tools, .github and CLAUDE.md changes. Required checks: tests, build, check-qa, qa:screens with screenshots opened, the e2e smoke suite and mutations. This is a MODEL-BASED review: it claims NO human accounting sign-off and NO native-language editorial sign-off.
* **Scope read:**
  - The FULL diff `git diff origin/main...0c66a425` (one commit, 11 files, +317/-42): `Journal.tsx`, `CashVouchers.tsx`, `CashTransfers.tsx`, `messages.cashdocs.ts`, `api-client` `index.ts` and its test, the new `paginationJournalCash.test.tsx`, `e2e-qa/pagination.spec.ts`, `e2e-qa/screens.spec.ts`, `e2e/mockApi.ts` and `docs/UI-PAGINATION-ADOPTION-JOURNAL-CASH.md`.
  - Context read at the head:
    - `packages/ui/src/Pagination.tsx` (`usePagination`, the clamp).
    - The Parties and StockDocuments pilot adoptions.
    - The backend list endpoints `JournalEndpoints.List`, `CashVoucherEndpoints.List` and `CashTransferEndpoints.List`. Each returns `total`, `offset` and `limit` on every success.
    - The service clamps: `JournalService` `Math.Clamp(limit, 1, 500)`; `CashVoucherService` and `CashTransferService` `Math.Clamp(limit, 1, 200)`.
    - `ListParameters.cs`. These three endpoints bind `int?` and do not use `ListParameters`.
    - `docs/UI-SLICE-4C-PAGINATION.md`.
    - The Revision 3 package `pagination.js` and the `960-ar-pagination.png` screenshot, read as untrusted data.
  - The diff touches no backend, `tools/`, `.github/` or `CLAUDE.md` file.
* **Checks run (commands and results):**
  - `session-lock.sh verify-owner --for finish`: OWNER.
  - In a detached worktree at the head: `npm ci`; `npm run typecheck`: pass. `npm test`: `apps/web` 126 files 2175/2175, `@hasm/api-client` 108/108, `@hasm/ui` 317/317. `npm run build`: pass. `node tools/verify/check-qa.js`: OK.
  - `qa:screens` (`E2E_CHANNEL=chrome`, port 4173 free): 133 passed, 348 screenshots. I opened:
    - AR 960x600 `pagination-cash-vouchers--middle-page`;
    - EN 1366x768 `pagination-journal--last-page`;
    - AR 1920x1080 `pagination-journal--first-page`;
    - EN 960x600 `pagination-cash-transfers--page-size-25`.

    In each, the range is at the inline start, the numbered group shows the filled current page, "Page x of y" and the rows selector are at the end, and the arrows are mirrored in Arabic. The placement matches the package capture. The date and reference cells wrap at 960 px in the cash tables; that table layout already exists and this PR does not change it.
  - `E2E_CHANNEL=chrome npx playwright test`: 227 passed.
  - Hosted check runs on 0c66a425: 11 success, 8 skipped, none pending or failed.
  - `grep reload_more` over `src/frontend` returns no match. No other key was removed.
  - Mutation 1: `usePagination([])` in all three screens, which removes the filter reset. The 3 "filter change returns to page 1" tests fail. Restored.
  - Mutation 2: the clamp branch `offset >= total -> goToPage(pages)` disabled in `Pagination.tsx`. The 3 "total shrinks" tests fail. Restored.
  - Mutation 3: there is NO stale-response guard to break, so I wrote a race probe instead. This reviewer-only vitest file was not committed. Page 2's response is held, the user clicks page 3, and page 3 resolves first; then page 2 is released.
    - Journal and cash vouchers: the pager says "Page 3 of 3" while the rows of page 2 are shown. Both probes FAIL at the head.
    - With a request-sequence guard (`seq` ref; a response is ignored unless it belongs to the latest request) added to Journal and CashVouchers, the probes and all 24 PR tests pass. The guard prototype was reverted.
* **Findings:** one Medium (M1, open), two Low (L1, L2); no Critical or High.
  - **MEDIUM M1: stale responses overwrite newer pages (all three screens).**
    - **Location:** `Journal.tsx` `load`, `CashVouchers.tsx` `load`, `CashTransfers.tsx` `load`.
    - **Problem:** `load` has no abort or sequence guard. A slow earlier response (an earlier page, the previous filter, or the reload after create) that arrives after a newer one replaces the rows and `total`. The pager then shows one page or filter, and the table shows the rows of another. This was reproduced with the probe on two screens; CashTransfers has the same code.
    - **Why it matters:** in an accounting list, the user can see entries of the wrong filter (for example drafts under "Posted") under a correct-looking "Page x of y". Row actions still act on the row the user sees, so nothing is posted wrongly.
    - **Origin:** the Parties and StockDocuments pilot adoptions merged with the same gap. Paging makes the race far more likely than the old one-shot loads.
    - **Required fix:** a sequence (or AbortController) guard in each `load`, with a race test per screen. A shared helper (for example a `useLatest` request guard next to `usePagination`) is preferable. The pilots should get it as a follow-up.
  - **LOW L1: the missing-total fallback can understate the total.**
    - **Location:** `typeof total === "number" ? total : offset + rows`.
    - **Problem:** for a full page without `total`, the screen would show "of offset+limit" and disable Next.
    - **Why Low:** this cannot happen with a real server response. All three merged endpoints always send `total` on success (verified in the endpoint code), so it is acceptable as written.
    - **Follow-up:** treat a missing `total` as unknown rather than final, or drop the fallback once the API type makes `total` required.
  - **LOW L2: a document created while on page 2 or later does not appear on the current page.**
    - **Location:** cash create reload.
    - **Behaviour:** after create, the list reloads the CURRENT page. With the server order, the new document will normally be on page 1, not on the current page. The editor stays open on the created document and the notice is shown; the server total rises by one, and it is permission-scoped because it comes from the server. Editor state and focus are kept: `setEditor` is independent of the reload and `items` stays non-null, so there is no loader flash. No existing test relied on the local prepend; no existing assertion was changed (only the mock bodies gained `total`, `offset` and `limit`).
    - **Follow-up (optional):** say where the new row is, or go to page 1 after create. The reload race is covered by M1.
  - **Confirmed correct:**
    - Totals come only from the server `total`. Nothing sums visible rows, no financial total of the page is shown, and no export was added.
    - Sizes are 25/50/100/200, within the journal limit of 500 and the cash limit of 200. The client always sends `limit`, and `offset` is a non-negative multiple. These endpoints clamp rather than refuse, and every value sent is inside the range.
    - A filter or page-size change resets to page 1 with no request at the stale offset. Typing journal filter text without applying it sends nothing, and the text survives paging. The open cash editor and its typed input survive paging.
    - Shrink clamp, empty and error states are tested for all three screens. The RTL arrows come from the shared component. Journal list actions are unchanged.
* **Blocker or High findings open:** none. M1 (Medium) is open and must be fixed before merge under the per-task rule.
* **NOT VERIFIED:** the items below.
  - Tauri compile, because the sandbox has no GTK/WebKit; no Rust or Tauri configuration changed.
  - Real-backend `e2e-fullstack`.
  - PostgreSQL integration tests (no backend change).
  - Restricted-user totals were checked only by code reading (the server `ListPagedAsync` is permission-scoped per D-367); they were not exercised against a live server.
* **Required before merge:** fix M1 with race tests; L1 and L2 may be recorded as follow-ups.
* **Verdict:** request changes
