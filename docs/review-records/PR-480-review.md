# Independent review record

* **Pull request:** #480 (CI gate hardening, Draft, `feature/ci-gate-hardening` to `main`)
* **Head SHA reviewed (full 40 characters):** 68ba7fd3b0c5681edecc8f3cbe3de1db1c9b6b56
* **Reviewer context:** separate subagent (Claude Opus 5.5, Anthropic model family), not the author of the PR and not its context; read-only toward GitHub settings (git plus `gh api` REST GETs only; no merge, label or ruleset change). Prompt from the lead, summarized: act as the independent, adversarial reviewer of PR 480; read CLAUDE.md, the audit record, `docs/CI-GATE-HARDENING.md` and the template, then the FULL diff against `origin/main`; verify F-1..F-9 and T1-T5 against the new tool, try new bypasses (names, twins, conclusions, SHA/app binding, re-runs, pagination, renames, SHA format, manifest source, base containment, PR state, timeouts), analyse the `merge-gate.yml` trust model (pull_request vs pull_request_target, which workflow version runs), the prepared ruleset and rollback file against the live ruleset, CI cost, test counts and mutations; record severities and a verdict.
* **Scope read:** `git diff origin/main...68ba7fd3` in full (20 files: `tools/verify/verify-head.js`, `ci-guard.js`, `check-docs.js`, all changed and new tests, `.github/workflows/merge-gate.yml`, `e2e-fullstack.yml`, `.github/required-checks.json`, `.github/rulesets-proposed/*.json`, `docs/CI-GATE-HARDENING.md`, `CI-BASELINE.md`, `DECISIONS.md`, `E2E-FULLSTACK.md`, `INTEGRATION-STATUS.md`, `SESSION-ROTATION.md`, the audit record); `verification.yml` (unchanged) for the ci-guard trust path. The branch contains `origin/main` (631ddc60) at review time.

## Checks run (all executed by this reviewer, fresh worktree of the head, Node 22.23.5)

