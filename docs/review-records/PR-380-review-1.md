# Independent review record

* **Pull request:** #380 (UI remediation slice 4: `useLoadRetry` + shared `ErrorState` rollout, F-008 sidebar label wrap, RTL mobile drawer fix, D-334)
* **Head SHA reviewed (full 40 characters):** 1c2e6994bdd73812580d5772b80d5c073f69bba2
* **Reviewer context:** a separate subagent session (Claude, Anthropic Claude model family, Opus 5.5), not the author's context. The prompt asked for an adversarial, read-only review of the FULL diff `git diff origin/main...origin/feature/ui-remediation-slice-4` (merge base 36591b1f). It asked for real verification of each changed page (two-loader pages, Retry callbacks, `useLoadRetry` semantics, the skip list), the RTL drawer fix on main and head, F-008 at 1366/1920/mobile in en/ar, `qa:screens` before and after, typecheck/build/tests/e2e and the mobile specs with wide fonts, mutation checks of the new tests, and the D-334 placement and protected files. The work used scratch git worktrees only. Nothing was pushed or merged.
* **Scope read:** the full diff: 36 files, +265/-82 (31 pages, `components.tsx`, `app.css`, `mobile-shell.spec.ts`, `uiRemediationSlice4.test.tsx`, `docs/DECISIONS.md`). I also read the loaders of every changed page, the PR description and its skip list, and these skipped pages: Settings, Profile, AttachmentsPanel, StockAdjustmentPanel, Security, FlowModePolicy, NegativeStock and InventoryAccounting.
* **Checks run (commands and results):**
  - Head: `npm run typecheck` gave 0 errors. `npm run build` was OK. `npm test` passed 1756 + 107 + 221 tests (89 + 3 + 12 files).
  - Real e2e (`playwright test` with a temporary config that points at the local chromium 1243): **173 passed**.
  - Mobile specs (auth, shell, forms, reports) with wide fonts injected into `index.html` (DejaVu Sans, 0.04em letter-spacing; reverted afterwards): **80 passed**.
  - The head `mobile-shell.spec.ts` was run against **main's** CSS. The two Arabic drawer tests **fail** there (right edge 666 > 361 at 360px and 732 > 413 at 412px). The new assertion is real, and the bug exists on main.
  - Throwaway Playwright harness with wide fonts. Phones at 320/360/390 in en/ar, drawer open with Company Management expanded:
    - Head: the Arabic drawer sits inside the viewport (320: x 48 to 320; 360: 54 to 360; 390: 70 to 390). Focus starts on the close button and Tab stays in the drawer. There is no horizontal scroll, every row is at least 44px, no label is clipped and the icons are centred.
    - Main: Arabic could not even click a drawer item (timeout, because the drawer is off-screen).
    - Desktop at 1366/1920 in en/ar: the sidebar is the same 240px wide at the same x on main and head, so desktop RTL is unaffected.
    - On main, «Company Management» is clipped (ellipsis) in English. On head it wraps to 2 lines and the row grows about 10px. Arabic is not clipped on either.
  - `npm run qa:screens` (QA_CHROMIUM_PATH) on head and main: 84 vs 84 screenshots, 12 identical and 72 differing. Every diff bounding box is inside the sidebar strip (en x 6 to 234, ar x 1245+ / 1799+). The one larger box (en 1920 chart-of-accounts error) is the sidebar plus the submenu shifting down.
  - **Opened:** 18 full side-by-side pairs or composites plus 16 sidebar crops in 2 montages. These cover chart-of-accounts error (en/ar, 1366 and 1920), company settings (en/ar, both sizes), dashboard, journal long text, trial balance, view menu, walkthrough, learning panel and the new-account dialog. I also opened the harness shots desktop-en-1366 (head and main), phone-ar-320 and phone-en-320 (head).
  - **Opened, findings:** the English label wraps cleanly. The chevron stays vertically centred and the active state is unchanged. Arabic top-level rows sit about 1px lower than on main. Nothing is clipped.
  - **Mutation checks on `uiRemediationSlice4.test.tsx` (34 tests):**

    | Mutation | Result |
    |---|---|
    | Remove Retry wiring on Currencies | 1 test fails, so it is caught |
    | Remove `h.focus()` | Focus test fails, so it is caught |
    | Drop the `if (!busy)` guard in ErrorState | Busy/no-double-reload test fails, so it is caught |
    | Remove `setBusy(true)` | Fails, so it is caught |
    | Remove `setAttempt(n+1)` | All 34 tests still pass, so the mutant **survived** |

  - Additional review tests (not committed):
    - Currencies: a Retry that succeeds clears the ErrorState and focuses the H1. Passed.
    - Parties race test (see M1): reproduced a stuck page.
    - Pages with two loaders where the reference load fails and the list load succeeds: StockDocuments and Parties sit on "Loading" forever on **both main and head**. This is pre-existing.
  - Hooks order: no early return comes before `useLoadRetry` in any changed component (scripted scan).
  - Protected files: none touched. D-334 sits directly after D-333.
  - PR checks on the head SHA: every check run completed with success (or was skipped by path filter).
  - `GET pulls/380`: mergeable=false, mergeable_state=dirty. `git merge-tree` shows a conflict in `docs/DECISIONS.md` against the new main ca9215f7 (D-336 from PR 379).
