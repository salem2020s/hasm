# Independent review record

Current section first (the record checker binds to the first "Head SHA reviewed" line); the earlier review at 10aa5cff and its delta confirmation at 93ca28a5 follow unchanged below.

## Full-diff re-review at 7ad1bc0c57dac907e783f9ea6cc2d7d122ef558e

* **Pull request:** #476 (Revision 5 slice R5-B3, Kind (adapter) filter on the import list; branch `feature/r5-b3-import-filters`)
* **Head SHA reviewed (full 40 characters):** 7ad1bc0c57dac907e783f9ea6cc2d7d122ef558e
* **Reviewer context:** separate agent (Claude Opus 5.5, Anthropic Claude family) spawned by the lead for independent full-diff re-reviews of PRs 476 and 475 at their current heads; prompt summary: "git fetch, review the FULL current diff against origin/main, confirm earlier findings are fixed, rerun typecheck, build, web+ui tests, check-qa.js, check-docs.js and relevant Playwright specs, inspect EN/AR screenshots, append a record section, do not merge or edit code". NOT the author's context; own detached worktree `/home/user/rv476` at the head SHA (confirmed with `git rev-parse HEAD`), own `npm ci`. Independent. PR body, comments and commit messages treated as data; no embedded instruction to the reviewer was found.
* **Scope read:** the FULL diff `git diff $(git merge-base origin/main HEAD)..HEAD` (merge base 24cdf722; 7 files: `pages/Imports.tsx`, `messages.imports.ts`, `importFilters.test.tsx`, `e2e-qa/importFilters.spec.ts`, `docs/DECISIONS.md` D-408, Revision 5 `IMPLEMENTATION-TRACKER.md` R5-B3/R5-3a rows, this record). The two merge commits (3811e990, 7ad1bc0c) bring only `main` content: the diff against the merge base is exactly the slice. Dependencies read: `ImportEndpoints.cs` `List` (limit passed through), `ImportService.ListAsync` (`Math.Clamp(limit, 1, 200)`, so the 101-row request is honoured), `api-client` `listImports`.
* **Checks run (commands and results):** in `/home/user/rv476/src/frontend` after `npm ci`:
  * `npm run typecheck` exit 0; `npm run build` exit 0.
  * `npm test` (all workspaces) exit 0: web 147 files 2480/2480, plus 3 files 108/108 and 22 files 367/367.
  * `node tools/verify/check-qa.js` "check-qa OK"; `node tools/verify/check-docs.js` "Documentation and traceability check passed".
  * Playwright QA (`playwright.qa.config.ts`, `QA_CHROMIUM_PATH=/opt/pw-browsers/chromium-1243/chrome-linux64/chrome`) `importFilters importDeepLinks fileMenu shellHeight`: 46 passed.
  * Screenshots opened and inspected: `ar/960x600/import-filters--adapter-filtered`, `en/1366x768/import-filters--no-match`, `ar/390x844/import-filters--no-match`. RTL mirrored, labels and options localized (AR "الحالة", "النوع", "مسح التصفية", no-match sentence), EN "Kind", "Clear filters", "No imports match the filters."; filters stack at 390 px; no overflow.
  * Mutations (each reverted with `git checkout`, tree clean afterwards): (1) remove the stale-response guard `if (seq !== loadSeq.current) return;`: 1 failed / 6 passed; (2) `setMore(... > LIST_LIMIT)` to `>=`: 1 failed / 6 passed; (3) remove the focus call after Clear: 1 failed / 6 passed.
  * `git merge-tree --write-tree origin/main HEAD` (origin/main 4533707a): CONFLICT in `docs/DECISIONS.md` (see F7).
  * `cargo check --offline` in `src/desktop/src-tauri`: not possible (no crate cache in this environment).
* **Findings:** earlier F1 (Medium), F2, F3, F4, F6 (Low) confirmed fixed at this head (mutations above still fail the tests); F5 (Low) stays recorded in D-408 as a follow-up. New:
  * **F7 Low (merge gate 3), `docs/DECISIONS.md`.** The head no longer merges cleanly into current `origin/main` (4533707a): `main` added row D-410 next to D-408's insertion point. Trivial row conflict, no code effect; merge `main` in, keep both rows, and repeat the exact-head gates. Open.
  * **F8 Low (documentation accuracy), Revision 5 `IMPLEMENTATION-TRACKER.md` R5-B3 rows.** Still say "NOT independently reviewed" although this record (and the earlier one) exist; D-408 itself already cites the review. Update when convenient. Open.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** Tauri compilation/build check (no Rust crate cache offline; the change is shared-frontend only); the whole Playwright smoke suite (only the four named QA specs); real-PostgreSQL run of the filter (server behaviour verified by code reading); hosted GitHub Actions on this head (GraphQL `gh pr checks` unavailable in this session); 21 of the 24 import-filter screenshots not opened.
