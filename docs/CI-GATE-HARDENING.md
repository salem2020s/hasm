# CI gate hardening (2026-12-04, OWNER-2026-12-04-CI-GATE-HARDENING, D-409)

Status: implemented on branch `feature/ci-gate-hardening` (Draft PR to `main`), under the owner's explicit 2026-12-04 authorization to modify the protected CI files narrowly for findings F-1..F-9 of `docs/review-records/CI-GATE-AUDIT-2026-12-04.md`. NOT merged, NOT deployed: the GitHub ruleset is NOT changed by this PR (a privileged owner step, section 8). Nothing here changes accounting, product code or a database.

## 1. What changed (files)

| File | Change |
|---|---|
| `tools/verify/verify-head.js` | rewritten decision logic and gate loop (sections 3 to 5) |
| `.github/workflows/merge-gate.yml` | NEW always-on job `merge-gate` (section 2) |
| `.github/required-checks.json` | adds `e2e-fullstack`, a `gate` entry, a clearer note |
| `.github/workflows/e2e-fullstack.yml` | also runs on `push` to `main`; header comment updated (section 6) |
| `tools/verify/ci-guard.js` | `merge-gate.yml` and `.github/rulesets-proposed/` are protected; the gate workflow keeps a pinned shape; only that file may define the job `merge-gate`; the manifest may not list it |
| `tools/verify/check-docs.js` | `e2e-fullstack` workflow mapping; the gate entry and the PREPARED ruleset must agree with the manifest |
| `tools/verify/tests/*.test.js` | 35 + 8 new tests (`verify-head.test.js`, `merge-gate-guard.test.js`); legacy tests adjusted only for the new mandatory inputs (`evalH` wrapper), the new gate workflow (`ci-migration.test.js` carve-out) and the file-name pattern (digits) |
| `.github/rulesets-proposed/protect-main.json` | the PREPARED ruleset (not applied); `protect-main.rollback-2026-12-04.json` is the current one, verbatim, for rollback |
| docs | this file, `CI-BASELINE.md` (rulesets ARE readable), `SESSION-ROTATION.md` section 13, `E2E-FULLSTACK.md`, `DECISIONS.md` D-409, `INTEGRATION-STATUS.md` |

No `tools/verify/golden`, PostgreSQL registry, shard, record-reuse, `backend.yml` or self-hosted twin file is touched; sharding and safe result reuse are unchanged and no test runs twice because of this change.

## 2. The merge gate (`merge-gate`)

* One job, triggers `pull_request` types opened, synchronize, reopened, ready_for_review, labeled, unlabeled; no path filter, no branch filter, no `if` (GitHub counts a SKIPPED required job as passing, so any skip path would be a hole; `ci-guard` pins this).
* Steps: check out ONLY the base branch (`ref: github.event.pull_request.base.ref`, `persist-credentials: false`), set up Node, run `node tools/verify/verify-head.js --pr "$PR_NUMBER" --expect-sha "$HEAD_SHA" --wait 2700 --interval 30 --grace 300 --require-trusted-checkout`. PR number and head SHA come in as environment values (no expression is interpolated into a script).
* Token: `contents/actions/checks/pull-requests: read` only; no secrets, no pull-request code is checked out or executed, so a fork or a malicious PR cannot reach privileges or secrets.
* Hard bounds: the tool's own deadline (2700 s) is shorter than the job `timeout-minutes: 55` backstop; `--wait` is capped at 7200 s; three consecutive GitHub read errors fail closed.
* Self-wait and circularity: the gate is not in the manifest (`verify-head` refuses a manifest that lists `merge-gate`; a check run of that name is ignored; `ci-guard` and `check-docs` enforce it); it has no self-hosted twin (one Windows runner waiting for its own queue would deadlock); no other job `needs` it. Re-runs and superseded runs: concurrency group `merge-gate-<PR>` cancels the older run of a PR; a cancelled gate of an older event is replaced by the newest one on the same head. A manual re-run of a failed required job needs a re-run of the gate (or a push); the gate is not triggered by check completion.
* Cost: hosted ubuntu runner polling for the duration of the slowest required check (one runner, mostly sleeping); worst case 45 minutes, typical 5 to 15.

### Trusted logic: why `pull_request` with a base checkout, not `pull_request_target`

