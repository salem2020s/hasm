# Independent review record

* **Pull request:** #321 (W2-S2 Information Panel), delta re-review after review 1 (65c49a44ee57cc36d036e87def560678a8f1da39)
* **Head SHA reviewed (full 40 characters):** d48a541000a5cc89354c663a1a337b33c881a9cb (= origin/feature/w2-s2-information-panel at review time; parents 65c49a44ee57cc36d036e87def560678a8f1da39 and origin/main 2d44b80e00b9320e5d3208237ecff01d0fdc97a3)
* **Reviewer context:** separate agent (independent subagent, not the author's context); model family Claude Opus. Prompt: "Independent delta re-review of PR 321 head d48a5410; verify M1-M3 and L1-L4 fixes from review 1 by re-running the four guard mutations plus the M1 revert, check figure integrity (no recomputation, L3 base totals via formatAmount only), clean merge with main (D-293 then D-294, ROADMAP generate --check), no weakened tests; run infoPanel+learningPanel vitest, typecheck, Playwright learning e2e."
* **Scope read:** `git diff 65c49a44..d48a5410` (all 28 files; 22 of them are main's PR 320 content brought in by the merge); `git merge-tree` of 65c49a44 + origin/main compared with the head; full diff `origin/main..d48a5410` (18 files) sanity-checked for skips/only/ts-ignore/new disables.
* **Checks run (commands and results):** in a temporary worktree at the head, `npm ci` (ok); `vitest run src/infoPanel.test.tsx src/learningPanel.test.tsx`: 24/24 pass; `npm run typecheck` (apps/web): clean; full web vitest: 73 files, 1526 tests pass; `node tools/roadmap/generate.js --check`: CHECK OK; Playwright `e2e/learning-panel.spec.ts` (production build + preview, local Chromium 1243 via a temporary uncommitted config, deleted afterwards): 2/2 pass incl. the new Information-panel/Tabs/RTL test.
  * Mutation checks (each applied alone, then reverted; tree clean afterwards):
    * provider permission gate removed (`allowed = !!def`): FAILS "permission gate: a published snapshot is never rendered ...".
    * any-scope path removed (`anyScope ? auth.can(...)`): FAILS "branch-scoped journal grant (any-scope path) ...".
    * clear-on-unmount effect removed: FAILS "journal: leaving the entry back to the list clears the panel" (and the typed-totals test).
    * page-id check removed (`!snap` only): FAILS "a snapshot published for another page is never shown on this route".
    * legacy rule replaced by `learningOn = visible && panels.learning`: FAILS "upgrade path: a stored visible secondary region with no recorded panel choice ...".
    * M1 reverted (`selected = editor.account`): FAILS "chart: a status change made from the tree while the editor is open updates the panel".
    * L2 reverted (`publishInfo(_, null)` clears any page's snapshot): all 24 still pass (see L-a).
* **Findings:**
  * M1 fixed: `ChartOfAccounts.tsx` publishes `byId.get(editor.account.id) ?? editor.account` (freshest listed copy); guarded by a test (mutation verified).
  * M2 fixed: four guards plus the any-scope branch grant now each have a failing test under mutation (verified above).
  * M3 fixed: merge with main is clean; the only conflict (DECISIONS.md) resolved as D-293 (byte-identical to main) followed by D-294; every other file equals the automatic merge result plus the review-fix changes; `generate.js --check` OK; learningPanel test, e2e learning test and `trialBalance.ts` changes in the delta are identical to main's (diff vs origin/main empty for those).
  * L1 fixed: D-294 now says the fiscal read is "per panel mount", records the remount on one-/two-panel switch and the possible duplicate of the status-bar read.
  * L2 fixed: `publishInfo(pageId, null)` delegates to `clearInfo(pageId)`.
  * L3 fixed: server base totals displayed via `formatAmount(..., { minFraction: 4 })`, the same pure string formatter as the draft totals (split/pad/group only, no numeric parse, no rounding); `balanced`, totals, approvals, plan still shown as returned; nothing recomputed (Journal/providers untouched in the delta).
  * L4 fixed: test renamed "shows only the neutral line for a page that has no provider"; body unchanged.
  * **L-a (Low, new, optional):** the L2 change is not guarded by a test (reverting it leaves all tests green). Behaviourally harmless with one mounted publisher; a one-line unit test of `publishInfo(other, null)` would pin it. No follow-up required for merge.
  * No test weakened: in the delta the infoPanel tests only gained 6 tests and one accurate rename; learningPanel tests are main's version unchanged in intent; no `.skip/.only/@ts-ignore` added (the single `eslint-disable-next-line react-hooks/exhaustive-deps` in SecondaryPanels predates review 1). No new issue from the merge found.
* **Blocker or High findings open:** none. Medium open: none.
* **NOT VERIFIED:** Tauri build locally (hosted `desktop-build` succeeded on this SHA); hosted CI at review time: ci-guard, dependency-scan, desktop-build, docs-traceability, e2e-smoke, frontend-build-test, guard-selftest, picomatch-policy-validation, secret-scan success; `e2e-fullstack` and `picomatch-artifact-inspection` still in progress, so exact-head gate via `verify-head.js` not yet satisfiable/not run by this reviewer.
* **Verdict:** approve (all review-1 Critical/High/Medium resolved and verified by mutation; merge remains subject to the exact-head required checks completing green).