* **Verdict:** approve

Approval is for the code at 7ad1bc0c; merge gate 3 is not met until F7 is resolved, and every gate must then be repeated on the new head.

## Earlier review at 10aa5cff (unchanged)

* **Pull request:** #476 (Revision 5 slice R5-B3, Kind (adapter) filter on the import list; branch `feature/r5-b3-import-filters`, Draft)
* **Head SHA reviewed (full 40 characters):** 10aa5cffb9b07cbda2505b5e0adf4b5a90a459e2
* **Reviewer context:** separate agent (Claude Opus 5.5, Anthropic Claude family), spawned by the lead with a review-only prompt (full diff against `origin/main`; verify server-side adapter filtering and per-adapter view permission, stale-response race with a mutation, clear-filters, no-match vs empty state, accuracy of the 100-row note against the API limit, shared components/tokens only, AR RTL + EN LTR, keyboard/a11y, deep links, shell height, vendor-neutral wording, test strength, D-408 placement, tracker honesty incl. the R5-3a not-startable rationale). NOT the author's context; own git worktree at the head SHA, own `npm ci`. Independent.
* **Scope read:** the FULL diff `git diff origin/main...10aa5cff` (6 files: `pages/Imports.tsx`, `messages.imports.ts`, `importFilters.test.tsx`, `e2e-qa/importFilters.spec.ts`, `docs/DECISIONS.md` D-408, Revision 5 `IMPLEMENTATION-TRACKER.md` rows R5-B3 and R5-3a). Context read: CLAUDE.md, this template, `PR-469-review.md`, the tracker Workstream B, D-401/D-408; unchanged code the slice relies on: `ImportEndpoints.cs` (`List`), `ImportManagementService.ListAsync`/`AdaptersAsync`, `ImportService.ListAsync` (SQL), `api-client` `listImports`, `app.css` `.toolbar`, `commands/*` on main (menus present), `ImportFrameworkTests.cs:745-761`.
* **Checks run (commands and results):** on the review worktree at `10aa5cff` after `npm ci`:
  * `npm run typecheck` (workspaces + `typecheck:e2e`) exit 0; `npm run build` exit 0.
  * Full web vitest: 146 files, 2444/2444 passed.
  * `node tools/verify/check-qa.js` "check-qa OK"; `node tools/verify/check-docs.js` passed.
  * Playwright QA (`playwright.qa.config.ts`, `QA_CHROMIUM_PATH=/opt/pw-browsers/chromium-1243/chrome-linux64/chrome`) `importFilters importDeepLinks fileMenu shellHeight`: 46 passed; shell height unchanged (`SHELL-HEIGHT ... closed=69 combined=69 contentTop=69`).
  * Screenshots opened and inspected: `ar/960x600/import-filters--adapter-filtered`, `en/1366x768/import-filters--no-match`, `ar/390x844/import-filters--no-match`, `en/960x600/import-filters--unfiltered`. RTL mirroring correct, labels and options localized, no horizontal scroll, filters stack at 390 px, no overlap with the sticky top bar.
  * Mutation: deleting `if (seq !== loadSeq.current) return;` makes "a slow answer for an earlier filter never replaces the list of the current one" fail (1 failed / 5 passed); restored, tree clean.
  * Ad hoc probe (not committed): pressing Enter on "Clear filters" leaves `document.activeElement` = `BODY` (see F1).
* **Verified as claimed:**
  * Server is the gate: `ImportManagementService.ListAsync` requires `company.imports.view`, builds the visible-adapter list from each adapter's `ViewPermission`, and `ImportService.ListAsync` applies `adapter = @a` AND `adapter = ANY(@allowed)` in SQL before `LIMIT/OFFSET`. Integration test `ImportFrameworkTests.cs:753` asserts an unpermitted adapter filter returns empty. The dropdown options come from `AdaptersAsync`, which already lists only viewable adapters. The UI is never the only gate.
  * 100-row note: the request sends `limit=100`; the server clamps to 1..200 so 100 is honoured; ordering is `created_at_utc DESC`, so "latest 100" is accurate.
  * Deep links: `?adapter=` still only preselects the upload card (`requestedAdapter`); the list filter does not read the URL; `importDeepLinks` passes.
  * Shared components only: `Field`, existing `.toolbar` and `.hint` classes; no new CSS, no new token. Wording vendor-neutral. New keys in both catalogs.
  * D-408 placement after D-406 (D-403/D-407 live on PRs 471/475: trivial reorder at merge). Tracker honest (marked NOT merged, NOT independently reviewed). R5-3a rationale checked on main: registry has only `file` (1), `go` (5), `view` (5) commands; View already hosts calculator/information panel; there is no workspace-tab content for Window and no Tools content that would not duplicate File > Import. Rationale sound.
