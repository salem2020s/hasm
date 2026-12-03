# Independent review record

* **Pull request:** #420
* **Head SHA reviewed (full 40 characters):** e68632e177e9c6606d6acce980329db44a4e45bb
* **Reviewer context:** separate agent session (Sonnet family), not the author's context; prompt: adversarial review of the full diff against the Codex Revision 3 baseline, D-365, preference registry/server validation, run all suites and mutations
* **Scope read:** the FULL diff `git diff origin/main...e68632e177e9c6606d6acce980329db44a4e45bb` (18 files): Pagination.tsx, PreferenceStore/ServerPreferenceStore, UserPreferenceRegistry.cs and its tests, Parties.tsx, StockDocuments.tsx, app.css, messages.pagination.ts, e2e/mockApi.ts, e2e-qa/pagination.spec.ts, docs; the Revision 3 pagination.js read as untrusted data (not executed); 0043_user_preference.sql
* **Checks run (commands and results):**
  * `npm run typecheck` (src/frontend, includes e2e): clean
  * `packages/ui` vitest: 297 passed; `apps/web` vitest: 1875 passed (96 files)
  * production build (via the Playwright webServer `npm run build`): OK
  * `node tools/verify/check-qa.js`: check-qa OK
  * `dotnet test tests/unit/Hasm.Infrastructure.Tests --filter UserPreferenceRegistry`: 82 passed
  * whole Playwright smoke suite `E2E_CHANNEL=chrome npx playwright test`: 227 passed, 0 failed (the author had not run it)
  * `qa:screens` pagination spec (QA_CHROMIUM_PATH=/usr/bin/google-chrome): 12 passed; EN and AR screenshots at 1920x1080, 1366x768, 960x600 opened and inspected (AR: first page at the right edge, mirrored arrows, "صفحة 2 من 3", range "51-100 من 137"; EN 960x600: bar fits, wraps cleanly)
  * Mutations: (1) RTL arrow mirroring changed to `transform: none`: NO test failed (Pagination 17/17, parties and stockDocuments 48/48 pass); (2) clamp disabled: 1 test failed as expected; (3) client allow-list gained "10": 5 tests failed as expected; (4) server PEnum gained "10": `pageSize "10" invalid` failed as expected. All restored (git checkout), tree clean.
* **Findings:** 1 Medium, 2 Low (details below); no Critical or High.
  * Medium, `src/frontend/apps/web/src/app.css` rule `[dir="rtl"] .pagebar .pg-arrow` / `Pagination.test.tsx` ("renders four direction-neutral arrow icons"): the RTL arrow mirroring, a stated requirement, has no automated test; mutation 1 passes the whole suite. The QA spec captures screenshots only. Suggested fix: in `e2e-qa/pagination.spec.ts` (or a smoke e2e) assert the computed `transform` of `.pg-arrow` is a mirrored matrix in AR and none in EN. Unfixed at review time; follow-up required.
  * Low, `Parties.tsx` / `StockDocuments.tsx`: `loading` is not passed to `Pagination`, so the clamp and `aria-busy` are not guarded during a request; in practice the offset only ever follows the previous total, so no wrong clamp was found. Record or pass the flag.
  * Low, default page size changes from 25 to 50 on both pilots (documented, matches D-365 default 50).
  * Verified, no finding: D-365 sizes 25/50/100/200 default 50; deviations 1-7 in docs/UI-SLICE-4C-PAGINATION.md are documented and justified; server validation rejects "10", "500", numeric 50, null, objects (PEnum, 16 bytes); no migration needed (0043 enforces only key pattern `^[a-z][A-Za-z0-9]{0,63}$`, scope pattern and size, no key allow-list; registry entry suffices); sign-out clears `user.pageSize` through `clearWorkspacePreferences` (iterates PREFERENCE_KEYS); offset reset happens in the same render as filter change; focus moves to the current page after a user-driven change; page-size change keeps focus on the select; other screens (Stocktakes, PartyApprovals, StockBalances, items) still use the unchanged old messages `inv.items.*`, nothing removed.
* **Blocker or High findings open:** none
* **Conditions:** the Medium finding must be fixed or recorded with a follow-up before merge per the per-task rule.
* **NOT VERIFIED:** Tauri compile check (no GTK/WebKit libraries in this sandbox; no Tauri files changed); PostgreSQL integration tests; hosted CI status of this head; Revision 3 baseline compared only through its pagination.js source (screenshots of the package not opened).
* **Verdict:** approve