`pull_request_target` would also take the workflow DEFINITION from the base, which is stronger against a PR editing the gate workflow. It is not used because (1) its check runs are attached to the base branch commit, not to the PR head, so GitHub's required-status evaluation of the PR head would not see them (widely reported behaviour; NOT verified in this repository, and a wrong guess would deadlock every merge), and (2) `ci-guard` and `ci-migration.test.js` forbid `pull_request_target` repository-wide (it is the privilege-escalation pattern: PR code with secrets). With `pull_request` the job definition comes from the PR merge ref, so protection against editing the gate has these layers: the verification LOGIC always comes from the base checkout (a PR cannot weaken `verify-head.js` or the manifest that judge it, and the tool refuses to run when its checkout is not on the base branch); the base-copy `ci-guard` (required, always runs from the base) refuses any change of `merge-gate.yml`, `tools/verify/**`, the manifest or the proposed rulesets without the owner label, and pins the gate workflow's shape; the ruleset (once applied) requires `merge-gate` from the GitHub Actions app, so a PR that deletes the job leaves the required check missing (blocked). Residual: a PR carrying `ci-change-approved` can replace the gate job with an echo job; that is the F-6 limitation (section 7), identical in kind to every other protected file.

## 3. Findings F-1..F-9: status

| Finding | Status | How / limitation |
|---|---|---|
| F-1 (PR 452: `in_progress` + success API state; no evidence) | FIXED in the tool, process part PARTIAL | A status other than `completed` is always pending, never green; the gate waits for it with a timeout and then fails closed (remedy: re-run the workflow or push). The merge transcript (command, exit code, UTC time, output) must still be recorded by the merger in `docs/AUTONOMOUS-PROGRESS.md` (SESSION-ROTATION section 13); GitHub cannot enforce that |
| F-2 (most mandatory checks only by agent discipline) | FIXED once the owner applies the ruleset (section 8); the code is complete | `merge-gate` waits for every manifest check that the PR's files require, bound to the exact head; the prepared ruleset requires it. Until the ruleset is applied it is advisory |
| F-3 (renames, deletions) | FIXED | `previous_filename` and deleted names are classified; tests T3 and deletion/rename cases. NOT VERIFIED: whether GitHub's own `paths` filter starts a workflow for the old name of a renamed file; if it does not, the required check never starts and the gate fails after the 300 s grace ("expected 1 run(s)"): touch a file under the old area, or dispatch the workflow |
| F-4 (e2e-fullstack neither required nor run on main) | FIXED, owner-reserved question recorded (section 9, Q1) | listed in the manifest with its workflow filter; also runs on `push` to `main` (about 7 hosted minutes per merge, judged acceptable against Backend about 40) |
| F-5 (head must contain the base tip) | FIXED in the tool; strict setting prepared in the ruleset | `compare/<tip>...<head>` `behind_by > 0` is a terminal refusal; `strict_required_status_checks_policy: true` prepared. Consequence: after every merge each other open PR must merge `main` and re-run its checks (intended, owner requirement 4) |
| F-6 (label approval by the same account) | LIMITATION, not resolved | section 7 |
| F-7 (`--expect-sha`) | FIXED | mandatory, full 40 lowercase hex, exact equality; missing or short is usage error exit 2 (CLI) and a refusal (library) |
| F-8 (re-run attempts hidden) | FIXED | `filter=all` is read; per workflow file and job name the newest run (then attempt) is authoritative, an older failed/cancelled one is a printed warning (`--strict-attempts` refuses); a re-run that fails, is cancelled or is running is never green |
| F-9 (manifest from cwd; 3000-file cap) | FIXED | the manifest is the one next to the script (trusted checkout), path and sha256 printed; declared `changed_files` must be fully listed and a count of 3000 or more is a hard error |

## 4. Decision rules of `verify-head.js`

1. Required set: manifest checks whose `paths` match any new OR previous file name of the PR.
2. Evidence: a check run counts only when created by the GitHub Actions app (15368), bound to an allowed workflow file of the manifest, the same repository and head SHA, event pull_request/push, and a matching job in the run's job list (unchanged proof, `bindRuns`); an unproven run of a required name on the head is a (waitable) problem, never ignored.
3. Authoritative run per workflow file and name: highest run id then attempt. `skipped` runs are ignored only when another proven non-skipped run of that name exists on the head (hosted job plus skipped self-hosted twin, same names); skipped everywhere is refused.
4. Conclusions: only `success` passes. `failure`, `cancelled`, `neutral`, `timed_out`, `stale`, `action_required`, `startup_failure` are terminal refusals. `queued`, `in_progress`, `waiting`, `pending` (and `in_progress` with a conclusion) are pending.
5. Missing: a required check with no run is waitable only while a workflow file of that check has a run on the head that is not completed, or no such run exists yet and the 300 s start grace has not passed. A workflow that finished without producing the job, or never started after the grace, is terminal. A check that exists only for an older SHA is a refusal.
6. Terminal at once: head differs from `--expect-sha`, PR not open, head behind the base tip, undeterminable base containment, file listing incomplete or at the cap, listing of check runs shorter than `total_count` (waitable, then timeout).
7. `--wait` loop: poll every `--interval` (minimum 5 s); success returns 0; any terminal problem returns 1 immediately; pending problems return 1 at the deadline ("timed out"); the deadline is computed from a monotonic start, never extended.
8. `--require-trusted-checkout`: the checkout holding the script must be the base branch tip or its ancestor and must not be the PR head.

