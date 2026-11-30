# Independent review record

* **Pull request:** #291
* **Head SHA reviewed (full 40 characters):** 2f7dd5aa6c335e7682261c1a72eecc05c73edc23
* **Reviewer context:** separate reviewer agent (Claude Opus 5.5, Anthropic model family), not the author's context; third round. Earlier rounds were bound to bfd7b26bcdd7da140eda0523a15d313b87729cc2 (M1-M4, L1-L6) and 38c26f97a51151dc3fc3c2ea7ba08dd2f839518e (N1-N3). Prompt: adversarial security/audit re-review of the FULL diff `git diff origin/main...origin/feature/qa-01-audit-baseline` (merge base 3362964d076a10d5379cf2c425839acda9ea5597 = origin/main). This round focused on the N1/N3 fixes (audit_checkpoint_busy, retry bounds, stale-probe cleanup) and on regressions. Context: QA-01 in docs/MANUAL-QA-2026-11-29.md, D-261..D-263, D-274/D-275.
* **Scope read:** full diff of 14 files against origin/main. Rounds 1 and 2 read the whole diff and its surrounding code (AuditTrail, FileCheckpointStore, AuditFilePermissions, Program.cs readiness and verifier helpers, setup and smoke scripts, tests, D-275, backend.yml registry). This round read the delta 38c26f97..2f7dd5aa in full: Program.cs AuditHint, CheckpointStore.cs EnsureWritableAsync and CleanStaleProbes, and two new unit tests in AuditIntegrityTests.cs. Also read: FileCheckpointStore.OpenAsync, the AuditUnavailableException base type, and every use of the checkpoint codes in src.
* **Checks run (commands and results):** in a clean detached worktree at 2f7dd5aa:
  * `node <main's ci-guard.js> --base origin/main`: no weakening found.
  * `check-docs.js`: passed.
  * `scan-secrets.js`: passed (1652 files).
  * `node --test tools/verify/tests/*.test.js`: 60/60 pass.
  * `dependency-audit-policy.test.cjs`: 27/27 pass.
  * All 32 `tools/schema/*.cjs --check`: exit 0.
  * `dotnet test tests/unit/Hasm.Infrastructure.Tests` (FileCheckpointStoreTests and AuditTrail): 13/13 pass, including the 2 new tests.
  * `dotnet build src/backend/Hasm.Admin`: succeeded.
  * Registry unchanged since round 2: 2022, AuditAdminToolTests 13, AuditRecoveryTests 7 (this delta adds unit tests only).
  * Hosted check-runs on 2f7dd5aa: ci-guard, secret-scan, docs-traceability, dependency-scan and guard-selftest succeeded; backend-build-test, postgres-integration, e2e-fullstack and desktop-preview-package were in progress at review time.
* **Findings:** 0 Critical, 0 High, 0 Medium open. N1 and N3 are resolved, N2 is accepted with reason, and there are 2 new Lows.
  * **Resolved, N1:** the open-for-write of the existing `.hcp` now goes through `OpenAsync`.
    * Retry bound: 80 attempts x 25 ms, about 2 s, with cancellation honoured. This is the same bound as every other open, so there is no unbounded wait while the stream advisory lock and the gate are held.
    * A persistent lock becomes `audit_checkpoint_busy`, a plain exception carrying a code only; its message has no path, and the test asserts that.
    * The exception is thrown before the INSERT, so it still fails closed and the transaction rolls back.
    * The Hasm.Admin hint is accurate ("no audit event was written; retry"), and the CLI maps the code to exit 1, or 6 for audit-anchor and audit-readiness.
    * The tests are not vacuous. A holder that keeps FileShare.None for 400 ms is waited out; without the retry this would throw, as shown empirically in round 2. A persistent holder yields busy, and the probe succeeds again once it is released.
  * **Resolved, N3:** CleanStaleProbes enumerates only the top level of the checkpoint directory with the pattern `.probe-*.tmp` and deletes only files whose last write is more than 1 h old.
    * No path traversal: enumerated names contain no separators and the search is not recursive.
    * Checkpoint files (`<32 hex>.hcp`) cannot match the pattern.
    * A symlink named like a probe is unlinked, never followed.
    * Errors are swallowed as best effort.
    * The directory itself is already enforced as not writable by others.
    * The test keeps a fresh probe and a foreign file and deletes the stale probe.
  * **Accepted, N2 (Low):** the author's reason holds. A cached probe would hide exactly the ACL, ownership and lock changes the per-touch check is meant to catch. The cost (one extra create, fsync and unlink, plus a short directory enumeration per first touch of a stream per transaction) is the accepted price of the QA-01 guarantee. Recommended follow-up: measure it in the load tests (tools/loadtest).
  * **Low N4:** `catch (IOException) when (File.Exists(path))` maps ANY IOException that is still raised after the retries to `audit_checkpoint_busy`, so a persistent non-sharing I/O fault (for example EIO) would be reported as "busy, retry". It still fails closed; only the operator text is less precise. Optional: check HResult for a sharing or lock violation and otherwise keep `audit_checkpoint_unavailable`.
  * **Low N5:** the stale-probe test does not pin that an OLD `.hcp` checkpoint file (the costliest wrong deletion) survives the cleanup. Optional: add an `.hcp` aged 3 h to the kept set.
  * **Integration note (not a defect):** PR #292 is to merge first. Merging main into this branch must then reconcile the backend.yml title and registry, and every exact-head gate must be repeated on the resulting SHA.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** four items.
  * The PostgreSQL integration tests were not run locally: no isolated 5433 cluster was available, and 5432 was not used.
  * Hosted backend-build-test, postgres-integration, e2e-fullstack and desktop-preview-package were still in progress on this head.
  * windows-test-smoke has NOT been re-run on 2f7dd5aa. The last green run (46331343546) used package 6cfcc7ee, so the Windows behaviour of the busy and cleanup paths is inferred, not observed. Re-running the smoke on the final head is recommended.
  * The merge gates (exact-head required checks via verify-head.js and mergeability) are the merging agent's responsibility and were not evaluated here.
* **Verdict:** approve
