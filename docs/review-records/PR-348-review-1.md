# Independent review record

* **Pull request:** #348 (fix/verify-tests-tmp-leaks: narrow temp-directory leak fixes in guards.test.js, pg-shard.test.js, ci-migration.test.js)
* **Head SHA reviewed (full 40 characters):** de6bc1759f2a5ecf1256c63b08474226bebb3736
* **Reviewer context:** separate agent (independent CI/test-integrity reviewer subagent, Claude Opus family, model claude-opus-5-5), own detached worktree, not the author's context. Prompt: "Independent reviewer (CI/test integrity) for PR 348 ... review the FULL diff origin/main...origin/fix/verify-tests-tmp-leaks; verify assertions unchanged, cleanup on throw and scope of rmSync, zero leftovers with fresh TMPDIR plus mutation, up-to-date with main, ci-guard with CI_CHANGE_APPROVED=1, D-id claims, hosted check-runs".
* **Scope read:** full diff `git diff origin/main...origin/fix/verify-tests-tmp-leaks` (3 files, +38/-11: tools/verify/tests/ci-migration.test.js, guards.test.js, pg-shard.test.js); context in tools/verify/tests/bypass.test.js (PR 324 pattern), .github/required-checks.json, docs/DECISIONS.md D-273/D-313/D-315.
* **Checks run (commands and results):**
  - Diff inspection: only `fs.mkdtempSync(path.join(os.tmpdir(), X))` replaced by `mkTmp(X)` (same prefixes) plus a per-file `madeDirs`/`mkTmp`/`test.after` block; no test name, body logic, assertion, `skip` or condition changed. The after hook collects rmSync errors and rethrows (cleanup failure is visible, not swallowed). rmSync targets only paths returned by mkdtempSync under os.tmpdir(); no repo path, no untrusted input.
  - `TMPDIR=<fresh empty dir> node --test tools/verify/tests/*.js` at head: 62 tests, 61 pass, 0 fail, 1 skipped (pre-existing child-only probe in bypass.test.js); leftover directories: 0.
  - Mutation: the three `test.after` hooks disabled, the three files run with a fresh TMPDIR: 50 pass, 147 directories left (hasm-sg 106, hasm-shard 15, hasm-guard 13, ...). Fix is real. Mutation reverted (clean tree).
  - Local trial merge of origin/main (cd91ccf3) into head: auto-merged without conflict (pg-shard.test.js, ci-migration.test.js); full suite on the merge: 89 tests, 88 pass, 0 fail, 1 skipped, 0 directories left.
  - `CI_CHANGE_APPROVED=1 node tools/verify/ci-guard.js --base <merge-base f549ebd3>` at head: clean. Same against origin/main on the trial merge: clean. Against origin/main at the unmerged head: fails (registry 2159 -> 2155, ExecutionAccountPreLockTests / ExecutionInvariantPropertyExtendedTests "removed"), solely because the branch lacks PRs #345/#346. Without the flag the guard additionally flags the 3 protected files, as expected.
  - `bash scripts/session/disk-guard.sh clean`: ran, 60% used.
  - Hosted check-runs for the head (REST): ci-guard FAILURE (same stale-base registry message), picomatch-artifact-inspection FAILURE (Tauri NSIS download "hash mismatch of downloaded file", external/infrastructure, required for tools/verify/**), picomatch-policy-validation, dependency-scan, docs-traceability, guard-selftest, secret-scan SUCCESS. PR mergeable=true, mergeable_state=blocked; label ci-change-approved present.
* **Findings:** four Low findings, no Critical/High/Medium:
  - Low (process, not a code defect): branch is not up to date with main (missing #345 and #346); hosted ci-guard is red for that reason only. Resolution: lead merges origin/main into the branch (verified conflict-free and guard-clean locally) and repeats exact-head gates.
  - Low (infrastructure): required picomatch-artifact-inspection failed on an external NSIS download hash mismatch; must be green on the new head (rerun) before merge.
  - Low: the mkTmp/after helper is duplicated in 3 files (plus bypass.test.js and main's record-reuse tests, and pg-shard's B2 `tmpDirB2` after the merge); a shared helper could follow later. Accepted.
  - Low: PR body cites D-273/D-315; the owner authorization text itself is in D-313 (D-315 restates it accurately). Accepted.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** hosted CI on the post-merge head (not yet pushed); full GraphQL PR view unavailable (REST used).
* **Verdict:** approve

* **Resolution (lead):** Low 1 fixed by merging main (#345, #346) into the branch; Low 2 (picomatch-artifact-inspection download hash mismatch) needs a green rerun on the new head; Lows 3-4 accepted. No Critical/High/Medium open.