* **Findings:**
  - **M1 (Medium, regression on the new Retry path). `pages/Parties.tsx` `loadCaps`.**
    - The refactor added `setLoadError(null)` on a successful capabilities load. Retry runs `Promise.all([loadCaps(), load()])` concurrently.
    - When the party list fails quickly and the capabilities call returns later, the later success clears the list's error while `rows` is still null. The page then shows `Loading` forever: there is no Retry button and no further load, because the debounced effect's dependencies did not change.
    - Reproduced in a component test: initial caps succeed and the list fails, giving ErrorState. On Retry, caps resolves after 150ms and the list rejects immediately, and the page is stuck on Loading. Main never cleared the error from the caps loader, so this exact path is new. The same can happen at mount if caps takes longer than the 250ms debounce plus the list's failure time.
    - Fix: do not clear `loadError` in `loadCaps`. Better, keep separate refs and list errors and render ErrorState when either is set.
  - **L1 (Low, pre-existing, the author flags it). Two-loader pages** (Parties, StockDocuments, Stocktakes, InventoryItems, CommercialDocuments).
    - A failed reference load is wiped by the list loader's `setLoadError(null)`, so the page shows "Loading" forever. The new ErrorState and Retry are never reached in that case. I verified this on StockDocuments and Parties, on main and head.
    - The per-page tests pass only because the fake client has no list method, so the list call fails too. The realistic case where only the references fail is not tested.
    - Recommend the same separate-error fix as M1, in this slice or as a named follow-up.
  - **L2 (Low, rollout completeness).** `pages/InventoryAccounting.tsx:48` is a routed full page (`/inventory/accounting`). It still returns a bare `<Banner kind="error">` with no title when its load fails (`!data && error` can only be a load error). The PR's skip list files it under "field/validation/save errors", which is inaccurate. NegativeStock's banners are inside tabs, so skipping them is defensible, but the stated reason is equally inaccurate. Fix: 2 lines with `ErrorState` and `useLoadRetry`, or record a follow-up.
  - **L3 (Low, test gap).** The `attempt` re-announce is untested (the mutant survived). No page test shows that a successful Retry actually recovers the page, so a loader that never clears its error would still pass. Add one success-recovery assertion to the hook harness or a page, plus an assertion that the alert text node is re-created on a repeated failure.
  - **L4 (Low, cosmetic).** The new `line-height` and `padding-block` on `.menu-label` move single-line sidebar labels about 1px. This is why all 72 shell screenshots differ, including Arabic. It is acceptable, but the PR text "AR rows unchanged" is slightly inaccurate.
  - **Info.** `useLoadRetry` checked clean:
    - `retried` is a ref and the effect has no timers, so there is nothing to leak.
    - A `setState` after unmount in `finally` is harmless in React 18+.
    - The effect runs on every render, but it is cheap and returns early.
    - StrictMode double-invokes only the pre-existing load effects.
    - The refactored callbacks keep the same dependencies as before (`auth.api`, `auth.handleError`), so there is no new effect loop or extra mount fetch.
  - **Info.** The RTL drawer fix is correct and scoped inside the mobile media query. It needs no `visibility` (`.is-open` supplies it), the transition is unaffected, and desktop RTL is unchanged.
* **Blocker or High findings open:** none.
* **Medium open:** M1 (must be fixed under the per-task rule).
* **NOT VERIFIED:**
  - Tauri `cargo check` was not run (no `src-tauri` change).
  - A real Android/iOS device and the CI runner's actual fonts (fonts were emulated only).
  - The CommercialDocuments refs-fail/list-ok case was not separately confirmed (my probe checked only for any `role=alert`, so the result is ambiguous).
  - Exact-head gates after the needed merge of main: the PR is currently conflicting.
