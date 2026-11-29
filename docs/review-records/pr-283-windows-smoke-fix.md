# Independent review record

* **Pull request:** #283
* **Head SHA reviewed (full 40 characters):** 596dc1a6dfc07ba3a5ca436386be2c18b3aa5c14
* **Reviewer context:** separate agent (Claude Opus 5.5, Anthropic model family), not the author's context. Prompt: "Independent reviewer (not the author) of PR #283 ... review the FULL diff origin/main...origin/feature/windows-smoke-fix; focus on security weakening (diagnostic flag, loopback/5432/disposable guards, TLS/auth), script overlay trust, Start-Process / cmd.exe quoting and injection, exit-code handling, NOT VERIFIED honesty, the guide's superuser statement". This is a re-review: round 1 at 421f9760 requested changes (1 High, 2 Medium, 4 Low).
* **Scope read:** the full diff origin/main...origin/feature/windows-smoke-fix at 596dc1a6, which covers .github/workflows/windows-test-smoke.yml, docs/WINDOWS-TEST-GUIDE.md and scripts/windows-preview/setup-test-environment.ps1. I also read the delta 421f9760..596dc1a6. For context I read setup-test-environment.ps1, the windows-test-smoke.yml steps, the SHA256SUMS generation in windows-test-package.yml, docs/MIGRATION-GUARD.md "Migration account" and MigrationAccountPolicy.cs. I read the job logs of runs 46316392316 (head 421f9760) and 46317031189 (head 596dc1a6).
* **Checks run (commands and results):** in a detached worktree at 596dc1a6:
  * `node tools/verify/ci-guard.js --base origin/main`: no weakening of verification found.
  * `node --test tools/verify/tests/*.test.js`: 60 tests, 60 pass, 0 fail.
  * `node tools/verify/check-docs.js`: passed.
  * `node tools/verify/scan-secrets.js`: passed (1640 tracked files, 2 documented allowances).
  * YAML parse with python `yaml.safe_load`: ok.
  * `git diff origin/main -- docs/review-records/pr-282-windows-smoke.md`: empty, so the file is identical to main.
  * Run 46317031189 (Windows test smoke, head 596dc1a6, conclusion success): every step PASS. Both overlay files are recorded with their SHA-256 and "DIFFERS from the package copy", and `package scripts as shipped` is NOT VERIFIED. The API PID is 5208. The installer smoke reports two honest NOT VERIFIED items (DevTools page content; database untouched). The secrets appear only as `***`, and the only "PASSWORD=" text in the log is the echoed script source.
  * pwsh is not available here, so I reviewed the PowerShell by reading it.
* **Findings:** all round 1 High and Medium findings are fixed, and no new Critical, High or Medium findings:
  * The High (deleted pr-282 review record) is fixed in 596dc1a6: the file is no longer part of the diff.
  * The Medium (overlay) is fixed in 596dc1a6:
    * The overlay now happens in the helper-test step, after SHA256SUMS was verified, so the helper tests and setup use the same files.
    * Each file's SHA-256 is compared with the package's `./scripts/<f>` entry. A missing or differently written entry counts as DIFFERS, which is fail-closed. Any difference records `package scripts as shipped` NOT VERIFIED.
    * Guide section 8 now describes the overlay. It also states that the result covers the overlaid scripts only, on PostgreSQL 17.12, not on a Windows 11 VM, and without sign-in or TOTP.
  * The Medium (api.pid) is fixed in 596dc1a6: the loop now filters on `Name -eq 'Hasm.Api.exe'`. Residual Low, accepted: if the API child is not found within 5 s, the cmd.exe PID is used silently. Stop-Process on cmd.exe would leave the API running, but the failure path still reports the logs.
  * The Low (diagnostic flag) is fixed. The flag is now honoured only when `GITHUB_ACTIONS=true`. The runtime password is `::add-mask::`ed when the flag is on. That line is written to the child's redirected log, and the step prints that log in full and in order before the diagnostic lines, so the mask is registered first. Default and local runs print nothing.
  * The Low (guide superuser statement) is fixed: it now says only that a superuser migration account is refused, which is accurate.
  * The Low (cmd `%` expansion) is fixed for WorkDir. Residual Low, accepted: PackageRoot, which determines the API path, is not checked for `%`. That is the operator's own input and not exploitable.
  * The Low (timeouts) is fixed: the inner wait is 8 min and the step limit is 10.
  * New Low, accepted: guide section 8 says "A re-run after the review fixes is recorded in the pull request". That is a pointer, not a verification claim, and run 46317031189 exists.
  * Still verified OK:
    * The 5433, loopback, -ConfirmDisposable and 5432 guards are untouched.
    * There is no TLS or authentication bypass; the negative control still requires curl exit 60 or 35.
    * Exit codes are checked before each LASTEXITCODE reset, and cmd /c returns the API's exit code.
    * The migration roles are NOSUPERUSER and hold one right each. Their passwords are masked and are passed only via stdin and PGPASSWORD.
    * The Start-Process and cmd.exe quoting is correct, and `/d` skips AutoRun.
* **Blocker or High findings open:** none.
* **NOT VERIFIED:** I did not execute the PowerShell. Whether PID 5208 is Hasm.Api.exe is inferred from the new filter, not observed. The package's own (unoverlaid) scripts were not exercised by any run.
* **Verdict:** approve
