# Batch 8 integration notes (2026-12-12 delivery 3)

Status: WIP, local validation INCOMPLETE (disk exhausted). Not verified.

## Merged heads (true merges into batch/8-local, from origin/main c8e69ec0)
- feature/4.1-s8-local b896be5b (runbook, AccessApprovalRegressionTests 5)
- feature/4.1-s5-read-local 39296fbc (SecurityNoticeReadTests 3)
- docs/3.8e-readiness fba08c5e; feature/nc-s4-s7-local 299db59f; feature/3.15-s6-register-draft 38d7697b (SQL draft sha256 ca307d18...c400fa verified identical); docs/batch-naming e1a2a4fc
- review records 3.15-S6-draft-review 1-5 copied
- feature/3.17-3.19-read-local 8418ec08 (ChequeReceivablesReadTests 5)

## Registry (.github/workflows/backend.yml, DP-02)
Header recomputed by script from the registry lines: 543 -> 544 classes, sum 3158 (3145+5+3+5). Only the header, the SecurityNoticeReadTests, AccessApprovalRegressionTests and ChequeReceivablesReadTests entries differ from main. Verification against actual test discovery NOT done locally.

## Local results (scripts/ops/local-ci.sh --full)
PASS: docs-traceability, ci-guard, secret-scan, dependency-scan, guard-selftest, errorcodes-parity, frontend-build-test, e2e-smoke; roadmap generate --check OK.
FAIL (environment): ui-geometry (Playwright browser download blocked by proxy), desktop-build (Tauri deps gdk-3.0.pc missing).
NOT RUN / INVALID: backend-build-test passed on the pre-3.17 merge (278s) but the rerun on the final head failed with the disk at 100%; postgres-integration not executed on any head (disk); picomatch-policy-validation FAIL in the same disk-full run (not analysed).
Hosted-only: e2e-fullstack, picomatch-artifact-inspection, merge-gate, ui-geometry, desktop-build.