* **Verdict:** request changes. Fix M1, the small Parties change. L1 to L4 are recommended (L1/L2 cheaply in this slice). Then merge main to resolve the DECISIONS.md conflict and repeat the exact-head gates.

## Delta confirmation of 6da5b918

* **Reviewer context:** separate subagent session (Claude, Anthropic Claude model family, Opus 5.5), not the author's context. Read-only, scratch worktrees (wt380d = head 6da5b918, wt380m = main ca9215f7). Full diff `origin/main...origin/feature/ui-remediation-slice-4` re-read (38 files). Nothing pushed or merged.
* **Merge / drift:** the merge base is origin/main ca9215f7 itself. `git diff origin/main 6da5b918` contains only the slice's 38 files. DECISIONS.md: the only change is the D-334 row, inserted between D-333 and D-336; the D-336 text is byte-identical to main. No protected file (CLAUDE.md, .github/**, tools/verify/**) was touched. PR 380 is mergeable=true, state=clean. Check runs on 6da5b918: 11 success, 8 skipped (path filters), none pending or failed. This was not run with verify-head.js; the lead must run it.
* **Code (five two-loader pages and InventoryAccounting):**
  - The reference loaders set and clear only `refError`. The list loaders set and clear only `loadError`. The page shows `loadError ?? refError`. Retry runs `Promise.all([refs, list])`, and `ready` requires all data present and no shown error.
  - CommercialDocuments: a branch failure stays a silent convenience, as before. It is not an error.
  - The callbacks keep the same dependencies as before, so there is no new effect loop and no extra mount fetch.
  - `useLoadRetry` is called before every early return.
  - InventoryAccounting: `setError(null)` is cleared only after a successful `getInventoryAccounting`. Its other callers are the post-save reload, where the error was already null, and the conflict "reload latest" button, where clearing a stale form error together with `errors` is consistent. `ready = !!data`. Correct.
* **Own property harness:** `/tmp/claude-0/-home-user-hasm/ce8fa083-f59a-55ef-acec-132880296ad1/scratchpad/zzReviewHarness.test.tsx` (not committed).
  - Pages: Parties, StockDocuments and CommercialDocuments.
  - Combinations: list ok/fail × refs ok/fail × late side (refs 400ms or list 400ms, versus the 250/150ms debounce).
  - Retry outcomes: fix both, fix none, and, when both failed, fix only the list or only the refs. Then a second Retry with everything fixed.
  - Assertions:
    - exactly 1 list call and 1 reference call per loader on mount;
    - never `p.loading` after things settle;
    - ErrorState whenever any load failed;
    - after a fixing Retry: no ErrorState, and the H1 has focus;
    - Retry is busy=false after a failed Retry;
    - no further requests during 800ms (no loop);
    - exactly 2 list calls after one Retry.
  - Result: **54/54 pass on the head.**
  - Sensitivity checks:
    - Parties from 1c2e6994 (the M1 code): 6 failures, so M1 would have been caught.
    - Mutant "no setRefError(null) on caps success": 10 failures.
* **Mutation check of the author's tests (uiRemediationSlice4.test.tsx, 47 tests):**
  - shownError = loadError (all 5 pages): **caught** (5 failures).
  - Remove setAttempt: **caught** (1 failure).
  - Remove h.focus(): **caught** (2 failures).
  - Remove the refError clear on Retry (Parties): **SURVIVED**. No author test shows that a references-only failure recovers after Retry. My harness catches it. This is a test gap only; the code is correct (L-a).
  - The new e2e line in mobile-shell catches the RTL drawer regression: with the CSS rule removed, 2 of 13 fail.
* **Runs on the head:**
  - Typecheck: OK.
  - Build: OK.
  - Frontend tests: 1769 / 107 / 221 passed (89 + 3 + 12 files).
  - Real e2e (temporary config with executablePath /opt/pw-browsers/chromium-1243/chrome-linux64/chrome): **173 passed**.
  - Mobile auth/shell/forms/reports with wide fonts injected into index.html (DejaVu Sans, letter-spacing 0.04em; reverted afterwards): **80 passed**.