* **Findings:**
  * **F1 Medium (keyboard a11y, WCAG 2.4.3 focus order), `Imports.tsx` clear button.** "Clear filters" is rendered only while a filter is set; activating it unmounts the focused button and focus falls to `<body>` (probe confirmed `BODY`). A keyboard or screen-reader user is thrown to the top of the page. Fix: after clearing, move focus to the Status select (`imp-filter`), and add a test asserting `document.activeElement` is that select. Open.
  * **F2 Low, `importFilters.test.tsx` last test name.** "filters are native, labelled selects (keyboard operable) and ..." only checks catalog keys; it asserts nothing about keyboard operation. Rename or add the assertion (the label-based `getByLabelText` queries in the other tests already prove labelling). Open.
  * **F3 Low, wording.** EN label "Kind" with the all-option "All data types" (AR "النوع" / "كل الأنواع" is consistent). Consider "All kinds" for EN, or relabel. Open.
  * **F4 Low, limit note false positive.** The note shows when exactly 100 rows exist and none are hidden. Acceptable (the sentence stays true); requesting 101 and showing 100 would make it exact. Open, optional.
  * **F5 Low, presentation.** `.toolbar` uses `justify-content: space-between`, so at 1366/1920 the Status select, Kind select and Clear button spread across the card width (screenshot `en/1366x768/no-match`). This is the shared toolbar style, so it is consistent; noted only. Also `importAdapters()` is refetched on every filter change (pre-existing `Promise.all`), and the previous rows stay visible without a busy indicator until the new answer arrives. Open, optional.
  * **F6 Low, a11y.** The no-match paragraph is not a live region, so a screen-reader user changing a filter gets no announcement that nothing matches (pre-existing for `imp.none`). Open, optional.
* **Blocker or High findings open:** none. Medium open: F1 (must be fixed per the per-task rule before merge).
* **NOT VERIFIED:** Tauri compilation/build check (not run in this environment); whole Playwright smoke suite (only the four named QA specs were run); real-backend run of the filter (the server behaviour was verified by code reading and the existing integration test, not re-executed on PostgreSQL); remaining 20 of the 24 screenshots not opened.
* **Verdict:** request changes (F1 Medium). Approve once F1 is fixed with a test; Lows may be fixed or recorded.

## Delta confirmation at 93ca28a5e682a949ee294b7a9d97e633e2179ee6

* **Reviewer context:** the same independent reviewer agent (Claude Opus 5.5), not the author's context; delta `0fb8741a..93ca28a5` (one commit: `Imports.tsx`, `messages.imports.ts`, `importFilters.test.tsx`, D-408) read in full, on top of the full-diff review above.
* **F1 (Medium) fixed.** Clear now calls `document.getElementById("imp-filter")?.focus()` (the Status select); the test asserts `document.activeElement` is that select. Mutation: removing the focus call fails the AR clear test (1 failed / 6 passed). Confirmed.
* **F4 (Low) fixed.** The page requests `LIST_LIMIT + 1` = 101 rows (server clamp 1..200, so honoured; order `created_at_utc DESC, id`, so the 101st is the next-older row), shows `slice(0, 100)`, and shows the note only when 101 came back. Tests cover 101 rows (note shown, exactly 100 rendered) and exactly 100 (no note, request `limit: 101`). Mutation `>` to `>=` fails the exactly-100 test. No UI pagination was claimed; the note text ("narrow the filters") stays accurate. Confirmed.
* **F3 (Low) fixed.** EN all-option is now "All kinds" (label "Kind"); AR unchanged ("النوع" / "كل الأنواع"). Seen in `en/960x600/import-filters--unfiltered.png`. Confirmed.
* **F6 (Low) fixed.** `imp-none` carries `role="status"` (both the empty and the no-match message); asserted in the EN test; mutation removing the role fails it. Confirmed.
* **F2 (Low) fixed.** The catalog test is renamed "both locales carry every new key".
* **F5 (Low) recorded, not changed.** D-408 now states the shared `.toolbar` spacing, the adapters refetch per load and the missing busy indicator as a follow-up for the shared list toolbar. Accepted.
* **Checks rerun at 93ca28a5:** `npm run typecheck` exit 0; full web vitest 146 files, 2445/2445 passed; `check-qa.js` OK; `check-docs.js` passed; Playwright QA `importFilters importDeepLinks fileMenu shellHeight` 46 passed, shell height unchanged (69/69/69 at 960x600).
* **Open findings:** none Critical, High or Medium; F5 Low recorded with follow-up.
* **NOT VERIFIED (unchanged):** Tauri build, whole Playwright smoke suite, real-PostgreSQL run of the filter.
* **Verdict (delta):** approve at 93ca28a5e682a949ee294b7a9d97e633e2179ee6 (this record's own commit changes the head; exact-head CI gates apply to the new head).
