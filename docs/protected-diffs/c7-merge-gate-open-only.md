# C7: `merge-gate` skips (does not fail) when the pull request is no longer open

Status: PREPARED, NOT APPLIED. Protected files (`.github/workflows/merge-gate.yml`, `tools/verify/**`): needs the recorded explicit owner instruction and the `ci-change-approved` label. Not part of any PR.

Patch: `docs/protected-diffs/c7-merge-gate-open-only.patch`, sha256 `9d96cc13f96678d556abbe2495106b0db2dbc1dab1ddade24b7bd088fa7333dc`. `git apply --check` against `origin/main` (cb05e469): OK.

## Background
PR 785 merged 18:20:23Z; the owner applied `ci-change-approved` at 18:23:41Z; the `labeled` run 49146518102 failed on the closed PR with "the pull request is closed, not open" (plus the consequent "behind main", "still in_progress" lines of `verify-head`). Misleading red check on a merged PR, no merge impact.

## What the patch changes (three files, one atomic patch)
1. `merge-gate.yml`: job-level `if: github.event.pull_request.state == 'open'` directly under `merge-gate:` (+ comment). Nothing else (trigger types, concurrency, steps unchanged).
2. `tools/verify/ci-guard.js` (`mergeGateFindings`): the guard currently rejects ANY `if:` ("a skipped required job counts as passing"). The patch allows exactly this one line in exactly this position (exact string match under `  merge-gate:`); every other condition (step-level `if`, a different or or-ed expression, a duplicate) remains a finding.
3. `tools/verify/tests/merge-gate-guard.test.js`: the design test now pins exactly one `if` equal to the open-state line; four new mutation cases (condition on a step, weakened `!= 'closed'`, `|| true`, duplicate condition) must be detected. No test removed or lowered.
The workflow edit alone is NOT enough: without 2 and 3 `ci-guard` and the guard self-test fail.

## Analysis (no pre-merge protection weakened)
1. Open PR: `github.event.pull_request.state` is `open` in the payload for every `opened/synchronize/reopened/ready_for_review/labeled/unlabeled/edited` event of an open PR, so the job runs exactly as before (same steps, same `verify-head` call). `verify-head` still re-reads the live state and fails on a non-open PR if it ever runs.
2. Closed or merged PR: a skipped required check on such a PR is irrelevant, since it cannot be merged. A merged PR's checks are not re-evaluated.
3. GitHub semantics:
   - Merge while the check is skipped on the head: the ruleset treats a skipped required job as passing (this is why the guard forbade `if`). With the patch, a skipped `merge-gate` run exists only if the event payload said not-open. The same head is only mergeable after `reopened`, which triggers a fresh run with state `open` that actually verifies.
   - Close/reopen attack: closing produces no run (`closed` is not a trigger type). Reopen produces a run with state `open`. A skipped run needs an event while closed (`labeled/unlabeled/edited` by a writer); the attacker cannot make an open PR's event payload say closed. State is read from the event payload at trigger time.
   - RESIDUAL RACE (Medium-Low, NOT VERIFIED): close, label (payload `closed`, skipped run), immediately reopen (real run). Two same-named check runs may then exist on the head, one skipped (success-like), one pending. How a ruleset resolves a required context with both a skipped and an in-progress run is NOT VERIFIED (already listed in `docs/CI-GATE-HARDENING.md` section 11 as NOT VERIFIED). The concurrency group (below) cancels the older run in the group, so the real run could be cancelled by a later-starting stale skipped run; a cancelled required check blocks the merge rather than allowing it, and any push/label/edit re-runs it. Expected outcome is fail-safe (blocked), but this needs the test below. Only writers can trigger it, and writers can already weaken the gate by editing the workflow (documented limit, Q5).
4. Concurrency (`merge-gate-<number>`, cancel-in-progress true): a skipped late run still joins the group and cancels an in-progress run for that PR number. For a closed PR nothing is lost. See race above for reopen. Not changed by the patch (the guard pins the trigger and the job shape, not the concurrency block); deliberately left as is.
5. `tools/verify`: `verify-head.js` ignores any check named `merge-gate` (`GATE_NAME`, tested) and the manifest must not list it, so a skipped gate run is never read as pass or fail by `verify-head`/`check-required`; `check-docs` only checks the manifest gate entry and the ruleset contexts. `rulesets-proposed/protect-main.json` still requires the context `merge-gate`; unaffected.

## Alternative (recommended to consider; strictly less skip-semantics risk)
Keep the job always running (green or red, never skipped) and let `verify-head.js --pr N --expect-sha S --skip-if-closed` exit 0 with "pull request is closed: nothing to verify" based on the LIVE state read (not the stale event payload). This removes the skipped-status/race concern (a stale labeled event on a reopened PR sees `open` and verifies fully) but changes `verify-head.js`, its tests and the `GATE_RUN` guard pattern (larger protected diff). Not prepared; say so if wanted.

## Test plan (after the owner applies it, in the protected PR)
- `node --test tools/verify/tests/*.test.js`: run here on the patched tree: 235 tests, 234 pass, 0 fail, 1 intentional skip (the same pre-existing skip); `CI_CHANGE_APPROVED=1 node tools/verify/ci-guard.js --base origin/main`: no weakening found (without the flag it reports the three protected files, as designed).
- Hosted, on that PR: gate runs and verifies normally on an open PR (synchronize).
- After merge, with a throwaway PR: merge it, add a label, confirm the run shows skipped (not failed). Close a PR, add a label, reopen, confirm the reopened run executes and that mergeability depends on it. Observe the close/label/reopen race ruleset behaviour and record it.

## NOT VERIFIED
- Hosted behaviour of the job-level `if` (skipped conclusion), and of a ruleset required context with a skipped plus a running same-name run.
- The close/label/reopen race outcome and concurrency cancellation order.
- Whether `merge-gate` is currently pinned in the live ruleset (the ruleset is proposed in `.github/rulesets-proposed/`, application is a separate owner step).