## 5. Tests (all run in `guard-selftest`, which already executes `node --test tools/verify/tests/*.test.js`)

Before this change: 130 tests (129 pass, 1 intentional skip). After: 173 (172 pass, the same 1 intentional skip): 35 in `verify-head.test.js` and 8 in `merge-gate-guard.test.js`, none removed or weakened. T1 to T5 of the audit (e2e-fullstack failed, e2e-fullstack running, backend rename out of `src/backend`, short `--expect-sha`, omitted `--expect-sha`) are reproduced as regression tests and are refused; further cases: deletions, the 3000-file cap and the declared-count mismatch, cancelled/neutral/timed_out/stale/action_required/failure, queued/waiting/in_progress-with-conclusion, stale SHA, other app/workflow/repository/event, skipped twin next to a real run, skipped everywhere, duplicate names across workflows, re-run after failure (success, failure again, cancelled, running), superseded cancelled run, self-wait (manifest listing the gate, a `merge-gate` check run), the timeout, pending to success, pending to failure, never-started grace, finished-without-job, GitHub read errors, truncated listing, base behind/unknown, closed PR, trusted-checkout ancestry, the CLI usage errors and the manifest path, the live `collect()` path with REST fixtures, the gate workflow shape (26 mutations), the prepared ruleset against the manifest and against the recorded current ruleset.

## 6. Mandatory coverage and the e2e-fullstack decision

Manifest coverage now: always-on `docs-traceability`, `ci-guard`, `secret-scan`, `dependency-scan` (the security audits), `guard-selftest`; `backend-build-test`; `postgres-integration` (the aggregator of the four `pg-shard` jobs: a failed, cancelled or running shard fails or withholds the aggregator, and the shard job names are deliberately NOT listed so a shard rename or the record-only reuse cannot create a false requirement); `frontend-build-test`; `e2e-smoke`; `e2e-fullstack` (new); `desktop-build`; `picomatch-policy-validation`; `picomatch-artifact-inspection`.

e2e-fullstack decision (default fail-safe): REQUIRED for the paths of its filter. It already runs on every such PR, so there is no new PR cost; it adds about 7 hosted minutes per merge to `main` (push trigger). Alternative kept open for the owner (Q1): advisory only. Consequence in self-hosted runner mode: the job is skipped (no twin), which the gate refuses; switching `HASM_RUNNER_MODE` to `self-hosted` therefore needs an e2e-fullstack twin or an explicit owner decision first.

## 7. F-6 and independent review: what is technically possible (NOT resolved)

The agent works through the owner's own GitHub login (`merged_by` and labels are `salem2020s`), so GitHub cannot tell an owner action from an agent action. Options, none of which is implemented because each needs a separate identity or an owner decision:

1. A second GitHub account (a bot or a human reviewer) as the only CODEOWNER of `/.github/`, `/tools/verify/`, `/CLAUDE.md` with `require_code_owner_review: true` in the ruleset: effective only if the agent cannot act as that account (separate machine or credentials), and GitHub does not let a PR author approve their own PR (so a single account cannot do it). CODEOWNERS today lists `@salem2020s` only.
2. A GitHub Environment with required reviewers and "prevent self-review" gating a job that protected PRs depend on: same requirement of a second account.
3. A signed approval: the owner signs a commit or tag with a key the agent cannot use (hardware key); the gate would verify the signature (`verification.verified`, signer) before accepting protected changes. Needs owner key management and a gate extension; not built here.
4. Label timeline checks (who applied `ci-change-approved`, and that it was applied after the last push): the actor is still the same account, so no gain; not built.

So `ci-change-approved`, the "owner explicit instruction" rule and the independent-review rule stay enforced by discipline and by `ci-guard`'s detection of protected changes, and the independent full-diff review remains a recorded-process gate, not a GitHub-enforced one. This is documented, not claimed resolved.

## 8. Safe bootstrap sequence (ruleset transition)

