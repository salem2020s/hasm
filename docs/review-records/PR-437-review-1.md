# Independent review record

* **Pull request:** #437
* **Head SHA reviewed (full 40 characters):** acf32ba6f4148490116cb4634f6da501b3af9e5a
* **Reviewer context:** separate review agent (Claude Sonnet 5.5 family, claude-sonnet-5-5), fresh context, not the author. Prompt: independent full-diff review of PR 437 (correctness, tests not weakened, D-374 uniqueness, protected files, UI standard, Web/Tauri parity, visual QA per docs/VISUAL-LOCALIZATION-QA.md).
* **Scope read:** the full `git diff origin/main...acf32ba6` (8 files: CommercialDocuments.tsx, api-client index.ts and test, commercialDocuments.test.tsx, uiRemediationSlice4.test.tsx, e2e-qa/pagination.spec.ts, DECISIONS.md D-374, docs/UI-SLICE-8a-COMMERCIAL-DOCUMENTS.md); all callers of `listCommercialDocuments` (git grep over src).
* **Checks run (commands and results):**
  * Worktree at the exact head; `npm run typecheck` (all workspaces + e2e): no errors.
  * `vitest run` commercialDocuments.test.tsx + uiRemediationSlice4.test.tsx: 114 passed.
  * Full apps/web vitest: 2202 passed. packages/api-client vitest: 108 passed.
  * `playwright test -c playwright.qa.config.ts pagination.spec.ts` (E2E_CHANNEL=chrome, QA_CHROMIUM_PATH=/usr/bin/google-chrome, port 4173 was free): 36 passed (includes commercial-documents in ar/en at 1366x768, 960x600, 1920x1080), 144 screenshots.
  * Screenshots opened and inspected: ar 1366x768 first-page, en 1366x768 last-page, ar 960x600 middle-page, en 960x600 first-page (commercial documents).
  * Visual observations: 1366x768 AR (RTL) and EN (LTR): compact rows, sticky header, gross column at the end edge, status chips and View buttons visible, pager shows range "1-50 من 137" / "101-137 of 137", page numbers, "Page n of 3", rows-per-page select = 50, arrows mirrored in RTL; no overlap. 960x600 (both locales): the table is wider than the card, so it scrolls horizontally inside the table region; status and View columns are cut at the edge until scrolled, branch and number cells wrap onto 2-3 lines; the pager stays fully visible and correct, no page-level horizontal scroll seen.
  * Static review: D-374 present only on this branch (git grep over origin branches and origin/main); no protected files touched (no .github, tools/verify, CLAUDE.md, policy JSON); only caller outside tests is CommercialDocuments.tsx; `searchCommercialDocuments` untouched.
* **Findings:**
  * Low: 960x600 layout wraps ids/branch text and clips Status/View behind in-region horizontal scroll (same DataTable behaviour; no data loss, scrollable region is labelled and focusable). Accept or tune column widths in a later UI pass; no new key needed.
  * Low: the test title says "sort-free headings" but nothing asserts it; cosmetic.
  * Info: page-size expectation 25 -> 50 is legitimate (new shared Pagination default 50, per the stated design; the 25 value was the removed local `PAGE` constant); the e2e added row asserts 1-50/137, 3 pages, size 25. Stale-response handling is correct (live() checked after the awaited total check, in the party lookup and in both catch blocks; a stale response lacking `total` is dropped in the catch). Fail-closed on missing total verified by a test. Filter change returns to page 1 via usePagination deps, verified by test.
* **Blocker or High findings open:** none (no Critical, High or Medium found)
* **NOT VERIFIED:** hosted CI on the head SHA (verify-head not run); backend tests (frontend-only change); Tauri build check; screenshots of the other viewports/locales beyond the four listed (pass in the e2e run but were not all opened); other jobs of the full qa:screens suite beyond pagination.spec.ts; mobile widths.
* **Verdict:** approve
