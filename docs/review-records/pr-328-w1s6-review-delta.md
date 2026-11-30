# Independent review record (delta re-review)

* **Pull request:** #328 (feature/w1-s6-server-preferences)
* **Head SHA reviewed (full 40 characters):** fe67ab3f98c7b2cf2dee4ad6d37a6691a428c934 (previous reviewed head d9c5e965)
* **Reviewer context:** separate agent, Claude (Anthropic model family, Opus 5.5), not the author's context. Prompt: "Independent adversarial re-reviewer ... FULL diff origin/main...branch plus delta d9c5e965..fe67ab3f; verify M-1 fixed, loosened web sign-out test meaningful, L-1..L-3 tests kill mutants, races (attach/detach/lock gate), Web/Tauri parity."
* **Scope read:** full diff stat (30 files) and the full delta (7 files); ServerPreferenceStore attach/adopt/applyRows/detach/touch, clearWorkspacePreferences, auth.tsx endSession, PreferenceSync sign-out effect.
* **Checks run (commands and results):** detached worktree, `npm ci`; ui vitest 11 files / 188 passed; web vitest 74 files / 1558 passed (targeted: store+consumers 39, web serverPreferences 19).
* **Mutation checks (9):** killed: owner sentinel removed, notify removed, wipe removed, L-2 post-await guard removed, L-3 `remember:false` dropped, L-1 restore removed. Survived: `canImport = false` in detach (equivalent: recomputed in applyRows, no active session in between); auth.tsx `else` dropped (old order: detach then clearWorkspacePreferences, which erases the owner sentinel) -> see L-A. One auth mutant invalid (syntax) and discarded.
* **Findings:** (L-A recorded as follow-up)
  * **M-1: fixed.** `ServerPreferenceStore.ts:387-394` wipes, sets the "" sentinel, notifies; `adopt` (:318-325) wipes on owner mismatch and grants import only when the owner is undefined. Consumer test with a mounted WorkspaceLayoutProvider asserts A hidden after detach and no put under B.
  * **L-A (Low, test gap)** `apps/web/src/auth.tsx:166-167`: restoring the unconditional `clearWorkspacePreferences` after `detach()` removes the sentinel and re-enables the one-time import for the next user; no web test catches it (store-level tests do). Suggest a web A->B sign-in test asserting no PUT under B.
  * Loosened web test (`serverPreferences.test.tsx:267-269`) still meaningful: wipe mutant kills it; A's status flag and Focus Mode asserted gone.
* **Races:** detach bumps token before wipe; in-flight acks guarded (L-2 test). Gate closed before detach. No new race found.
* **Parity:** single shared store/auth path (apps/web used by Web and Tauri); no platform branch added.
* **Blocker or High findings open:** none. Medium: none.
* **NOT VERIFIED:** Playwright/E2E, Tauri build, hosted CI on this SHA.
* **Verdict:** approve