Principle: the new required check must exist and be provably green on real PRs BEFORE the ruleset requires it, and the PR that introduces it must not depend on it.

1. This PR is opened as a Draft under the EXISTING ruleset (five unpinned always-on contexts, strict off). It touches protected files: label `ci-change-approved`, explicit owner instruction in the same conversation, independent full-diff review recorded, exact-head gates. It is never self-merged by an agent without that instruction. Its own `merge-gate` job runs from the PR's workflow but checks out `main`, which still has the OLD `verify-head.js` (it ignores the new flags and judges while sibling checks are still running): an expected red or unreliable status, NOT required, so it cannot block. Extra evidence for this one PR: run the NEW tool from the PR branch with `--wait` after the other checks finished (documented exception, because the code being introduced cannot be run from `main`), and the old tool from `main` as usual.
2. Merge it under the existing protections (merge commit, `--match-head-commit`). Verify the merge commit and the post-merge `main` runs (Backend, Frontend, Desktop, Picomatch, Verification, and the new `e2e-fullstack` push run) are green; keep ordinary merges frozen until step 5.
3. Make `merge-gate` appear on every open PR: each must contain the new `main` (merge `main` into it; this also satisfies strict) which pushes a head and starts the gate. Check with `gh api repos/<repo>/commits/<head>/check-runs --jq '.check_runs[]|select(.name=="merge-gate")|[.conclusion,.status]'`.
4. OWNER / privileged step (not done by this PR, not by an agent unless the owner instructs it): apply the prepared ruleset: `gh api -X PUT repos/salem2020s/hasm/rulesets/27403223 --input .github/rulesets-proposed/protect-main.json`. It differs from the current ruleset ONLY in the required status checks (adds `merge-gate`, pins all six to `integration_id` 15368, `strict_required_status_checks_policy: true`; a test pins that). Rollback in one call: the same command with `.github/rulesets-proposed/protect-main.rollback-2026-12-04.json`.
5. Verify (read-only): `gh api repos/salem2020s/hasm/rulesets/27403223` and `rules/branches/main` show the six contexts with `integration_id` 15368 and strict true; open a throwaway docs PR and confirm that merging is refused until `merge-gate` and the five checks are green, that a PR behind `main` is refused (strict) and that `merge-gate` fails on a PR with a failing required path-filtered check. Only then resume ordinary merges. Record the transcript in `docs/AUTONOMOUS-PROGRESS.md` and `docs/INTEGRATION-STATUS.md`.
6. If anything misbehaves: roll back with the rollback file (one call), keep the merge freeze, report.

Why not require the path-filtered checks (`backend-build-test` and the others) by name in the ruleset: a required check whose workflow does not start for a PR (path filter) never reports and would hang that PR; the gate computes the applicable set per PR instead. Why the five always-on names stay in the ruleset although the gate also waits for them: belt and braces, now pinned to the Actions app; note GitHub treats a skipped same-name self-hosted twin run as passing for the ruleset, which is why `merge-gate` (no twin) is the check that carries the proof.

## 9. Open questions for the owner

* Q1 (F-4): e2e-fullstack required plus run on `main` pushes (implemented, fail-safe) versus advisory. Also: in self-hosted mode it needs a twin or a waiver.
* Q2 (F-6, section 7): provide a second identity (or a signing key) if enforcement of owner-only approval and independent review is wanted; until then it is discipline.
* Q3 (step 4 of section 8): the privileged ruleset update and who performs it.
* Q4: the gate costs up to 45 hosted minutes of polling per pull-request event in the worst case; accepted by default (cancel-in-progress limits it to one run per PR). Cheaper variants (a `workflow_run` based gate) were not built because they cannot attach a required status to the PR head without write permissions.

## 10. Honest limitations

* The gate proves the checks of the manifest for the exact head; it does not replace the independent review, the review records or the post-merge `main` CI.
* GitHub API states (for example PR 452's `in_progress` with a conclusion) are taken at face value; an inconsistent record blocks until it settles or the run is re-run.
* The merge itself can still be issued by anyone with write access who ignores a red `merge-gate` until the ruleset is applied; afterwards GitHub blocks it, except for a repository admin changing the ruleset (no bypass actors are configured, but an admin can edit the ruleset; that is the owner's action).
* A superseded failed attempt is a warning by default; policy for flaky re-runs stays in the review record.
* NOT VERIFIED here: how GitHub evaluates a ruleset context that has both a skipped and a running same-name run, the `paths` behaviour for renames, and the `pull_request_target` check-attachment claim of section 2.