| Command | Result |
|---|---|
| `node --test tools/verify/tests/*.test.js` on the head | 173 tests, 172 pass, 0 fail, 1 skipped (35 in `verify-head.test.js`, 8 in `merge-gate-guard.test.js`) |
| same on `origin/main` worktree | 130 tests, 129 pass, 1 skipped: +43, nothing removed |
| Diff of every changed existing test | only `head.evaluate` -> `evalH` (adds `expectSha = headSha`, `base.behindBy = 0`, caller values override), the file-name regex `[a-z-]` -> `[a-z0-9-]`, and a `merge-gate.yml` carve-out in `ci-migration.test.js` that adds assertions; no assertion removed or weakened |
| Mutation run of `verify-head.js` (19 mutants, tests of `verify-head`, `bypass`, `guards`) | 18 killed: no base-tip check, no app-id check, accept `in_progress`, prefix `--expect-sha`, drop `previous_filename`, no declared-count check, no 3000 cap, ignore truncated listing, trusted checkout accepts the head / any compare, oldest run authoritative, terminal problems wait, no closed-PR check, gate listed in manifest accepted, unknown base accepted, `--strict-attempts` ignored, read errors never fail, superseded failure silently ignored, skipped counts, unproven run ignored. 1 survivor (no 40-hex test on `--expect-sha` in `evaluate`) is equivalent: the head must already be 40 hex and equality is exact |
| Fixture probes of `evaluateDetailed` (own script) | T1-T5 refused; in_progress+success pending; newest cancelled over older success refused (terminal); copied-file `previous_filename` counted; missing `changedFiles` refused; uppercase SHA refused; superseded failure + newer success GREEN with warning (by design, F-8); a `workflow_dispatch` run of a required name next to a success: refused as WAITABLE (see M-2) |
| Live new tool (PR checkout, documented exception) `--pr 480 --expect-sha 68ba7fd3...` | exit 1, only `ci-guard: conclusion failure` (missing owner label) |
| same with `--require-trusted-checkout` | exit 1, "runs from the pull-request head" (correct) |
| `--pr 474 --expect-sha e9ae1e92...` | exit 1: PR closed, head behind `main` tip |
| `--expect-sha 68ba7fd` | exit 2 usage error |
| `check-docs.js`, `check-qa.js`, `scan-secrets.js` | pass, pass, pass (2574 files, 2 allowances) |
| `ci-guard.js --base origin/main` (head copy) without / with `CI_CHANGE_APPROVED=1` | 1 (12 protected files listed, including `merge-gate.yml` and both ruleset files) / 0 |
| `origin/main` copy of `ci-guard.js` with the label | 0 |
| ci-guard probes: extra workflow with job `fake` + `name: merge-gate`; 4-space job indent; quoted job key | ci-guard: PASSES / refuses / refuses; `ci-migration.test.js` refuses the first (job-level name) |
| `gh api repos/salem2020s/hasm/rulesets/27403223` vs `protect-main.rollback-2026-12-04.json` | name, target, enforcement, conditions, bypass_actors, rules all equal (rollback file is the live ruleset); the proposal differs only in `required_status_checks` (6 contexts pinned to 15368, strict true) |
| PR 480 check runs on the head | red: `ci-guard` (protected files, no `ci-change-approved`: expected), `merge-gate` (main's old tool: expected); green: docs-traceability, secret-scan, dependency-scan, guard-selftest, both picomatch, e2e-fullstack (7 min 26 s); nothing else red |

## Findings

* **Findings:** Critical 0, High 1 (H-1), Medium 3 (M-1 to M-3), Low 3 (L-1 to L-3); details below (severity scale Critical, High, Medium, Low).

### H-1 (High): the server-side guarantee is overstated; a writer can produce a green `merge-gate` (and green always-on checks) without the owner label

`docs/CI-GATE-HARDENING.md` sections 2, 3 (F-2 "FIXED once the owner applies the ruleset") and the `merge-gate.yml` header say a pull request "cannot weaken the logic that judges it" and that the only residual is a PR carrying `ci-change-approved` (F-6). That is not accurate. With `pull_request`, the workflow DEFINITION of every job comes from the PR merge ref, and the ruleset pins only the app (15368), not the workflow file or the branch the run was for. Proofs of concept (by analysis of GitHub semantics and the files; not executed against GitHub, which would need a malicious PR):

1. **YAML edit, no label.** A PR edits `verification.yml` so the `ci-guard` step is `run: "true"` (the base copy of `ci-guard.js` then never runs; the "base copy judges" protection lives in a step the PR controls), does the same to `guard-selftest`, and replaces the `merge-gate` step with `run: "true"`. All six required contexts are Actions-app successes on the head; the label is never needed. (Today's ruleset has the same hole for the five contexts; the PR does not create it, but claims to close it.)
2. **Attacker-controlled base, nothing protected in the final diff.** Push branch `x` = `main` plus a `verify-head.js` that always exits 0. Open PR head H (= `main` + payload) into `x`: `merge-gate` checks out `base.ref = x`, `--require-trusted-checkout` is satisfied (the checkout IS the tip of the PR's base), and `ci-guard` judges against `x`. Retarget the PR to `main`: `edited` is not a trigger of `merge-gate.yml` or `verification.yml`, nothing re-runs, the green check runs stay on H, H contains `main` (strict satisfied), the diff against `main` shows no protected file. A second open PR with the same head H against `x` works the same way without any retarget (check runs belong to the SHA, not to the PR).

Required for this PR (doc fix, cheap): state precisely that `merge-gate` plus the ruleset protects against ACCIDENTAL or premature merges (the F-1/F-2 failure mode actually observed), not against deliberate circumvention by any account with write access; record PoC 1 and 2 as residual risks next to F-6; add `edited` to the `merge-gate.yml` trigger types (closes the retarget variant only). Owner question (structural, not this PR): a trustworthy gate needs an identity the PR cannot drive, e.g. a dedicated GitHub App whose key is an environment secret restricted to `main`, used by a `pull_request_target` (base-defined) job to create the `merge-gate` check run on the head, with the ruleset context pinned to that App's integration id; or the ruleset "required workflows" rule if the plan offers it for this repository (NOT VERIFIED). Restricting branch creation alone would not suffice (PoC 1 needs no extra branch).

### M-1 (Medium): stale green after the gate finished

`merge-gate` runs only on PR events. If, after it went green, a required workflow is re-run on the same head (manually, or a single failed-then-rerun job) and fails or is still running, `merge-gate` stays `success` and GitHub allows the merge. The docs mention only the opposite direction (a re-run of a failed job needs a gate re-run). Mitigation: document it; keep the SESSION-ROTATION rule that verify-head is run from `main` immediately before every merge with `--match-head-commit`; optionally treat any non-PR-event re-run as requiring a new gate run.

### M-2 (Medium): the F-3 remedy "or dispatch the workflow" is wrong and a dispatched run poisons the head

A `workflow_dispatch` run has event `workflow_dispatch`, which `proven()` rejects, and an unproven Actions run of a required name on the head is a WAITABLE problem. Fixture: e2e-fullstack success plus a dispatched e2e-fullstack run on the same head -> `REFUSED [wait] ... could not be proven`. `e2e-fullstack.yml` has `workflow_dispatch`, so dispatching it on a PR branch blocks every gate run of that head for the full 2700 s and then fails, permanently until a new commit. Fail-closed (no false green) but the documented remedy (`CI-GATE-HARDENING.md` section 3, F-3 row) must be corrected (push a commit that touches a file under the old area), and an unproven run whose event is definitively not `pull_request`/`push` should be terminal with a clear message rather than a 45-minute wait.

### M-3 (Medium): unrelated policy change in the diff conflicts with CLAUDE.md

Commit 38e36242 adds `docs/SESSION-ROTATION.md` section 13 citing `OWNER-2026-12-04-UTILIZATION-GATES` with "a temporary cap of 4 agents in total including the lead". CLAUDE.md says "At most 3 agents run concurrently INCLUDING the lead, always". The decision id is not recorded in the owner-decision register of `docs/INTEGRATION-STATUS.md`. This reviewer cannot verify the owner instruction. Either record it in the register (with the conflict noted for a CLAUDE.md update by the owner) or move it out of this PR.

### L-1 (Low): ci-guard's "only merge-gate.yml defines merge-gate" checks job ids only

A new workflow with job `fake` and `name: merge-gate` passes ci-guard (probe executed); it is refused only by `ci-migration.test.js` (no job-level `name:` anywhere). Defence in depth holds through `guard-selftest`, but the new rule should also scan job-level names, as `requiredNameFindings` does.

### L-2 (Low): cost and documentation consistency

`e2e-fullstack` (about 7.5 min, measured 7 min 26 s on this head, 6 min 50 s to 7 min 54 s in the audit) becomes the slowest required check of frontend PRs (previously e2e-smoke about 5 min): about +2 to 3 min to merge-readiness; on `main` it adds about 7.5 runner minutes per merge in parallel with Backend (16 to 22 min wall on the last five pushes), so no wall-time increase. `docs/E2E-FULLSTACK.md` still says "about 3 minutes". The gate holds one hosted runner per PR event for up to 45 min (labeled/unlabeled also trigger it); public repository so no minute cost, but it counts against the concurrent-job limit. No redundant full run is added; PostgreSQL sharding, `record-reuse.js` and the backend workflows are untouched.

### L-3 (Low): superseded failures pass with a log warning only

By design (F-8) the gate does not use `--strict-attempts`; a flaky failure re-run to green is visible only in the gate log. The review-record justification required by the docs is discipline. Accepted, documented.

### Verified as claimed

* F-1: any non-`completed` status (including `in_progress` with conclusion `success`) is pending, never green; timeout fails closed (2700 s < 55 min backstop; ci-guard pins `timeout-minutes*60 >= wait+300` and <= 60; `--wait` capped at 7200; 3 read errors fail).
* F-3, F-5, F-7, F-8, F-9: fixed in the tool and killed by tests under mutation; manifest is read next to the script, path and sha256 printed; declared `changed_files` must be fully listed, 3000 is a hard error; listing shorter than `total_count` waits then fails.
* F-4: e2e-fullstack in the manifest, paths equal to the workflow filter (check-docs enforces), push to `main` added, push runs not cancelled.
* F-6: documented as NOT resolved in `CI-GATE-HARDENING.md` section 7 and section 9 Q2; no overclaim of owner-only approval or review enforcement found. (H-1 is a separate, broader overclaim about the gate itself.)
* `merge-gate.yml`: `pull_request` only, no secrets, read-only token, base-branch checkout with `persist-credentials: false`, no PR code executed in the job as defined, PR number and head SHA via env (no `${{ }}` in the script; `base.ref` only in a `with:` input), no `if`/path filter, no twin, not in the manifest, ignores its own name: no self-wait or deadlock. The rationale for not using `pull_request_target` (check runs attach to the base commit) is correctly marked NOT VERIFIED.
* Bootstrap (section 8): this PR does not depend on its own gate; the old-tool red `merge-gate` is not required by the current ruleset; the rollback file equals the live ruleset; the proposal changes only the required status checks. Sequence is safe provided the merge freeze is held until step 5.
* Self-hosted mode caveat (e2e-fullstack has no twin, so the gate refuses) is documented and is fail-closed.

* **Blocker or High findings open:** H-1 (overstated guarantee of `merge-gate`/ruleset against deliberate circumvention without the label; doc correction and `edited` trigger needed in this PR, structural identity fix is an owner question).
* **NOT VERIFIED:** commit 9e0bf7d458e74d1a7bbe2711e46da78c381f46a0 (push-run concurrency, `--main-push`, 18 files including `verify-head.js`, `ci-guard.js`, every workflow and the golden template), pushed to the branch while this review ran, is NOT covered by this record and needs its own review (this record is bound to 68ba7fd3 only); PoC 1 and 2 were not executed against GitHub (would require a malicious PR and a retarget on the live repository); which `merge-gate` check run GitHub's ruleset uses when several exist on one SHA (cancelled older, success from another PR); whether the `PUT` of the prepared ruleset is accepted as written; availability of the ruleset "required workflows" rule for this repository; GitHub's `paths` behaviour for renamed files; the `pull_request_target` check-attachment claim.
* **Verdict:** request changes
