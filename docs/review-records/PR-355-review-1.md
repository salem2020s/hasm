# Independent review record

* **Pull request:** #355
* **Head SHA reviewed (full 40 characters):** 37baaa3f75b68a248aef8ad68ae30064aa77f8e8
* **Reviewer context:** separate agent (independent critical reviewer, CI integrity), own detached worktrees, not the author's context; model family Claude Opus (claude-opus-5-5). Prompt: full-diff CI-integrity review of A1 hardening part 2 against the docs/CI-BASELINE.md 12.6 checklist; read-only, never push.
* **Scope read:** full diff `git diff origin/main...origin/feature/ci-a1-hardening-2` (main 53796ae6): .github/workflows/backend.yml, tools/verify/ci-guard.js, tools/verify/golden/backend-pg-jobs.tpl, tools/verify/tests/record-reuse-guard.test.js; plus reuseRules/goldenFindings of ci-guard.js, record-reuse.js (token and git fetch use), the guarded jobs of backend.yml, CI-BASELINE 12.6.
* **Checks run (commands and results):**
  - `pgJobsTemplate(backend.yml) === golden`: true (byte-for-byte). Old vs new golden diff: only the token moved from the two job envs into the reuse step env (3 lines removed, 4 added).
  - main's (hardened) guard `ci-guard.js --base origin/main --root <head>`: CI_CHANGE_APPROVED=1 exit 0; without it exit 1 (protected files ci-guard.js, golden, test).
  - PR guard with approval: exit 0. PR guard with main's backend.yml in the head tree: rejected (token rule x2, golden x2, job-env allowlist x2).
  - own mutations on the real workflow: key renamed GH_TOKEN, flow-style `env: {...}`, `secrets.GITHUB_TOKEN`, `${{ github.token }}` in another step env (download-artifact): all rejected (golden and/or token rule).
  - `node --test tools/verify/tests/*.test.js`: 117 tests, 116 pass, 0 fail, 1 skipped (the intentional tmp-probe). `bash scripts/session/disk-guard.sh clean` run.
  - `node tools/verify/verify-head.js --pr 355 --expect-sha 37baaa3f...` from a main worktree: FAILED at review time (backend-build-test, pg-shard and picomatch-artifact-inspection in progress; several always-on jobs show a cancelled attempt next to a successful one; postgres-integration not yet run).
* **Functional analysis:** the reuse step (record-reuse.js) reads GITHUB_TOKEN from its own env for the REST API (actions: read); its `git fetch origin SHA` uses the credentials persisted by actions/checkout, not the env token, so it still works. No other step in pg-shard or postgres-integration references github.token or secrets.*; upload-artifact/download-artifact@v4 use ACTIONS_RUNTIME_TOKEN and no github-token input is set (same-run download); setup-dotnet@v4 has no token input. Residual exposure: actions/checkout@v4 (persist-credentials default true) stores the job token as an http extraheader in .git/config, so later PR-controlled steps (dotnet build/test) can still read it; scope is limited to contents: read + actions: read (guard enforces exactly these). Disabling persistence would break the reuse step's git fetch on the private repo, so this is accepted as residual.
* **Findings:** three Lows, no Critical/High/Medium:
  - Low 1, tools/verify/ci-guard.js:219: the comment says the token is not passed "to the checkout, the tests or any other step"; the env is narrowed, but the checkout-persisted token in .git/config remains readable by later steps. Reword or document in CI-BASELINE 12.6. Follow-up.
  - Low 2, tools/verify/tests/record-reuse-guard.test.js:143: `assert.ok(find(...).length || true)` is vacuous (always passes). Remove or assert a real expectation. Follow-up.
  - Low 3 (coverage note), tests: the "token twice" case (job env plus reuse-step env) is covered only indirectly by the job-env allowlist and golden tests; consider an explicit case. Follow-up.
* **Blocker or High findings open:** none (no Critical, High or Medium).
* **NOT VERIFIED:** hosted CI on 37baaa3f was still running at review time (Backend pg-shard 1-4, backend-build-test, postgres-integration, picomatch-artifact-inspection); verify-head was not green. GitHub's own YAML parser behaviour for the step-level env was not tested beyond the hosted run in progress.
* **Verdict:** approve

Note: only Lows remain; merging still requires a green exact-head verify-head on this SHA.

## Resolution (author, after the review; the verdict above stays the reviewer's)

* Low 1 (guard comment said the token is not passed to the checkout, but `actions/checkout` stores a token in `.git/config`): the comment is corrected and the residual exposure is recorded as an accepted limit in D-315 and docs/CI-BASELINE.md 12.6 (contents: read and actions: read only; it must stay because the reuse step fetches commits with it).
* Low 2 (`assert.ok(... .length || true)` always passed): replaced by a real assertion that the finding is an unknown step key, a golden difference or a reuse-step finding; verified to fail when the token rule is removed (3 tests fail).
* Low 3 (no explicit test for the token twice): added, for the job env plus the reuse step env in both jobs, asserting the message "must appear exactly once".
