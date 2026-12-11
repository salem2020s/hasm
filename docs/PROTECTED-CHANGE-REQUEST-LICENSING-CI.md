# Protected change request: hosted CI for the central licensing service suite (review finding M1 of the integrated review)

Status: PREPARED, NOT APPLIED. Needs the owner's explicit instruction (protected files: a new workflow and `.github/required-checks.json`, `tools/verify/check-docs.js`; CLAUDE.md "CI changes"). Source: independent review `docs/review-records/4.2-integrated-security-review.md` (branch `docs/review-42-integrated`), finding M1: the licensing service suite and the service side of the shared golden vectors run in NO hosted check, so a divergence between the service codec (`Hasm.Licensing.Contracts`) and the application codec (L1/L2) would pass hosted CI. Must be closed before any licensing activation or wiring PR (D-569 item 2).

## What is covered (exact scope)
`tests/licensing/Hasm.Licensing.Service.Tests` (72 tests at this commit): unit and crypto tests of the format, the service side of `tests/licensing/vectors/entitlement-v2.json` (the application side runs in the existing backend job through `EntitlementGoldenVectorTests`), the real-PostgreSQL activation protocol (atomic slots, simultaneous activations, idempotency, challenges, audit chain, real runtime/admin login roles, state and slot guards) and the client/service round trip (application L2 proof code and L1 verifier against the real service). It runs against an ephemeral `postgres:16` service container with the same safeguards as `backend.yml` (restricted test roles, cluster identity marker, database inventory assertion, `HASM_REQUIRE_PG_TESTS=1`); nothing touches 5432 of any real cluster or production data. An exact test count is asserted from the TRX file (raise-only, like the PostgreSQL registry).

## The two protected diffs (apply in this order, as two changes, like the error-code-parity precedent: ci-guard refuses a new required job name in a new workflow)
1. `docs/protected-diffs/licensing-tests-ci.patch`: adds `.github/workflows/licensing.yml` with job `licensing-service-tests` (hosted mode only; trigger paths `src/licensing/**`, `tests/licensing/**`, `src/backend/Hasm.Infrastructure/Licensing/**`, `tests/unit/Hasm.Infrastructure.Tests/EntitlementGoldenVectorTests.cs`, the workflow itself; push to main unfiltered). No existing workflow is changed.
2. `docs/protected-diffs/licensing-tests-ci-step2-required-check.patch` (a FOLLOW-UP PR after 1 has run on main): adds the required-check manifest entry `licensing-service-tests` (same paths as the workflow filter, verified by `tools/verify/check-docs.js`) and its workflow mapping in `check-docs.js`.

Verification done: `git apply --check` of patch 1 on `origin/main` and of patch 2 on top of patch 1 pass; with both applied `node tools/verify/check-docs.js` reports "Documentation and traceability check passed". NOT run: `tools/verify/ci-guard.js` (needs a base ref and the owner label flow), the workflow itself (no PR; first real run is the evidence), any self-hosted twin (none; Linux only).

## Not weakened
No existing job, test, count, trigger or required check is removed or relaxed; the new job adds coverage. Raising `EXPECTED_LICENSING_TESTS` is the only expected later edit.

## Owner decision requested (one)
Authorize applying patch 1 (new workflow) and, after its first green run on main, patch 2 (required check). Until then the inert licensing tree must not be wired into the application or activated.
