# Protected diffs C-4: licensing service CI workflow and its required-check registration

Status: PREPARED ONLY (owner directive C-4, 2026-12-13; approved in principle; does NOT authorize licensing activation). Not applied. Base: `origin/main` @ eb84fec0. Background and scope of the suite: `docs/PROTECTED-CHANGE-REQUEST-LICENSING-CI.md` (finding M1).

| Step | Patch | SHA-256 | `git apply --check` |
|---|---|---|---|
| 1 workflow | `c4-licensing-workflow.patch` (REVISED copy of `licensing-tests-ci.patch`, which is `595c4a02...`) | `a90544f034dd9c137a3b01f5944944774d990962f91d6af48a7f9221667bb49e` | OK on main |
| 2 required check (only AFTER a green hosted baseline) | `licensing-tests-ci-step2-required-check.patch` (unchanged) | `ca60a437c62784283322a52f8d969fab4b127906a332869a66a52fefe3a10e12` | OK on main |

## Exact files and content
Step 1: new `.github/workflows/licensing.yml`, job `licensing-service-tests` (hosted only, `ubuntu-24.04`, gated by `HASM_RUNNER_MODE != 'self-hosted'`, ephemeral `postgres:16` service, `HASM_REQUIRE_PG_TESTS=1`, exact TRX count assertion). Step 2: `licensing-service-tests` entry in `.github/required-checks.json` (same paths as the workflow) and its mapping in `tools/verify/check-docs.js`. Independent codec verification is preserved: the application-side golden vectors keep running in the existing backend job (`EntitlementGoldenVectorTests`); this job adds the service side, so a divergence between the two codecs now fails CI.

## Finding: the expected count differs
The original patch asserts exactly 73 tests (`EXPECTED_LICENSING_TESTS`). `dotnet test tests/licensing/Hasm.Licensing.Service.Tests --list-tests` on current main lists 76 distinct tests, so the original would fail its own count check. The revised patch sets 76 (only that value differs from the original). 76 is derived from the listing, NOT from an executed run (a run needs PostgreSQL, which this task was forbidden to run); the first hosted run must confirm it, and the baseline must be green before step 2.

## Sequence (directive: green hosted baseline first)
1. Owner-authorized PR with step 1 only (touches `.github/workflows/**`, protected: label `ci-change-approved`). The PR's own path filter triggers the job. Confirm `total=executed=passed=76, failed=0` in the hosted log; correct the count (raise-only) if the run shows otherwise.
2. A push run on `main` also green.
3. Follow-up protected PR with step 2 (ci-guard refuses a new required job name in a new workflow in the same change).

## Not weakened
Nothing existing is changed or removed; the new job and later required check only add coverage.

## Evidence (local, patches applied then reverted)
`git apply --check` both: OK; with both applied: `node tools/verify/check-docs.js` passed, `node --test tools/verify/tests/*.test.js` 235 tests, 234 pass, 0 fail (identical to main). NOT RUN: the workflow itself, the licensing suite (PostgreSQL), `ci-guard.js`.

## Rollback
If step 2 was applied, deregister the check first (protected PR), then delete `licensing.yml`. Step 1 alone is removable by deleting the file.
