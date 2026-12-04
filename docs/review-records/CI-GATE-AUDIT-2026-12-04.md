# CI gate integrity audit (2026-12-04)

* **Subject:** whether merges reached `main` without every mandatory check completing green on the exact merged head; behaviour of `tools/verify/verify-head.js`; CI optimizations; server-side branch rules.
* **Pull requests audited:** #452, #469, #472, #473, #474.
* **`main` at audit time:** `631ddc60a7e764f66036be569f8524577f5955bb` (merge of #474).
* **Auditor context:** separate subagent (Claude Opus 5.5, Anthropic model family), read-only audit, not the author of any audited PR. Prompt (from the lead, summarized): independently verify verify-head behaviour (do not trust its "green"), the check runs of the five merged heads against the merge timestamps, CI optimizations, and the server-side rules; record defects with severity, reproductions and corrective patches; do not edit protected files.
* **Method:** `git` plus `gh api` REST only (no `gh pr`, no GraphQL). Main's copy of `verify-head.js` and `.github/required-checks.json` (`git show origin/main:...`) were copied to a scratch directory and (a) run live against the five PRs, (b) driven through `evaluate()` with fixtures. Raw data: `commits/<head>/check-runs?filter=all` (paged), `actions/runs?head_sha=`, `actions/jobs/<id>` (steps), `issues/<n>/timeline`, `compare/<base>...<head>`, `rulesets`, `rules/branches/main`.

## 1. Verdict per pull request

| PR | Merged head (2nd parent of merge) | Merge commit | Merged at (UTC) | Touched areas | Required checks (manifest) | All required completed green on the exact head before merge? |
|---|---|---|---|---|---|---|
| 452 | `b926abc87a3398a2925a05033bc18c0672640da3` | `4159c872` | 2026-12-03 20:56:45 | docs only | 5 always-on | **UNCERTAIN / formally NO**: every job's steps succeeded, but the API reports `docs-traceability` as `status: in_progress` (conclusion `success`); main's `verify-head.js` refuses this head today (`docs-traceability: still in_progress`). Merged 5 s after `ready_for_review`. See F-1. |
| 469 | `1899855d3d6aa6249e3b0bf6727bf581b138abab` | `784b1524` | 2026-12-04 09:53:08 | frontend, e2e specs, docs | 5 always-on + frontend-build-test, e2e-smoke, desktop-build, picomatch-policy-validation, picomatch-artifact-inspection | **YES** (last required completed 09:48:21; verify-head green today) |
| 472 | `6247d116ff4196ba2d1c81ac1340b19513ab9706` | `b196a320` | 2026-12-04 10:25:25 | frontend, docs | same 10 | **YES** (last required 10:09:40) |
| 473 | `50c48ce4f8c0941061e0d039408b20ae02179933` | `df00cd52` | 2026-12-04 11:25:24 | frontend, docs | same 10 | **YES** (last required 11:17:59) |
| 474 | `e9ae1e92f0648c5163c687999ebccac1c954e462` | `631ddc60` | 2026-12-04 11:55:20 | frontend, docs | same 10 | **YES** (last required 11:53:03; non-required e2e-fullstack finished 11:55:06, 14 s before the merge) |

For every PR the merge commit's second parent equals `pulls/<n>.head.sha`, and `compare/<first parent>...<head>` is `ahead` with `behind_by: 0`: each merged head already contained the `main` tip it was merged into, so the PR runs (merge ref = head tree) tested the merged tree. No PR touched `src/backend/**` or `tests/**`, so `backend-build-test`, `postgres-integration` (and its `pg-shard` jobs) were not required on any audited PR; they ran and passed on every post-merge `main` push (section 3).

### Why "verify-head green within about 15 s after ready-for-review" is genuine for #469 to #474

No workflow listens to `ready_for_review` (`verification.yml` types: opened, synchronize, reopened, labeled, unlabeled; the others use the default opened/synchronize/reopened). The checks ran when the last commit was pushed while the PR was still a draft, and had finished minutes before the PR was marked ready:

| PR | Last head push | Last required check completed | ready_for_review | merged | margin last required to merge |
|---|---|---|---|---|---|
| 452 | 20:50:54 | 20:52:35 (dependency-scan) | 20:56:40 | 20:56:45 | 4 min 10 s (but see F-1) |
| 469 | 09:42:35 | 09:48:21 (picomatch-artifact-inspection) | 09:52:29 | 09:53:08 | 4 min 47 s |
| 472 | 10:03:54 | 10:09:40 (picomatch-artifact-inspection) | 10:24:57 | 10:25:25 | 15 min 45 s |
| 473 | 11:13:16 | 11:17:59 (e2e-smoke) | 11:24:55 | 11:25:24 | 7 min 25 s |
| 474 | 11:47:50 | 11:53:03 (e2e-smoke) | 11:54:52 | 11:55:20 | 2 min 17 s |

So the tool did not read an incomplete set for #469 to #474: there was exactly one workflow run per workflow per head (no superseded or re-run attempts, `run_attempt` 1 everywhere), and each required check run was `completed/success` before the merge.

## 2. Evidence: check runs on the exact merged heads

Durations are `completed_at - started_at` of the GitHub Actions job (app id 15368). Every non-skipped job was inspected through `actions/jobs/<id>`: no step of any required job was skipped or failed (the only skipped step anywhere is e2e-fullstack's "Upload failure artifacts - failed runs only", which is correct). The `skipped` check runs of the same names belong to the `*-selfhosted.yml` twins (mode gate) and are not counted by verify-head.

### PR 452 (`b926abc8`), Verification run 47200320587 (success, created 20:51:02, updated 20:52:36)

| Check | Status / conclusion (API now) | Started | Completed | Duration |
|---|---|---|---|---|
| ci-guard | completed / success | 20:51:40 | 20:51:57 | 17 s |
| guard-selftest | completed / success | 20:51:40 | 20:52:04 | 24 s |
| secret-scan | completed / success | 20:51:40 | 20:51:47 | 7 s |
| dependency-scan | completed / success | 20:51:40 | 20:52:35 | 55 s |
| docs-traceability | **in_progress / success** (job 144590206443; all 7 steps `completed/success`, `node tools/verify/check-docs.js` step success) | 20:51:40 | 20:51:47 | 7 s |

Twin run 47200320251 (Verification self-hosted): 5 x skipped.

### PR 469 (`1899855d`)

| Check | Run | Conclusion | Started | Completed | Duration |
|---|---|---|---|---|---|
| docs-traceability | 47309064156 | success | 09:42:47 | 09:42:56 | 9 s |
| ci-guard | 47309064156 | success | 09:42:47 | 09:42:58 | 11 s |
| secret-scan | 47309064156 | success | 09:42:47 | 09:43:03 | 16 s |
| guard-selftest | 47309064156 | success | 09:42:47 | 09:43:10 | 23 s |
| dependency-scan | 47309064156 | success | 09:42:47 | 09:43:46 | 59 s |
| frontend-build-test | 47309064163 | success | 09:42:47 | 09:45:16 | 2 min 29 s |
| e2e-smoke | 47309064163 | success | 09:42:47 | 09:48:06 | 5 min 19 s |
| desktop-build | 47309064178 | success | 09:42:46 | 09:45:51 | 3 min 5 s |
| picomatch-policy-validation | 47309064648 | success | 09:42:47 | 09:45:48 | 3 min 1 s |
| picomatch-artifact-inspection | 47309064648 | success | 09:42:48 | 09:48:21 | 5 min 33 s |
| e2e-fullstack (not required) | 47309064288 | success | 09:42:47 | 09:50:07 | 7 min 20 s |

### PR 472 (`6247d116`)

| Check | Run | Conclusion | Started | Completed | Duration |
|---|---|---|---|---|---|
| docs-traceability / ci-guard / secret-scan / guard-selftest / dependency-scan | 47312395958 | success x5 | 10:04:52 | 10:05:00 / 10:05:09 / 10:05:04 / 10:05:22 / 10:05:40 | 8 s / 17 s / 12 s / 30 s / 48 s |
| frontend-build-test | 47312396018 | success | 10:04:25 | 10:07:18 | 2 min 53 s |
| e2e-smoke | 47312396018 | success | 10:04:25 | 10:08:48 | 4 min 23 s |
| desktop-build | 47312395935 | success | 10:04:21 | 10:07:53 | 3 min 32 s |
| picomatch-policy-validation | 47312396066 | success | 10:04:14 | 10:07:23 | 3 min 9 s |
| picomatch-artifact-inspection | 47312396066 | success | 10:04:14 | 10:09:40 | 5 min 26 s |
| e2e-fullstack (not required) | 47312395940 | success | 10:04:25 | 10:12:07 | 7 min 42 s |

### PR 473 (`50c48ce4`)

| Check | Run | Conclusion | Started | Completed | Duration |
|---|---|---|---|---|---|
| docs-traceability / ci-guard / secret-scan / guard-selftest / dependency-scan | 47323229377 | success x5 | 11:13:27 | 11:13:35 / 11:13:34 / 11:13:37 / 11:13:58 / 11:14:10 | 8 s / 7 s / 10 s / 31 s / 43 s |
| frontend-build-test | 47323229403 | success | 11:13:44 | 11:17:10 | 3 min 26 s |
| e2e-smoke | 47323229403 | success | 11:13:44 | 11:17:59 | 4 min 15 s |
| desktop-build | 47323229401 | success | 11:13:31 | 11:16:36 | 3 min 5 s |
| picomatch-policy-validation | 47323229359 | success | 11:13:43 | 11:16:17 | 2 min 34 s |
| picomatch-artifact-inspection | 47323229359 | success | 11:13:43 | 11:17:17 | 3 min 34 s |
| e2e-fullstack (not required) | 47323229386 | success | 11:13:43 | 11:21:37 | 7 min 54 s |

### PR 474 (`e9ae1e92`)

| Check | Run | Conclusion | Started | Completed | Duration |
|---|---|---|---|---|---|
| docs-traceability / ci-guard / secret-scan / guard-selftest / dependency-scan | 47328423707 | success x5 | 11:48:00 | 11:48:07 / 11:48:10 / 11:48:15 / 11:48:26 / 11:48:39 | 7 s / 10 s / 15 s / 26 s / 39 s |
| frontend-build-test | 47328423572 | success | 11:48:00 | 11:50:30 | 2 min 30 s |
| e2e-smoke | 47328423572 | success | 11:48:00 | 11:53:03 | 5 min 3 s |
| desktop-build | 47328423680 | success | 11:48:00 | 11:52:03 | 4 min 3 s |
| picomatch-policy-validation | 47328423636 | success | 11:48:00 | 11:50:19 | 2 min 19 s |
| picomatch-artifact-inspection | 47328423636 | success | 11:48:00 | 11:52:34 | 4 min 34 s |
| e2e-fullstack (not required) | 47328423798 | success | 11:48:16 | 11:55:06 | 6 min 50 s |

Durations are consistent with `docs/CI-BASELINE.md` section 4 and with each other; none is implausibly short (no job skipped its real work). `record-reuse.js` (the only result-reuse mechanism) applies to `postgres-integration`/`pg-shard` only, which none of these PRs required.

## 3. Post-merge `main` push runs

Every merge commit ran Backend (backend-build-test, pg-shard 1-4, postgres-integration), Frontend, Desktop, Picomatch and Verification on `push`; all non-skipped check runs are `completed/success`; twins and Linux verification skipped (mode gate). e2e-fullstack has no `push` trigger and never runs on `main`.

| Merge commit | Backend run (completed) | Frontend | Desktop | Picomatch | Verification | Result |
|---|---|---|---|---|---|---|
| `4159c872` (#452) | 47201341607 (21:20:56) | success | success | success | success | all green |
| `784b1524` (#469) | 47310701704 (10:15:21) | success | success | success | success | all green |
| `b196a320` (#472) | 47315782451 (10:46:02) | success | success | success | success | all green |
| `df00cd52` (#473) | 47325097296 (11:41:44) | success | success | success | success | all green |
| `631ddc60` (#474) | 47329518938 (12:15:57) | success | success | success | success | all green |

#452 was merged while the `main` push run of `d9b17b15` (committed 20:41:58) was still running; the policy permits that (the merge counts as unverified until it finishes); no `main` failure occurred in the window.

## 4. How `verify-head.js` decides (Scope A)

* **Required set:** for each manifest entry, required iff some file name from `pulls/<n>/files` matches one of its `paths` (own glob: `**` any characters, `*` no slash). Manifest paths equal the workflow `pull_request.paths` filters (backend, frontend, desktop, picomatch; the five verification checks use `**`). Only the 12 manifest names are ever evaluated; every other check run (e2e-fullstack, pg-shard, desktop-package, windows-*) is ignored whatever its state.
* **Exact head:** head SHA is read from `pulls/<n>` and check runs from `commits/<head>/check-runs` (REST default `filter=latest`). A run counts only if `head_sha` equals the head, app id is 15368, the details_url run has the same head SHA, repository, event `pull_request`/`push`, a workflow path listed for that check in the manifest, and the run's job list (`filter=all`) contains the same job id, name, SHA, status and conclusion. Merge refs or the base cannot satisfy it.
* **States:** `queued`, `in_progress`, `waiting` -> refused (`still <status>`); missing -> refused (`expected 1 run(s)`); only on an older SHA -> refused; `cancelled`, `failure`, `neutral`, `timed_out`, `action_required`, `stale` -> refused (`conclusion X`); `skipped` -> ignored only when another proven non-skipped run of that name exists, refused when all are skipped; a same-name job from another workflow -> refused (fail closed). Multiple runs of one name: every non-skipped one must be success (more than `count` is allowed).
* **Aggregated postgres:** `postgres-integration` is the aggregator (`needs: pg-shard`, `if: always()`, first step `test needs.pg-shard.result = success`), so a failed, cancelled or running shard makes it fail or keeps it missing/pending: refused. The shard names are not evaluated by the tool, which is correct given the aggregator.
* **Superseded/cancelled:** PR concurrency cancels runs of an OLDER head; those check runs carry the old SHA and are ignored. A cancelled run on the SAME head is visible (different check suite) and refuses (fail closed; it can block until re-run, never false green).

Fixture run of main's `evaluate()` (script in section 7): 6 GREEN cases that should arguably not be green (T0 is the legitimate baseline) and 8 correctly refused controls:

```
GREEN   T0 baseline (PR 474 shape)
GREEN   T1 e2e-fullstack FAILED on head
GREEN   T2 e2e-fullstack still in_progress
GREEN   T3 rename src/backend/X.cs -> docs/X.cs, backend + postgres FAILED on head
GREEN   T4 --expect-sha one-character prefix
GREEN   T5 --expect-sha omitted
REFUSED C1 control: status in_progress with conclusion success (PR 452 docs-traceability shape)
REFUSED C2 control: e2e-smoke cancelled
REFUSED C3 control: e2e-smoke only skipped (twin)
REFUSED C4 control: e2e-smoke missing (queued workflow, no job yet)
REFUSED C5 control: e2e-smoke success only on an older SHA
REFUSED C6 control: same-name job from another workflow
REFUSED C7 control: queued second run besides a success
REFUSED C8 control: postgres-integration in_progress, pg-shards running
```

Live run of main's copy (`node verify-head.js --pr <n>` from the repository root, manifest from `origin/main`): #469, #472, #473, #474 "All required checks are green"; **#452 "HEAD VERIFICATION FAILED: docs-traceability: still in_progress"**.

Conclusion for Scope A: for the checks it covers, the tool is fail-closed and binds to the exact head SHA; I found no path where a pending, missing, cancelled, skipped or other-SHA required check is reported green. Its gaps are coverage (what it does not look at) and the fact that nothing forces it to be run.

## 5. Branch protection and rulesets (Scope D)

* Classic branch protection on `main`: **none** (`GET branches/main/protection` -> 404 "Branch not protected").
* Ruleset `ProtectMain` (id 27403223), enforcement `active`, target `~DEFAULT_BRANCH`, `bypass_actors: []`, `current_user_can_bypass: never`. Rules:
  * `deletion`, `non_fast_forward` (no deletion, no force-push of `main`).
  * `pull_request`: `required_approving_review_count: 0`, `require_code_owner_review: false`, `require_last_push_approval: false`, `dismiss_stale_reviews_on_push: false`, merge methods merge/squash/rebase. A PR is required (no direct push), but **no review is enforced**.
  * `required_status_checks`: **only** `ci-guard`, `secret-scan`, `dependency-scan`, `docs-traceability`, `guard-selftest`, **no `integration_id`** (any app or commit status with that context name counts), **`strict_required_status_checks_policy: false`** (branch need not be up to date).
* Repository: public, `allow_auto_merge: false`. Merges are performed by the account `salem2020s` (the owner's account, admin permission) through the agent's `gh` login.

| Gate (CLAUDE.md merge policy) | Enforced by GitHub | Enforced only by agent discipline |
|---|---|---|
| Merge only through a PR; no direct push / force-push / deletion of `main` | yes (ruleset) | |
| Merge exactly the verified head (`PUT pulls/<n>/merge` with `sha=` / `--match-head-commit`) | yes, but only if the caller passes `sha`; GitHub then refuses (409) when the head moved | passing `sha` at all |
| No merge conflicts | yes | |
| 5 always-on verification checks green | yes, by context name only; GitHub counts a `skipped` check run as passing for a required check, and the self-hosted twins publish skipped runs under the same five names; not pinned to the GitHub Actions app | |
| frontend-build-test, e2e-smoke, desktop-build, picomatch-*, backend-build-test, postgres-integration green on the exact head | **no** | `verify-head.js` (only when run, from main's copy, with `--expect-sha`) |
| Head contains the current `main` tip (tested merge result = merged tree) | **no** (strict off) | manual (`compare`); verify-head does not check it |
| Independent full-diff review, no Critical/High | **no** (0 approvals required) | review record in `docs/review-records/` |
| Never-self-merged list (protected files) | partly: `ci-guard` (required) refuses protected-file changes without the `ci-change-approved` label, but the label can be applied by the same owner account the agent uses | yes |
| `main` CI healthy before the next merge | **no** | yes |

The observed #452 merge shows the server-side gate accepted a head on which the API still reports the required `docs-traceability` hosted job as `in_progress`; whether GitHub counted the skipped twin of the same name or a completed state it saw internally cannot be determined from outside.

## 6. Findings

### F-1 (High, process): PR 452 merged while the mandatory gate tool refuses its head; no recorded gate evidence

* **Where:** PR 452, head `b926abc8`, check run 144590206443 (`docs-traceability`, Verification run 47200320587).
* **Problem:** the job's API state is `status: in_progress, conclusion: success, completed_at 20:51:47` (an inconsistent GitHub record; all 7 steps `completed/success`, the run and check suite `completed/success`). Main's `verify-head.js` refuses the head today. The PR was merged 5 s after `ready_for_review` (20:56:40 -> 20:56:45). No `verify-head` transcript for #452 exists in the repository (records `PR-452-review*.md` explicitly leave the exact-head gate to "the merge gate must confirm it with verify-head"; `AUTONOMOUS-PROGRESS.md`/`INTEGRATION-STATUS.md` contain no merge-gate result for #452). Either verify-head was not run, its refusal was ignored, or the API state changed after the merge; none can be proven. The server-side ruleset did not stop the merge.
* **Substantive impact:** none observed: the docs check itself succeeded (step success), and the post-merge `main` Verification run 47201341862 succeeded on `4159c872`. The defect is the integrity of the gate, which is exactly the owner's concern.
* **Reproduction:** `node <main copy>/tools/verify/verify-head.js --pr 452` -> `HEAD VERIFICATION FAILED: docs-traceability: still in_progress` (exit 1); `gh api repos/salem2020s/hasm/actions/jobs/144590206443 --jq '{status,conclusion}'` -> `in_progress`, `success`.
* **Correction:** (a) record for every merge the verify-head command line, exit code, UTC time and stdout in `docs/AUTONOMOUS-PROGRESS.md` (no merge without the transcript); (b) treat an inconsistent `in_progress` + conclusion record as a blocker, resolved by re-running the whole workflow run (`POST actions/runs/<id>/rerun`) or pushing a new head, never by merging over it; (c) the server-side gate of F-2. Record #452 in `AUTONOMOUS-PROGRESS.md` as "exact-head gate NOT VERIFIED (docs-traceability API state in_progress), post-merge main green".

### F-2 (High, structural): most mandatory checks are enforced only by agent discipline

* **Problem:** the ruleset requires only the five always-on names, not pinned to GitHub Actions, without strict up-to-date, with no review. `frontend-build-test`, `e2e-smoke`, `desktop-build`, both picomatch checks, `backend-build-test` and `postgres-integration` (the long ones the owner named) are not known to GitHub as required. A `PUT pulls/<n>/merge` issued without first running verify-head (or ignoring its exit code) merges while they are queued, running, failed or absent. The same holds for the review gate (0 approvals). verify-head is correct but optional.
* **Reproduction (by configuration, not executed):** on any frontend PR whose always-on checks are green, `gh api -X PUT repos/salem2020s/hasm/pulls/<n>/merge -f sha=<head> -f merge_method=merge` succeeds while `e2e-smoke` is still `in_progress`, since `rules/branches/main` lists only the five names.
* **Correction (protected: needs one explicit owner instruction; dedicated, independently reviewed PR):** add an always-on job `merge-gate` to `.github/workflows/verification.yml` (no self-hosted twin, or the twin under a different name), triggered on `pull_request` types opened, synchronize, reopened, ready_for_review, labeled, unlabeled, that checks out `main` (the base), and runs main's `node tools/verify/verify-head.js --pr ${{ github.event.pull_request.number }} --expect-sha ${{ github.event.pull_request.head.sha }} --wait 3000` (new `--wait <seconds>`: poll every 30 s while the only problems are `still queued/in_progress` or `expected 1 run(s)` for checks whose workflow run for this head exists and is not completed; fail on anything else or on timeout), with `actions: read`, `pull-requests: read`. Then (owner) add `merge-gate` to the ruleset with `integration_id: 15368`, pin the existing five to 15368, and set `strict_required_status_checks_policy: true` (or adopt a merge queue). This moves the exact-head rule server-side without making path-filtered workflows required by name (which would hang on PRs that do not trigger them). Regression tests in `tools/verify/tests/verify-head.test.js`: wait mode returns 0 after a pending -> success transition (mocked `api`), returns 1 on pending -> failure, times out to 1, never waits on `cancelled`/`skipped`-only.

### F-3 (Medium): renamed files are classified by the new path only

* **Where:** `verify-head.js` `main()`: `ghPages(.../pulls/<pr>/files..., p => p.map(f => f.filename))` drops `previous_filename`.
* **Problem:** a PR that renames `src/backend/X.cs` to `docs/X.cs` (or out of `tests/**`, `src/frontend/**`) changes the backend build, but the backend checks are not required; a failed backend run on the head is ignored. Fixture T3 is GREEN with `backend-build-test` and `postgres-integration` both `failure`. Whether GitHub's own `paths` filter starts Backend for such a rename was NOT VERIFIED; if it does not, nothing tests the change before merge (the unfiltered `main` push run catches it after the merge).
* **Correction (protected):** `p.flatMap(f => [f.filename, f.previous_filename].filter(Boolean))`; test: fixture `files: [{filename:"docs/X.cs", previous_filename:"src/backend/X.cs"}]` with no backend runs must refuse (`backend-build-test: expected 1 run(s)`). Because the path filter may not start the workflow, document the remedy (touch a file under the old area, or add `workflow_dispatch` to backend/frontend/desktop workflows, which is not protected for those files but is guarded by ci-guard).

### F-4 (Medium, policy for the owner): e2e-fullstack is neither a merge gate nor run on `main`

* **Problem:** `e2e-fullstack` (the only real Browser -> API -> PostgreSQL test) is documented as not required (`e2e-fullstack.yml` header, `docs/E2E-FULLSTACK.md`), so verify-head ignores a failing or running e2e-fullstack (fixtures T1, T2 GREEN), and the workflow has no `push` trigger, so a regression it would catch is never surfaced after merge either. In the audited PRs it happened to finish green before every merge (for #474 with 14 s to spare); earlier records show merges evaluated while it was still running (`PR-357-review-2.md`).
* **Correction (owner decision; protected manifest change):** either add `{"name":"e2e-fullstack","count":1,"paths":["src/frontend/**","src/backend/**","scripts/e2e-fullstack/**",".github/workflows/e2e-fullstack.yml"],"workflows":[".github/workflows/e2e-fullstack.yml"]}` to `.github/required-checks.json` (manifest paths must equal the workflow filter; check-docs enforces it) and a self-hosted-mode policy for it, or keep it advisory and add `push: branches: [main]` so `main` is checked. Until then the merge procedure should at least refuse a merge while e2e-fullstack is failed or running on the head (recorded in the review record).

### F-5 (Medium): the head must contain the current `main` tip, but nothing checks it automatically

* **Problem:** CLAUDE.md requires merging `main` into the PR when `main` moved after the checks ran. verify-head reads no base information and the ruleset is not strict, so a head tested against an older `main` passes every automated gate (`docs/CI-BASELINE.md` section 10 (d) already notes this). All five audited heads were up to date (`behind_by: 0`), so no actual violation was found.
* **Correction (protected):** in `main()`, read `pulls/<n>.base.ref`, then `compare/<base tip>...<head>`; add `problems.push("head does not contain the current <base> tip <sha7>: merge <base> and re-run the checks")` when `behind_by > 0`. Fixture input gets `baseBehindBy`; tests: 0 -> green, 1 -> refused. Server-side alternative: `strict_required_status_checks_policy: true` (owner).

### F-6 (Medium, structural): owner approval of protected-file changes is a label the agent can set

* **Problem:** `ci-guard` accepts protected-file changes when the PR carries `ci-change-approved`. The agent operates with the owner's account (`merged_by: salem2020s`), so GitHub cannot distinguish an owner-applied label from an agent-applied one; the "never self-merged without owner instruction" rule is discipline only.
* **Correction (owner):** apply the label only from a separate owner identity or require a CODEOWNERS review from a second account for protected paths (`require_code_owner_review: true` with a code owner the agent cannot act as); alternatively have ci-guard read the label's `labeled` timeline actor and require it to be a listed identity the agent does not use.

### F-7 (Low): `--expect-sha` accepts any prefix and is optional

* **Problem:** `headSha.startsWith(expectSha)` accepts a one-character prefix (fixture T4 GREEN) and omission disables the binding (T5 GREEN). The merge's `sha=` still binds the merged commit, so this weakens evidence, not the merge.
* **Correction (protected):** require `--expect-sha` with `/^[0-9a-f]{40}$/` and exact equality; exit 2 otherwise. Tests: short SHA -> exit 2, mismatch -> refused, exact -> green.

### F-8 (Low): re-run attempts hide earlier failures

* **Problem:** check runs are read with the REST default `filter=latest`; a re-run of a failed job replaces the failed attempt in the listing, so "re-run until green" on a flaky test is invisible to the gate and to the record. No re-run attempt (`run_attempt > 1`) exists in the last 1000 workflow runs, so this did not occur in the audited window.
* **Correction:** also read `filter=all`, print each superseded failed attempt as a warning (not a refusal), and require the review record to justify it.

### F-9 (Low): manifest and file-count robustness

* The manifest defaults to `.github/required-checks.json` in the current directory; run from a PR checkout it would use the PR's own (possibly weakened) manifest. Correction: default to `git show origin/main:.github/required-checks.json` and print which manifest was used.
* `pulls/<n>/files` returns at most 3000 files; beyond that the touched set is silently truncated. Correction: compare the collected count with `pulls/<n>.changed_files` and refuse when smaller.

## 7. CI optimizations (Scope C)

* **PostgreSQL sharding (B2, D-315):** 4 `pg-shard` matrix jobs + aggregator `postgres-integration` (`if: always()`, refuses unless `needs.pg-shard.result == success`, re-verifies class counts from raw TRX of the current run and attempt, whole-assembly discovery). No gap found: a failed/cancelled shard fails the aggregator; a running shard leaves it missing (refused).
* **Record-only reuse (A1, `tools/verify/record-reuse.js`):** `postgres-integration`/`pg-shard` may skip heavy steps on a head whose tree differs from an earlier successful run of the same PR only in `docs/review-records/*.md`, with the current base tip contained in both heads, `pull_request` only, one PR per branch, no retargeting; any doubt -> full run; never on `push`. The resulting check run is `success` with about 30 s shards and verify-head cannot tell it from a full run (by design). Residual risk Low and documented (repository variables, runner image, service tags not part of the identity). Not exercised by the audited PRs.
* **Concurrency cancel:** PR runs use `cancel-in-progress` per workflow and ref; cancelled runs belong to superseded heads and are not counted; a same-head cancellation refuses (blocks). `main` push runs never cancel each other (`cancel-in-progress` false on push), consistent with CLAUDE.md. No "cancelled counted as non-failing" path exists in verify-head.
* **Path filters / conditional policy:** manifest paths equal the workflow filters; a path-filtered workflow that does not run is simply not required (not pending). Gaps: F-3 (renames), F-4 (e2e-fullstack outside the manifest). The picomatch workflow is required for `src/frontend/**`, `src/desktop/**`, `assets/branding/**` and the verification files, and ran on every audited frontend PR.
* **Self-hosted twins and Linux verification:** always skipped in hosted mode; their skipped check runs share names with required checks. verify-head ignores them unless no real run exists (then refuses); the ruleset, by GitHub semantics, may count them as passing (F-2).
* **`docs/CI-BASELINE.md` against reality:** section 9 row 8 and section 11 say rulesets, branch protection, required-status settings and the up-to-date rule "cannot be read"; they can be read with the current login: one active ruleset, five required contexts without app pinning, strict off, 0 required approvals, no classic protection (section 5 above). Section 10 (c) is therefore answerable: the up-to-date rule is not enforced server-side. Line 68 ("A skipped job never satisfies a requirement in `verify-head.js`") is accurate for the tool but not for the ruleset. The other claims checked (cancel-in-progress on every PR workflow, `main` never cancelled, twins always skipped, Backend on every `main` push, e2e-fullstack not required) match the workflow files and the observed runs.

## 8. Fixture script used (reproductions T0-T5, C1-C8)

Run from a scratch directory containing main's `verify-head.js` and `required-checks.json`:

```js
const { evaluate, GITHUB_ACTIONS_APP_ID: A } = require("./verify-head.js");
const manifest = require("./required-checks.json");
const H = "e9ae1e92f0648c5163c687999ebccac1c954e462", repo = "salem2020s/hasm";
const wf = { "backend-build-test": "backend", "postgres-integration": "backend", "frontend-build-test": "frontend", "e2e-smoke": "frontend", "desktop-build": "desktop",
  "picomatch-policy-validation": "picomatch-validation", "picomatch-artifact-inspection": "picomatch-validation", "e2e-fullstack": "e2e-fullstack" };
const run = (name, status = "completed", conclusion = "success", sha = H) => ({ name, status, conclusion, headSha: sha, appId: A, workflowPath: `.github/workflows/${wf[name] || "verification"}.yml`, runRepo: repo, runHeadSha: sha, runEvent: "pull_request", jobOk: true });
const ver = ["docs-traceability", "ci-guard", "secret-scan", "dependency-scan", "guard-selftest"].map(n => run(n));
const fe = ["frontend-build-test", "e2e-smoke", "desktop-build", "picomatch-policy-validation", "picomatch-artifact-inspection"].map(n => run(n));
const feFiles = ["src/frontend/apps/web/src/pages/CashVouchers.tsx", "docs/DECISIONS.md"];
// T1: [...ver, ...fe, run("e2e-fullstack", "completed", "failure")]                 -> GREEN
// T3: files ["docs/X.cs"], [...ver, run("backend-build-test","completed","failure"), run("postgres-integration","completed","failure")] -> GREEN
// T4: expectSha "e" -> GREEN;  T5: expectSha null -> GREEN
// C1: docs-traceability run("docs-traceability","in_progress","success") + skipped twin -> REFUSED (still in_progress)
const p = evaluate({ repo, headSha: H, expectSha: H, files: feFiles, checkRuns: [...ver, ...fe, run("e2e-fullstack", "completed", "failure")], manifest });
console.log(p.length ? "REFUSED " + p.join(" | ") : "GREEN");
```

## 9. Summary

* **Findings:** Critical 0; High 2 (F-1 PR 452 gate evidence, F-2 server-side enforcement); Medium 4 (F-3 renames, F-4 e2e-fullstack, F-5 up-to-date not automated, F-6 label approval); Low 3 (F-7, F-8, F-9).
* **verify-head itself:** no false green for the checks it covers (pending, missing, cancelled, skipped-only, other SHA, other workflow, same-head second run are all refused); gaps are coverage (renames, e2e-fullstack, base containment, SHA prefix) and that running it is not enforced.
* **No change was made** to `tools/verify/**`, workflows, `.github/required-checks.json` or the ruleset; every correction above that touches them needs one explicit owner instruction and its own independently reviewed PR.
* **NOT VERIFIED:** what the API reported for job 144590206443 at 20:56:45 on 2026-12-03 (only today's state is readable); whether GitHub's `paths` filter evaluates the old name of a renamed file; how GitHub's ruleset arbitrates between a skipped twin and an in-progress run of the same required name (documented GitHub behaviour counts skipped as passing; not reproduced here, read-only audit).