* **qa:screens, head and main:** both runs 32 passed. Of 84 PNGs, 12 are identical and 72 differ.
  - Diff bounding boxes:
    - Sidebar only: x ≤ 233 (en) or x ≥ 1245/1799 (ar).
    - Exception: en walkthrough step 1, where the popover sits lower because the wrapped label grew.
    - Exception: en/1920 CoA error, where the box is sidebar-led.
  - Pairs opened (9):
    - en/1920 CoA error, ar/1366 CoA error, ar/1920 CoA error;
    - en/1366 company settings, en/1366 walkthrough, en/1366 journal long rows, en/1366 trial-balance data;
    - ar/1366 journal empty, ar/1920 dashboard.
  - Observations:
    - EN "Company Management" now wraps to two lines with no ellipsis; the row grows and the sidebar width is unchanged.
    - AR rows shift by about 1px only.
    - The error-state cards are pixel-identical in content.
    - No overlap or clipping.
  - The slice-4 pages' own ErrorStates are not in the qa set. They are covered by the component tests only.
* **Findings:**
  - L-a (Low, test gap): the Retry recovery of a references-only failure has no committed test (the mutant survived). Suggest adding one "refs fail, Retry fixes, page recovers" assertion. Optional.
  - No Critical, High or Medium findings. M1 and L1 to L4 of review 1 are resolved: M1 and L1 verified by the harness, L2 by code and the page test, L3 by mutations, L4 by the wording.
* **NOT VERIFIED:**
  - Tauri cargo check (no src-tauri change).
  - verify-head.js (lead to run).
  - Real devices and fonts.
  - The Stocktakes and InventoryItems combinations: same pattern, checked by code reading and the author's tests only.
* **Verdict: MERGE: yes** (only Low findings).

## Author response (after review 1)

Merged `origin/main` first (conflict only in `docs/DECISIONS.md`: D-334 kept, D-336 from PR 379 follows; D-335 left absent for PR 381). Fixes:

* **M1 (fixed).** `Parties.tsx`: the capabilities loader no longer touches the list's `loadError`. It writes a separate `refError`; the page shows `loadError ?? refError`, and Retry still reloads both. The same separate-error discipline is applied to every page with a separate reference loader: Stock documents, Stocktakes, Inventory items, Commercial documents (Stock balances has a single error source and is unchanged).
* **L1 (fixed on the touched pages).** Because of the separate error, "only the reference load fails" now shows the ErrorState with Retry instead of staying on Loading.
* **L2 (fixed).** `InventoryAccounting.tsx` now uses `ErrorState` + `useLoadRetry` (its load clears the error on success). The PR skip list is corrected: NegativeStock is skipped because its banners are inside tabs of an already loaded page, not because they are field/save errors.
* **L3 (fixed).** New tests: a successful Retry recovers the page (Branches: ErrorState gone, heading focused, two calls); the alert text node is re-created after a repeated failure (fails if `setAttempt` is removed).
* **L4 (fixed in the text).** D-334 and the PR description now say that the `.menu-label` line-height and block padding move single-line labels by about 1px in both locales, so every shell screenshot differs; "AR rows unchanged" is withdrawn.
* **Tests added (13):** per two-loader page (5): "list fails fast, references succeed late, ErrorState stays (also after Retry)" and "only the reference load fails, ErrorState with Retry appears and stays"; the Inventory accounting row; the two L3 tests. Mutation check: forcing `shownError = loadError` in Parties makes the new "only the reference load fails" test fail.
* **Re-run at the fix head:** typecheck 0 errors; build OK; `npm test` 89+3+12 files, 1769+107+221 tests (was 1756; none removed); real e2e 173 passed; mobile specs (auth, shell, forms, reports) with emulated wide fonts 80 passed; `qa:screens` 84 screenshots, compared with the first slice-4 head: 81 identical, 3 differ (chart-of-accounts--error en 1920, journal--empty ar 1366 and en 1920). The error-screen pair was opened and is visually identical (anti-aliasing noise, same class as journal--empty in the PR 378 record).
* NOT VERIFIED: Tauri `cargo check` (offline), hosted CI on the new head.

## Final author response (lead)
Approved (MERGE: yes) at 6da5b918 after two review rounds (no open Critical/High/Medium; hosted checks green on the exact head; the reviewer's own 54-case harness over Parties, StockDocuments and CommercialDocuments passed). Low L-a recorded as a follow-up: no committed test shows a references-only failure recovering after Retry (removing the reference-error clear on Retry survives the 47 committed tests; the reviewer's harness catches it); the 8-combination harness was not run on Stocktakes and InventoryItems (same pattern, checked by reading and by the author's tests).
