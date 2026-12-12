# Batch 8 integration notes (2026-12-12 delivery 3)

Status (updated 2026-12-12 evening, local lead): head 2aca4dbe plus review-fix commits. Real evidence below; hosted CI pending; local PostgreSQL suite NOT completed on this batch (see NOT RUN).

## Merged heads (true merges into batch/8-local, from origin/main c8e69ec0)
- feature/4.1-s8-local b896be5b (runbook, AccessApprovalRegressionTests 5)
- feature/4.1-s5-read-local 39296fbc (SecurityNoticeReadTests 3)
- docs/3.8e-readiness fba08c5e; feature/nc-s4-s7-local 299db59f; feature/3.15-s6-register-draft 38d7697b (SQL draft sha256 ca307d18...c400fa verified identical); docs/batch-naming e1a2a4fc
- review records 3.15-S6-draft-review 1-5 copied
- feature/3.17-3.19-read-local 8418ec08 (ChequeReceivablesReadTests 5)

## Registry (.github/workflows/backend.yml, DP-02)
Header recomputed by script from the registry lines: 541 -> 544 classes (script sum, independent review confirmed), sum 3158 (3145+5+3+5). Only the header, the SecurityNoticeReadTests, AccessApprovalRegressionTests and ChequeReceivablesReadTests entries differ from main. Verification against actual test discovery NOT done locally.

## Local results (scripts/ops/local-ci.sh --full)
PASS: docs-traceability, ci-guard, secret-scan, dependency-scan, guard-selftest, errorcodes-parity, frontend-build-test, e2e-smoke; roadmap generate --check OK.
FAIL (environment): ui-geometry (Playwright browser download blocked by proxy), desktop-build (Tauri deps gdk-3.0.pc missing).
EVIDENCE: pg-shard discover equals the registry plus SafetyGateTests (3074 tests listed, exit 0); WSL real-clone Hasm.Infrastructure.Tests 4329/4329 and Hasm.Api.Tests 435/435 at 2aca4dbe (the earlier Windows/archive failures came from a git-archive checkout); local-ci docs-traceability and secret-scan PASS. NOT RUN / INVALID: PostgreSQL integration suite (a Windows-host run against WSL Docker hung with connection errors and was stopped; a native-WSL run is pending); hosted-only checks (merge-gate, picomatch); the old disk-full results are void.
Hosted-only: e2e-fullstack, picomatch-artifact-inspection, merge-gate, ui-geometry, desktop-build.
