# Independent review record

* **Pull request:** #335
* **Head SHA reviewed (full 40 characters):** 8af7480011e713e33da283d8e18dbdabb91a0328
* **Reviewer context:** separate agent (independent adversarial reviewer subagent, own detached worktree, not the author's context); model family Claude Opus (claude-opus-5-5). Prompt: "Independent adversarial reviewer, PR 335 ... review the FULL diff origin/main...head plus delta 70e565a2..8af74800, verify F1-F5 of PR-335-review-1 with mutation checks, run vitest ui+web and typecheck, check hosted check-runs."
* **Scope read:** full diff `git diff origin/main...8af74800` (16 files: ServerPreferenceStore.ts/.test.ts, PreferenceStore.ts, favorites/*, App.tsx, app.css, messages*, e2e specs, DECISIONS D-305, review record 1) and delta `70e565a2..8af74800`.
* **Checks run (commands and results):** `bash scripts/session/disk-guard.sh ensure 15` (45 GB free); `npm ci`; packages/ui `vitest run` 195 passed; apps/web `vitest run` 1571 passed; `npm run typecheck` clean (Linux). Mutation checks: removing `permitted &&` and `pages.has(route) &&` in Favorites.tsx each fail the F3 test; making `compose` ignore the server document fails both F1 tests and the F2 test. Added a local-only race test (write in flight + a new recent recorded) which FAILS on the head (favorites a,b wiped to []), and passes with the candidate fix below (all 45 store tests pass). Hosted check-runs for the head via gh api: desktop-build FAILURE, picomatch-artifact-inspection FAILURE, e2e-fullstack in progress, others success/skipped.
* **Findings:** 2 High (H1, H2, both open), 2 Low (L1, L2, open); details below.
  * **H1 (High, open)** `src/frontend/packages/ui/src/ServerPreferenceStore.ts:322-323` - after a successful put `s.base = plan.value` is set even when the slot became dirty during the request, while the merge-back is skipped. The local value then lacks the other-device/server items that are in base, so the next compose treats them as "removed here" and writes an empty favorites list. Realistic: load completes with an empty cache (recent recorded during load), first merged put is in flight, the user navigates again (recordRecent from ref state with empty favorites) -> server favorites wiped. Same on the 412-retry put. F1 is therefore not fully fixed. Candidate fix (verified): do not advance base for a mergeBack slot that is dirty (`if (!(m.mergeBack && s.dirty)) s.base = plan.value;`) or re-run the merge into local; add a regression test with a delayed put.
  * **H2 (High, open)** `src/frontend/apps/web/src/favorites/Favorites.tsx` and `favorites/favorites.ts` differ only by case in one folder; on Windows (case-insensitive) `./favorites/Favorites` resolves to `favorites.ts`: hosted desktop-build fails with TS2305/TS1261/TS1149 (App.tsx:58) and picomatch-artifact-inspection fails its production Web build. Windows Desktop client does not build: rename one file (e.g. `FavoritesControl.tsx`).
  * **L1 (Low)** `ServerPreferenceStore.ts:208` - when the server already holds 30 favorites (added elsewhere), a favorite added here is cut by `.slice(0, 30)` and then disappears locally by merge-back with no message.
  * **L2 (Low)** `docs/DECISIONS.md:290` D-305 says the merge applies "at load" (it does not: the load adopts the server document, merge happens on write) and "never drops a favorite saved elsewhere" (false until H1 is fixed).
  * Verified OK: 412 loop bounded (4 attempts then pending), merge-back writes via `local.set` (no touch, no write storm), slots/base cleared on attach/detach (no cross-user carry-over), server documents validated by `favoriteItems` (closed shape, PAGE_ID, <=100) and `readFavorites`, caps 30/8 on read and write, F4 canSee drop, F3 tests mutation-sensitive.
* **Blocker or High findings open:** H1, H2, fixed: see Resolution
* **NOT VERIFIED:** Windows build locally (Linux only; evidence is the hosted log); e2e-fullstack result (in progress at review time); Playwright e2e not run.
* **Verdict:** request changes

## Resolution

Fixed in the commit that follows 8af7480011e713e33da283d8e18dbdabb91a0328.

* **H1 (High) fixed.** `if (!(m.mergeBack && s.dirty)) s.base = plan.value;` as proposed. Regression test "H1: a recent page recorded while the first merged write is in flight ..." (delayed put); mutation proof: restoring the unconditional `s.base = plan.value` makes it fail.
* **H2 (High) fixed.** `favorites/favorites.ts` renamed to `favorites/favoritesModel.ts` (and its test) with `git mv`, imports updated; `git ls-files | tr A-Z a-z | sort | uniq -d` prints nothing.
* **L1 (Low) fixed/recorded.** Over the cap the oldest favorite is dropped and the latest choice kept (`slice(-30)`), test added; the absence of a notice is recorded in D-305 as accepted with a follow-up.
* **L2 (Low) fixed.** D-305 now says the merge happens at save and that the base only advances when nothing changed during the request.
* Re-run: typecheck clean; vitest web 1571, ui 197, api-client 102 passed; build ok; mock Playwright e2e 134 passed. Windows build and hosted CI not run locally.
