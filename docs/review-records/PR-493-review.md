# Independent review record

* **Pull request:** #493 (`fix/ci-guard-base-copy` to `main`): corrective for the post-merge `ci-guard` MODULE_NOT_FOUND defect of PR 480
* **Head SHA reviewed (full 40 characters):** 656278c43288dfe47e26388d2697f19d6361c88f (delta confirmation at the end; the initial review was of 87318439809fded1114dae55392e8f0a3e961fe7)
* **Reviewer context:** separate subagent (Claude Opus 5.5, Anthropic model family), not the author of PR 493. It IS the reviewer that approved PR 480, so this record also states that reviewer's own miss (section "Why it was not seen"). Prompt from the coordinator, summarized: urgent review of PR 493; reproduce the defect from merged `main` by running exactly what the workflow step does; explain why the PR 480 review and CI missed it and which habit would have caught it; audit every place a `tools/verify` file is copied or run from another location; review both workflow fixes (quoting, exit codes, BASE_REF injection, ci-guard cwd/root assumptions), the new test and D-414; confirm the fix PR is judged correctly and that merging it creates no deadlock with the live ruleset; full suite and mutation check of the new test.
* **Scope read:** `git diff origin/main...87318439` in full (`verification.yml`, `verification-selfhosted.yml`, `docs/DECISIONS.md` D-414, new `tools/verify/tests/ci-guard-base-copy.test.js`); head contains `main` ba512f89 (merge of PR 480). Also read: `ci-guard.js` entry point and requires, every `run:` line of every workflow that runs a `tools/verify` file, the live ruleset, the PR's check runs and the logs of job 145114710106 (validation PR 490) and of this PR's `ci-guard` and `merge-gate` jobs.

## Checks run (all executed by this reviewer)

