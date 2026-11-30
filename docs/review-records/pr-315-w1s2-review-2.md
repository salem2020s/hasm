# Independent review record

* **Pull request:** #315 (feature/w1-s2-view-menu-focus), delta re-review after the review of 4b435c5e
* **Head SHA reviewed (full 40 characters):** 7e701232e958a2fc24ff4249b4f8297a3dc62fb8 (merge base with origin/main 7ec3bd4a9ee9bf9d1e27ababbbe03e6f5df8ea85, which is the current origin/main)
* **Reviewer context:** separate agent (Claude Opus model family), not the author's context. Prompt: "Independent delta re-review of PR 315 head 7e701232; verify fixes of M1 and L1-L5 from the review of 4b435c5e are genuine, no test weakened, sign-out clearing touches only hasm.pref.v1.workspace.* and keeps UI language, Focus Mode behaviours still hold, roadmap --check passes, no new issues." Worked in a detached temporary worktree (/home/user/wt-r315), removed afterwards.
* **Scope read:** full delta `git diff 4b435c5e 7e701232` (10 files: ViewMenu.tsx/.test.tsx, PreferenceStore.ts, auth.tsx, LearningMode.tsx, learningPanel.test.tsx, e2e/view-menu.spec.ts, DECISIONS.md, ROADMAP.md, tools/roadmap/workspace.md); context from WorkspaceLayout.tsx (focus/persist/toggle), main.tsx (provider placement), stat of `git diff origin/main...head` (21 files; the rest was covered by the first review).
* **Checks run (commands and results):**
  * `node tools/roadmap/generate.js --check` -> CHECK OK (127 total, 115 SRS ids).
  * `npm ci` in src/frontend -> OK.
  * packages/ui `npx vitest run src/ViewMenu.test.tsx src/WorkspaceLayout*` -> 2 files, 50 passed.
  * apps/web `npx vitest run src/learningPanel.test.tsx` -> 9 passed (includes the new sign-out test).
  * `npm run typecheck` (all workspaces + e2e) -> exit 0.
  * Mutation checks (local, reverted): removing the `clearWorkspacePreferences` call in auth.tsx makes the sign-out test fail; disabling the Focus Mode branch of `chooseItem` makes the new ViewMenu test fail. Both new tests are effective.
  * No assertion removed in the delta (0 removed `expect` lines); no test skipped or weakened.
* **Findings (previous):**
  * M1 (Learning entry under Focus Mode flips state but shows nothing) -> FIXED. `ViewMenuItem.region`; under Focus Mode the entry reads unchecked (aria-checked false, no check mark) and choosing it leaves Focus Mode, toggling the region only if it was not already visible in the preserved layout (toggle reads `layoutRef`, unaffected by the focus change, so it shows). Layout is restored as it was; typed input unaffected (Focus Mode still only hides chrome; existing tests for restore and input preservation pass). Unit + e2e tests added.
  * L1 (stale D-286 follow-up docs) -> FIXED in ROADMAP.md and tools/roadmap/workspace.md; generator check passes.
  * L2 (stale auth.tsx comment) -> FIXED; comment now names the workspace keys and their sign-out clearing.
  * L3 (workspace prefs not cleared at sign-out) -> FIXED for storage: `endSession` calls `clearWorkspacePreferences(createLocalPreferenceStore())`, which removes only `PREFERENCE_KEYS` values (`hasm.pref.v1.workspace.layout`, `hasm.pref.v1.workspace.focus`); `hasm.locale` is kept (asserted in both unit and app tests). See new L6 for the in-memory remainder.
  * L4 (menuitem roles) -> FIXED; entries without `checked` render `role="menuitem"` without aria-checked; test added.
  * L5 (record the 2-key v1 deviation) -> FIXED in DECISIONS.md D-288.
* **Findings (new):**
  * Low L6, `auth.tsx` endSession / `main.tsx`: `WorkspaceLayoutProvider` is mounted in main.tsx above `AuthProvider`, so after sign-out its in-memory layout and Focus Mode survive in the same tab (no reload). A next user signing in in that tab starts with the previous user's layout/Focus Mode, and the next layout change re-persists the whole previous layout. Presentation-only, not sensitive, no permission effect; the code comment "do not outlive the session" is slightly overstated. Follow-up: also reset the provider state at sign-out (e.g. `actions.reset()` / key the provider on the session) or soften the comment; can be handled with the P1 server store.
* **Blocker or High findings open:** none. Medium open: none.
* **NOT VERIFIED:** Playwright e2e (view-menu.spec.ts new test) not run locally; Tauri build and backend suites not run (no backend change in the delta); hosted CI status on 7e701232 not checked by this reviewer.
* **Verdict:** approve (delta). M1 and L1-L5 genuinely fixed; one new Low (L6) to fix or record as follow-up.
