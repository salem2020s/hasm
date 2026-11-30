# Independent review record

* **Pull request:** #322, W1-S4 compact filters and optional columns on more screens (branch `feature/w1-s4-filters-columns-more-screens`). Delta re-review after the fixes for review 1 (head 41f26ba0a41570e0a59c6887b9f40755030658ed).
* **Head SHA reviewed (full 40 characters):** adc1c38e45c982d906b40dc880b41d58d17e326f (base origin/main 2d44b80e00b9320e5d3208237ecff01d0fdc97a3; unchanged since review 1 and already an ancestor of the head, so no merge of `main` was needed)
* **Reviewer context:** separate agent (independent reviewer, not the author's context); model family Claude Opus. Prompt (summary): "Independent delta re-review of PR 322 head adc1c38e; verify each fix of review 1 (MEDIUM-1 classification effective/origin, LOW-1 empty-row colSpan, LOW-2 commercial documents date, LOW-3 RTL narrow e2e) is genuine by mutation (effective optional again; stock documents empty-row colSpan fixed at 8; commdocs date optional), each must fail a committed test; D-295 accurate; no new issues; no test weakened; main did not move; roadmap --check; review the delta 41f26ba0..head and sanity-check the full diff vs origin/main; targeted vitest, typecheck, Playwright view-menu."
* **Scope read:** the delta `git diff 41f26ba0..adc1c38e` in full (8 files: DECISIONS.md D-295, docs/review-records/pr-322-w1s4-review-1.md, StatementMapping.tsx, CommercialDocuments.tsx, classificationUx/commercialDocuments/stockDocuments tests, e2e/view-menu.spec.ts); full diff vs origin/main by stat (20 files, +440/-51; the 19 files of review 1 plus the review record), the rest reviewed in full in review 1 and unchanged since.
* **Checks run (commands and results), in a temporary worktree at the head SHA (removed afterwards):**
  * `npm ci` (src/frontend): OK.
  * `packages/ui: npx vitest run src/ViewPreferences.test.tsx`: 13/13 passed.
  * `apps/web: npx vitest run classificationUx commercialDocuments stockDocuments accounts inventory stockBalances`: 9 files, 206/206 passed.
  * `npm run typecheck` (all workspaces + e2e): exit 0.
  * `node tools/roadmap/generate.js --check`: CHECK OK.
  * Playwright `e2e/view-menu.spec.ts` with local Chromium 1243 via a TEMP uncommitted config (port 4197, temporary uncommitted port edit of e2e/mockApi.ts, reverted): 10/10 passed, including the new W1-S4 Arabic RTL narrow test.
  * D-295 across all remote branches: present only on this branch (unique).
  * Mutations (each reverted, tree clean afterwards): (a) classification `effective` optional again -> 1 fail (classification view-preferences test); (b) stock documents empty-row `colSpan={8}` -> 1 fail ("the empty-list row spans exactly the visible columns"); (c) commercial documents `date` optional -> 1 fail (commdocs view-preferences test). All caught.
  * Hosted Actions on adc1c38e (`gh api .../check-runs`, at review time): ci-guard, dependency-scan, docs-traceability, guard-selftest, secret-scan success; frontend-build-test, e2e-smoke, e2e-fullstack, desktop-build, picomatch jobs still in progress.
* **Findings (status of review 1):**
  * **MEDIUM-1: fixed.** `SM_COLUMNS` now has `effective` required; `type` and `origin` stay optional. The test asserts `effective` is a required (disabled) checkbox and the header stays visible; mutation (a) caught.
  * **LOW-1: fixed.** New stock documents test asserts the empty-list cell colspan equals the header count with three optional columns hidden; mutation (b) caught.
  * **LOW-2: fixed.** Commercial documents `date` is now required, consistent with stock documents; test updated (date moved to the required list, stored hidden set `["branch","party"]`); mutation (c) caught.
  * **LOW-3: fixed.** New e2e at 390px Arabic RTL on the chart of accounts: dir=rtl, filter toggle collapses (aria-expanded false), column popover within the viewport, Arabic label. Passed locally.
  * **D-295:** text accurately reflects the new required/optional sets for classification (effective required, with the reason) and commercial documents (date required, with the reason); rest unchanged.
  * **Tests weakened:** none. The two changed tests move a column from the optional list to the required list and add an assertion; no assertion, test or expected count removed.
  * **New issues:** none. The committed review record `docs/review-records/pr-322-w1s4-review-1.md` matches the review-1 record verbatim.
* **Blocker or High findings open:** none. Medium open: none.
* **NOT VERIFIED:** hosted GitHub Actions completion on the head SHA (several required jobs still in progress at review time; must be verified with `verify-head.js` before merge); full frontend regression suite and production build; Tauri build check (hosted desktop-build pending); manual visual review.
* **Verdict:** approve (all review-1 findings genuinely fixed and mutation-verified; no Critical/High/Medium). Merge remains subject to the exact-head CI gate.
