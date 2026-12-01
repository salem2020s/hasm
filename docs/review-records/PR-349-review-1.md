# Independent review record

* **Pull request:** #349 (docs/w4-walkthrough-plan, W4 walkthrough implementation plan, D-316), round 1
* **Head SHA reviewed (full 40 characters):** e1f3fd9806e5fd6d0d549154ba41d00ab73ca786
* **Reviewer context:** separate agent (Claude, Anthropic Opus family, claude-opus-5-5), own detached worktree under the scratchpad, not the author's context. Prompt: verify every citation of approved requirements (WORKSPACE-AND-LEARNING-PLAN 2.5, 2.2a, section 0/5, slice table, A15-A32), that nothing is invented or contradicts A17 (never click/submit/post/approve/delete), D-285 (no progress tracking), no per-user storage, A29 before tours; slice dependencies against main; whether Q1-Q3 are real open questions; D-316 row order; ROADMAP equals generator output; check-docs; main's guard; mergeability; verify-head.
* **Scope read:** full diff origin/main...e1f3fd98 (docs/WORKSPACE-W4-PLAN.md new, docs/DECISIONS.md D-316 row, tools/roadmap/workspace.md pointer, docs/ROADMAP.md regenerated); on main: WORKSPACE-AND-LEARNING-PLAN.md sections 0, 2.2a, 2.5, 3, 5, 12; LEARNING-CONTENT-GUIDE.md; learning/registry.ts; UserPreferenceRegistry.cs; review records of PRs 317 and 320; git history of learning/pages.
* **Checks run (commands and results):**
  * Citations: 2.5 quote verbatim (line 76); slice table W4-S1/S2 rows (102-103) exact; section 5 W4 wording exact; 2.2a (language follows interface, switching without losing input) accurate; section 0 excludes "learner progress tracking"; A15, A16, A17, A18, A24, A26, A29 (names W4-S2), A30 accurate; LEARNING-CONTENT-GUIDE lists walkthroughs as W4; registry keys and PAGES (route + permission) exist as described. Nothing invented: tours never click/submit/change values, A17 spy test, no persistence, no new preference key, no backend/migration; tour text only from reviewed W3 content with A29 review.
  * Dependency state: PR 317 (W3-S3, merged 782d9093 2026-11-30) and PR 320 (W3-S4, merged 2d44b80e 2026-11-30) are on main and already in this PR's base 45dfa881; their accounting-content (A29) reviews are recorded (pr-317-w3s3-review-1/2, pr-320-w3s4-review-1/2). learning/pages/journal.ts and chartOfAccounts.ts exist on main.
  * `node tools/roadmap/generate.js` then `git status`: no diff (ROADMAP equals generator output at the head). `node tools/verify/check-docs.js`: passed.
  * main's `ci-guard.js --base origin/main` (CI_CHANGE_APPROVED unset) at the unmerged head: fails only on the stale base (registry/count/shard lines absent in the 92-commit-old base: artefact). On a local trial merge of origin/main (conflict in docs/DECISIONS.md resolved by inserting D-316 between D-315 and D-317): generator no diff, check-docs passed, guard "no weakening of verification found". Trial merge aborted; nothing committed or pushed.
  * `gh api repos/salem2020s/hasm/pulls/349`: mergeable=false, mergeable_state=dirty, draft. main's `verify-head.js --pr 349 --expect-sha e1f3fd98...`: "All required checks are green on e1f3fd9" (stale base).
* **Findings:** 0 Critical, 0 High, 1 Medium, 3 Low.
  * M1: wrong dependency state. Plan W4-S0 says W3-S3 and W3-S4 "currently await the A29 content review"; section 3 W4-S2, section 7 (review-lag risk) and Q3 ("after W3-S3/S4 merge") repeat it. Both are merged on main (PRs 317, 320, 2026-11-30) with recorded A29 reviews, so the approved W4-S1 gate (W3-S4 merged) is already met and W4-S1 is dependency-ready. The source is the stale bullets in tools/roadmap/workspace.md (and ROADMAP.md) for W3-S3/S4; fix those bullets to done/merged and correct W4-S0, W4-S2 dependencies, the risk and Q3. (If the author holds that W3 is not yet "stable" for another reason, state it with its source.)
  * L1 (merge gate 3): PR conflicts with main in docs/DECISIONS.md; resolve with D-316 between D-315 and D-317, regenerate ROADMAP; new SHA repeats every exact-head gate.
  * L2: Q3 is largely answered by the approved section 5 ("Release 1 only if capacity allows"); keep it as a note, not an owner question, to avoid re-asking an approved decision. Q1 and Q2 are genuine open questions (step content beyond the two named tours is undefined; whether a dismissed marker is "progress tracking" is not answered by D-285), and the plan correctly fails closed meanwhile.
  * L3: W4-S1 lifecycle line "ends on route change, company switch, sign-out and language-neutral" is garbled; reword (ends on route/company/sign-out; a language switch keeps the step).
* **Blocker or High findings open:** none
* **NOT VERIFIED:** whether PR 320's M-4 (review 2) had a separate delta confirmation (no third record file found; outside this PR's scope). Checks on the post-merge SHA (does not exist yet).
* **Merge condition:** fix M1 (per-task rule) and resolve the conflict (L1); delta confirmation and exact-head gates on the new SHA.
* **Verdict:** request changes

## Resolution (validated against reviewed head e1f3fd9806e5fd6d0d549154ba41d00ab73ca786)
* M1 fixed: the W3-S3/S4 bullets of `tools/roadmap/workspace.md` now say done and merged (PR 317, PR 320) with the A29 records; `docs/ROADMAP.md` regenerated; the plan's W4-S0 (now "already met"), the W4-S1/S2 dependencies, the review-lag risk and D-316 are corrected.
* L1 fixed: `origin/main` merged; `docs/DECISIONS.md` conflict resolved with D-316 between D-315 and D-317 (id order).
* L2 fixed: Q3 is now a note (approved section 5 answers it); the owner package has two questions (Q1, Q2).
* L3 fixed: the W4-S1 lifecycle sentence is rewritten.
* Delta confirmation and exact-head gates are required on the new head SHA.
