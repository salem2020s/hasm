# Batch 7 integration notes (local, batch/7-local)

Base: origin/main d9f526ae. True merges (no rebase), in order:
1. feature/cors-expose-etag-local e89c9b15
2. feature/nc-followups-local e119fc09
3. feature/3.20c-local 11588dbf (independent review approve: docs/review-records/3.20c-review.md, 3.20c-review-2.md)
4. docs/progress-history-batch5-6 c1e76aa2
5. feature/4.6-s2-s5-local 1e71f66b (review records 4.6-S2-S5-review.md, -review-2.md)
No conflicts. Roadmap `generate.js --check` OK. Registry header in backend.yml unchanged (no PG test class added; CorsOriginTests and WindowsServiceHostTests are not registry classes).

## Results (scripts/ops/local-ci.sh)
Full run on the tree before the 4.6 merge (items 1-4):
- PASS: docs-traceability, ci-guard, secret-scan, dependency-scan, guard-selftest, errorcodes-parity, frontend-build-test, e2e-smoke, backend-build-test, postgres-integration (isolated cluster: 3201/3201 passed, 0 failed, 0 skipped; registry 3145 found / 3145 expected, all passed).
- FAIL (environment, not code): ui-geometry (Playwright browser download blocked by sandbox proxy, HTTP 403), desktop-build (gdk-3.0.pc missing, Tauri Linux deps), picomatch-policy-validation (needs the desktop build).
- SKIPPED: e2e-fullstack (Playwright browser download), picomatch-artifact-inspection (Windows NSIS runner).
After merging 4.6 (final tree): re-ran backend-build-test, errorcodes-parity, frontend-build-test, docs-traceability, secret-scan, ci-guard, dependency-scan: all PASS. Full PG suite not re-run (no PG test class added by 4.6; its tests are unit tests plus WindowsServiceHostTests in the non-registry API test project).

## Hosted-only / not reproduced locally (NOT claimed passed)
ui-geometry, desktop-build, picomatch-policy-validation, picomatch-artifact-inspection, e2e-fullstack, merge-gate, the 4 hosted PG shards (ran as one isolated cluster locally), exact-head verify-head.
