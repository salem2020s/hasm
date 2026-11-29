# Independent review record

* **Pull request:** #282
* **Head SHA reviewed (full 40 characters):** 6275cb61708afc8b2a2f6a6b0e1e75aa8140ca2c
* **Reviewer context:** separate agent (Claude Opus 5.5, Anthropic model family), not the author's context. Prompt: "Independent reviewer (not the author) of PR #282 ... review the FULL diff vs origin/main; verify the High exit-code fix, 60/35 control, run-id validation, Finalize logic; look for regressions e.g. $global:LASTEXITCODE reset masking real failures". This is a re-review: the previous round at 2b009976 requested changes.
* **Scope read:** the full diff origin/main...origin/feature/windows-smoke-test at 6275cb61. That covers .github/workflows/windows-test-smoke.yml (new, 239 lines), docs/WINDOWS-TEST-GUIDE.md section 8, and scripts/windows-preview/smoke-test.ps1 (a one-line change to a label text). I also read the delta 2b009976..6275cb61. For context I read setup-test-environment.ps1, smoke-test.ps1, and the assemble job of windows-test-package.yml.
* **Checks run (commands and results):** run in a detached worktree at 6275cb61:
  * `node tools/verify/ci-guard.js --base origin/main`: no weakening found.
  * `node --test tools/verify/tests/*.test.js`: 60 tests, 60 pass, 0 fail.
  * `node tools/verify/check-docs.js`: passed.
  * `node tools/verify/scan-secrets.js`: passed (1638 tracked files, 2 documented allowances).
  * YAML parse with python `yaml.safe_load`: ok.
  * pwsh is not available here, so I reviewed the PowerShell by reading it.
* **Findings:** all earlier findings are resolved or accepted. No new Critical, High or Medium findings. Details:
  * The earlier High (leaked `$LASTEXITCODE` from the negative-control curl) is fixed in 6275cb61. The health step now checks each native exit code explicitly, then runs `$global:LASTEXITCODE = 0; exit 0`. The `exit` inside `try` is not an exception, so `catch` does not run. Every `$global:LASTEXITCODE = 0` reset (prepare, cluster, health, installer, teardown) comes after the real exit code has been checked and has thrown on failure. None of them masks a test failure. The one exception is teardown, which deliberately ignores a failed `pg_ctl stop`: cleanup is best effort, records nothing as PASS, and the runner is ephemeral (Low, accepted).
  * The earlier Medium (the negative control accepted any non-zero exit) is fixed. Only exit 60 or 35 counts as a certificate rejection. Exits 7 and 28 are now FAIL, and a positive `--cacert` request afterwards proves the API was still answering.
  * The earlier Medium (Finalize labels) is fixed. Finalize records the download outcome (`steps.dl.outcome`: failure means FAIL, skipped or cancelled means NOT RUN). If the installer smoke was requested but skipped, it is recorded as NOT RUN. If the prepare step failed, Finalize creates a fallback `rec.ps1` and result file; the quoting in the single-quoted string is correct.
  * The earlier Low (run-id provenance) is fixed. Before anything runs, `gh api repos/<repo>/actions/runs/<id>` must succeed, the run path must be `.github/workflows/windows-test-package.yml`, the conclusion must be `success`, and the repository must be this one. The run's head SHA is recorded in the result. This fails closed: a non-zero gh exit or a non-matching run throws. The token is `github.token` with actions:read and is scoped to that step's env. Residual Low, accepted: the check does not restrict the package run's branch, so a writer's branch with a modified package workflow at the same path would pass. The impact is limited: read-only token, no secrets, dispatch needs write access.
  * The earlier Low (CSPRNG) is fixed: `RandomNumberGenerator.Fill` with a 32-symbol alphabet, so there is no modulo bias. The administrator password still meets the required shape ('Aa1-' + 24 characters: upper, lower, digit, symbol).
  * The earlier Low (`pg.pw` left behind) is fixed: it is removed in a `finally`.
  * The earlier Low (smoke-test.ps1 text) is fixed. The new text is accurate and only the text changed; desktop-package.yml and windows-test-package.yml use the script unchanged.
  * New Low, accepted: upload `if-no-files-found` changed from error to warn. The file can be missing only if Finalize itself failed, and then the job is already red. The workflow is not a required check, so this is not a weakening of a gate.
  * Low, unchanged and accepted: in the extract step, a non-zero exit from `postgres --version` would fail the step after its PASS line. That is fail-closed, not a false PASS.
  * Still verified OK:
    * Permissions are least privilege (contents:read, actions:read).
    * Inputs reach shell steps only through `env:`, and the id is validated as numeric before use, so there is no `${{ }}` injection.
    * Secrets are masked before they are written to GITHUB_ENV and are never printed.
    * The cluster runs on 5433, loopback only, with scram, and is torn down under `always()`. Port 5432 is never touched.
    * There is no TLS, authentication or MFA bypass: `--ssl-no-revoke` only skips the CRL lookup.
    * Guide section 8 is labelled "added, NOT RUN", which is accurate.
* **Blocker or High findings open:** none.
* **NOT VERIFIED:** I did not execute the PowerShell or dispatch the workflow, so three things are unchecked on a real windows-latest runner: the actual curl exit code (60 or 35) under the image's curl backend, `gh` availability and `run.path` format, and the PostgreSQL location.
* **Verdict:** approve