| Command | Result |
|---|---|
| Old step of `main`'s `verification.yml` replayed in a checkout of the PR head (`git show origin/main:tools/verify/ci-guard.js > $RUNNER_TEMP/ci-guard.js; node $RUNNER_TEMP/ci-guard.js --base origin/main`) | `Error: Cannot find module './workflow-triggers.js'`, `MODULE_NOT_FOUND`, exit 1: reproduced; identical to the log of job 145114710106 |
| New step replayed (`git archive origin/main tools/verify \| tar -x -C $RUNNER_TEMP/base-verify; node $RUNNER_TEMP/base-verify/tools/verify/ci-guard.js --base origin/main`) | runs; without the label: exit 1, "protected verification files changed without the owner approval flag" (3 files); with `CI_CHANGE_APPROVED=1`: exit 0 |
| New step with a non-existent ref under `bash -e` (GitHub's default shell, no pipefail) | `tar: This does not look like a tar archive`, step fails (fail closed) |
| PR 493 check runs (head 87318439) | `ci-guard` failure with exactly the missing-label finding (the fixed step ran, no MODULE_NOT_FOUND); `merge-gate` failure (terminal because `ci-guard` failed); docs-traceability, secret-scan, dependency-scan, guard-selftest green; both picomatch jobs running |
| Live ruleset 27403223 | five contexts, `integration_id` null, strict false (the prepared ruleset is NOT applied yet) |
| `node --test tools/verify/tests/*.test.js` | 190 tests, 189 pass, 0 fail, 1 skipped (+2 new, none removed) |
| Mutations of the workflows against the new test and `ci-migration.test.js` (6) | KILLED: Linux step back to the single-file `git show` copy; Windows step back to the `cmd /c git show` copy. SURVIVED: Linux archive of `tools/verify/ci-guard.js` only (re-creates the exact defect); Linux step runs the HEAD copy `node tools/verify/ci-guard.js` instead of the extracted base copy; the same on Windows; Windows archive exit-code check removed |

## Why the defect was not seen (PR 480 review and CI)

* The PR's own CI ran the guard of the OLD `main` (base copy, single file, no sibling require), so it could not fail; the new requirement only applies once the new guard IS the base, i.e. after the merge.
* This reviewer ran the head guard in place (`node tools/verify/ci-guard.js`, siblings present) and `main`'s old guard from a copied location (`git show origin/main:... > ../bg.js`). It never ran the HEAD guard from a copied location, which is exactly what the workflow does with it after the merge. So the review did not see it; it could have.
* Habit that catches it: for every gate component that a workflow runs from a copied or extracted location, simulate the post-merge state (treat the head as the base) and run the component from exactly that location with the exact step text. Recorded here; D-414 states the same lesson.

## Audit: tools/verify run from other locations

Only `ci-guard.js` (the BASE copy in the two verification workflows) is run outside the checkout. Every other `tools/verify` script (`check-docs`, `scan-secrets`, `dependency-audit-policy`, `check-qa`, `pg-shard`, `pg-trx-check`, `record-reuse`, picomatch validators, the test suite in `guard-selftest`) runs in place from a full checkout. `merge-gate` runs `verify-head.js` from a full checkout of the base branch, so its sibling `workflow-triggers.js` and the manifest next to the script are present (fine). `pg-shard.js` and `pg-trx-check.js` require `./ci-guard.js` and run in place (fine). `ci-guard.js` takes its root from the current directory (`--root` default `.`), reads the head files from it and the base files through `git show <base>:...`, so running it from `$RUNNER_TEMP/base-verify` with the checkout as cwd is correct (it reads the golden template from the head root, unchanged pre-existing behaviour; the template is a protected file).

## Fix review

* Linux: `mkdir -p`, `git archive "${BASE_REF}" tools/verify | tar -x -C ...`, `node .../tools/verify/ci-guard.js --base "${BASE_REF}"`: correctly quoted; `BASE_REF` is `origin/${{ github.base_ref }}` set through `env:` (no expression in the script) and `base_ref` is `main` only (`branches: [main]` filter); exit status: a failed archive makes `tar` fail on empty or truncated input and `bash -e` stops; the guard's own exit code is the step result.
* Windows (Windows PowerShell 5.1, `$ErrorActionPreference = 'Continue'`): `git archive --format=zip -o $zip $env:BASE_REF tools/verify` with an explicit `$LASTEXITCODE` check; `Expand-Archive -Force` failure is not checked, but a missing or partial tree makes `node` fail (missing file or module), and the final `exit $LASTEXITCODE` propagates it: fail closed. `RUNNER_TEMP` is per job.
* Judging the fix PR: under `pull_request` the job definition comes from the merge ref, so this PR's `ci-guard` already runs the fixed step against `main`'s (new) guard; observed: red only for the missing owner label. With the label, `ci-guard` re-runs (labeled trigger) and should be green. `merge-gate` is not a required check under the live ruleset; it also re-runs on `labeled`. No deadlock: the live ruleset requires `ci-guard` by name only, and the fixed step makes it satisfiable. After the merge, other PRs that do not modify `verification.yml` get `main`'s fixed step through their merge ref; a PR that modified `verification.yml` on an older base must merge `main` (as usual).

## Findings

* Initial findings: Critical 0, High 0, Medium 1, Low 4.
* **M-1 (Medium): the regression test does not pin the fix.** `ci-guard-base-copy.test.js` checks only that some `git archive ... tools/verify` text exists and that `git show ... ci-guard.js >` is absent. It does not detect (mutations survived): archiving only `tools/verify/ci-guard.js` (the same defect again), running the HEAD copy `node tools/verify/ci-guard.js` instead of the extracted base copy (the head would then judge itself, a silent weakening of the protected-file rule), or dropping the Windows archive exit check. Fix: assert the exact lines in both files (`git archive "${BASE_REF}" tools/verify | tar -x -C "$RUNNER_TEMP/base-verify"` followed by `node "$RUNNER_TEMP/base-verify/tools/verify/ci-guard.js" --base "${BASE_REF}"`; the PowerShell equivalents with `node (Join-Path $dir 'tools/verify/ci-guard.js')` and the `$LASTEXITCODE` check), or better, extract the Linux `run:` block from `verification.yml` and execute it with `bash -e` in a temporary git repository whose base ref holds the current `tools/verify` (that runs the component from exactly the copied location).
* **L-1 (Low):** the second test asserts that a lone copy FAILS with MODULE_NOT_FOUND; a future refactor that removes the sibling dependency would break it for no reason. Assert only the positive case, or make the negative case conditional on `ci-guard.js` requiring a sibling.
* **L-2 (Low):** the positive test copies the HEAD `tools/verify` files instead of reproducing `git archive <base> tools/verify`; it misses files `git archive` would treat differently (export-ignore attributes, subdirectories such as `golden/`, which the copy loop skips).
* **L-3 (Low):** D-414 says the review and CI "could not see it"; for the review it should say "did not" (it could have, by running the head guard from a copied location). D-414 lists `docs/CI-GATE-HARDENING.md` under files although this PR does not change it.
* **L-4 (Low):** Windows: check `Expand-Archive` success explicitly (`if (-not $?) { exit 1 }`) for a clearer failure message; behaviour is already fail-closed.

* Initial review (87318439), High findings open: none
* Initial review, not verified: the Windows (self-hosted) step was not executed (no Windows runner here; reviewed by reading, PowerShell 5.1 semantics); the PR's `ci-guard` with the owner label applied (not applied by this reviewer); the outcome of the still-running picomatch jobs on 87318439.
* Initial verdict (87318439): request changes

## Delta confirmation (head 656278c43288dfe47e26388d2697f19d6361c88f)

* **Reviewer context:** the same separate Opus-family subagent (Claude Opus 5.5), not the author. Prompt from the coordinator, summarized: delta-confirm the fixes for M-1 and L-1..L-4 at 656278c4 (contains this record's commit 627563b4 and `main` ba512f89); rerun the suite and the reviewer's own mutations, including removal of the Windows exit-code check.
* **Scope read:** `git diff 627563b4..656278c4` (`verification-selfhosted.yml` +1 line `if (-not $?) { exit 1 }` after `Expand-Archive`; `ci-guard-base-copy.test.js` rewritten; D-414 text) and the full PR diff against `origin/main` again.
* **Checks run:** `node --test tools/verify/tests/*.test.js` 190 tests, 189 pass, 0 fail, 1 skipped. Mutations against `ci-guard-base-copy.test.js` + `ci-migration.test.js` (9): KILLED Linux single-file `git show` copy, Windows `cmd /c git show` copy, archive of `tools/verify/ci-guard.js` only, Linux step running the HEAD copy, Windows step running the HEAD copy, Windows archive exit check removed, Windows `Expand-Archive` check removed, Linux archive of `HEAD` instead of `${BASE_REF}`; SURVIVED: `|| true` appended to the Linux guard call (see L-5). Linux step replayed in this checkout: runs the extracted base guard, exit 1 for the missing label (3 protected files). `check-docs`, `check-qa`, `scan-secrets` pass. CI on 656278c4 at review time: docs-traceability, secret-scan, dependency-scan, guard-selftest green; `ci-guard` red (owner label missing, expected); `merge-gate` red (terminal because `ci-guard` failed, expected); both picomatch jobs running.

| Finding | Status at 656278c4 |
|---|---|
| M-1 | FIXED: the test extracts the exact `run:` block of the Linux step and executes it with `bash -e` in a temporary repository whose base holds `tools/verify` and whose head carries a marked guard (the step must run the BASE copy and the siblings must be extracted); the Windows lines are pinned (archive of the whole directory, both exit checks, extracted-copy call, no head-copy call in the base branch) |
| L-1, L-2 | FIXED (lone-copy assertion removed; the temporary repository uses `git archive` through the real step, including subdirectories) |
| L-3 | FIXED (D-414: "did not see it", PR 493) |
| L-4 | FIXED (`if (-not $?) { exit 1 }`) |

* **Findings:** Critical 0, High 0, Medium 0, Low 2 new: L-5 (Low): the executable test runs only with the owner label (expects exit 0), so a step that swallows the guard's result (`|| true`) passes it; add a second run without `CI_CHANGE_APPROVED` that must exit non-zero for the protected-file change. L-6 (Low, NOT VERIFIED): the test spawns `bash` and uses `tar`; in self-hosted mode `guard-selftest` runs on the Windows runner, where `bash` may not be on PATH (Git for Windows usually provides it); verify before switching `HASM_RUNNER_MODE`.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** the Windows step was not executed (no Windows runner); the PR's `ci-guard` after the owner applies `ci-change-approved`; the running picomatch jobs on 656278c4.
* **Verdict:** approve
