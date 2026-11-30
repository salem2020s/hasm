# Independent review record (delta re-review)

* **Pull request:** #316 (branch `feature/w2-s1-status-bar`, W2-S1 status bar, D-289)
* **Head SHA reviewed (full 40 characters):** c1955ed43e503da68b02cf009b85c0105cd0fc40
* **Reviewer context:** separate agent (independent reviewer subagent, NOT the author's context); model family Claude Opus (claude-opus-5-5). Prompt summary: "Independent delta re-review of PR 316 at c1955ed4; previous record reviewed 9aab1bd0 (M-1 timer test, M-2 60 s floor, L-2 non-503 wording, L-3 bdi, L-4 record); verify each fix genuinely, mutate with a 60 s setInterval poll, check all triggers use 60 s and code/tests/D-289 agree, getReadiness 'answered' + AR/EN strings, bdi isolation, D-289 L-4 note, roadmap --check, no weakened test; review `git diff 9aab1bd0..origin/feature/w2-s1-status-bar` and sanity-check the full diff; run statusBar/ViewMenu vitest + typecheck in a temporary worktree."
* **Scope read:** the delta `git diff 9aab1bd0637c5a6542f883c88e7e8029831b189e c1955ed4` (7 files, +39/-20: docs/DECISIONS.md, apps/web/src/{messages.view.ts, statusBar.test.tsx, statusBar/StatusBar.tsx}, e2e/status-bar.spec.ts, packages/api-client/src/{index.ts, index.test.ts}); full StatusBar.tsx at head, app.css status rules, e2e/mockApi.ts readiness route, plan 2.3 line and risk row (WORKSPACE-AND-LEARNING-PLAN.md lines 64, 136). The full diff against origin/main was reviewed in the previous record (9aab1bd0); the delta changes nothing outside the files above.
* **Checks run (commands and results):**
  * `git worktree add /home/user/wt-r316b c1955ed4...`; `npm ci` (src/frontend): exit 0.
  * `npm run typecheck` (all workspaces + e2e): exit 0.
  * apps/web `vitest run src/statusBar.test.tsx src/learningPanel.test.tsx`: 19/19 pass; packages/ui `vitest run src/ViewMenu.test.tsx`: 16/16; packages/api-client `vitest run`: 99/99.
  * `node tools/roadmap/generate.js --check`: CHECK OK.
  * `grep READINESS_ERROR` over src/ and docs/: no remaining reference.
  * Mutations (all restored; worktree clean before removal):
    * M2 `setInterval(() => run(0), 60_000)` at mount (not cleared): A9 test FAILS (caught; previously survived).
    * M2b same interval, cleared in the effect cleanup: A9 test FAILS on `getTimerCount` (caught).
    * M2c self-rescheduling 60 s `setTimeout` chain: A9 test FAILS (caught).
    * M7 network-error floor 0: A9 test FAILS (caught).
    * M6 network-error floor 10 s (the old value): all 10 tests PASS (NOT caught, see L-5).
    * M8 single `<bdi>` joining all values: all tests PASS (NOT caught, see L-6).
    * M9 api-client maps non-503 ApiError back to "unreachable": api-client test FAILS (caught).
  * Hosted CI on c1955ed4 at review time: ci-guard, docs-traceability, secret-scan, dependency-scan, guard-selftest success; frontend-build-test, e2e-smoke, e2e-fullstack, desktop-build, picomatch-policy-validation, picomatch-artifact-inspection in progress.
* **Previous findings, verification:**
  * M-1 FIXED: fake timers (`Date`, set/clear Interval/Timeout, `shouldAdvanceTime`) are installed before the bar is shown, and `vi.getTimerCount()` is asserted unchanged after mount; M2/M2b/M2c now fail. The e2e replaces the 1.5 s wait with `page.clock.install()` + 5 min `fastForward` and then checks a single focus re-check showing the 503 state (stronger, not weaker).
  * M-2 FIXED: `READINESS_ERROR_MIN_INTERVAL_MS` removed; focus, visibility and network-error triggers all use `READINESS_MIN_INTERVAL_MS` (60 s), matching plan 2.3 and the risk row; D-289 updated (text and alternative (c)) and agrees with the code.
  * L-2 FIXED: `getReadiness` returns "answered" for any non-503 ApiError, "unreachable" only for no answer; AR "الخادم يردّ لكنه غير جاهز" / EN "Server answered, not ready" added; unit test and a UI test cover it. The dot stays the neutral border colour (no `is-answered` rule), which suits a neutral state.
  * L-3 FIXED: each value (year name, translated "Period n", each date) is its own `<bdi>`.
  * L-4 RECORDED in D-289 ("Known and accepted (review L-4)").
  * No test was weakened: the api-client expectation change (401 -> "answered") follows the intended behaviour change, and an extra "unreachable" assertion was added; the e2e wait was replaced by a stronger fake-clock check.
* **Findings:**
  * **Low L-5 (test precision):** the A9 test checks that a network error right after a check is throttled and that one after 60 s+1 runs, but never checks between 10 s and 60 s, so restoring the old 10 s error floor (M6) passes. Behaviour is correct today (one shared constant). Suggested: add a step at +59 s asserting the error-triggered check is still throttled.
  * **Low L-6 (bidi not test-pinned / small readability change):** the per-value `<bdi>` split is not asserted by any test (M8 survives), and the split dropped the "·", parentheses and "–" separators, so the period now reads "FY2026 الفترة 11 01/11/2026 30/11/2026" with spaces only. Suggested: keep a neutral separator (e.g. "–" between the two dates, outside the bdi elements) and assert the number of `.status-value` elements in the period item.
* **Blocker or High findings open:** none. Medium findings open: none.
* **NOT VERIFIED:** Playwright e2e (status-bar.spec.ts, including the `page.clock` change) and desktop-build not run locally; hosted frontend-build-test, e2e-smoke, e2e-fullstack, desktop-build and picomatch jobs were still in progress at review time. Real Tauri runtime not exercised.
* **Verdict:** approve (M-1 and M-2 genuinely fixed, L-2/L-3/L-4 addressed; no Critical/High/Medium; L-5 and L-6 are Lows to fix or record). Merge still requires green exact-head checks.
