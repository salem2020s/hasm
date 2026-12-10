# Local CI parity

`scripts/ops/local-ci.sh` runs the hosted required checks (`.github/required-checks.json`) locally for the files changed against `origin/main`
(`--list`, `--fast`, `--full`, `--only <check>[,..]`). It fails closed to all checks when the diff or classification fails. Hosted CI stays the
authoritative merge gate; a local PASS is evidence, a SKIPPED check is never a pass.

| Hosted check | Local command (as in the workflow) | Parity |
|---|---|---|
| docs-traceability | `node tools/verify/check-docs.js` | exact |
| ci-guard | `node tools/verify/ci-guard.js --base origin/main` | exact (local base copy of the guard) |
| secret-scan | `node tools/verify/scan-secrets.js` | exact |
| guard-selftest | `node --test tools/verify/tests/*.test.js`, `check-qa.js`, session unittest and lock-deadline test | exact |
| dependency-scan | policy test, `npm audit --omit=dev`, `dependency-audit-policy.cjs` | partial: needs registry network; desktop audit and NuGet vulnerable scan not run |
| errorcodes-parity | `npx vitest run src/errorCodes.test.ts` | exact commands |
| frontend-build-test | `npm run typecheck`, `npm test`, `npm run build` | exact commands |
| e2e-smoke | `npx playwright test` | same commands; local browser/fonts |
| ui-geometry | known-gaps pin test, geometry build, `npm run test:geometry`, `check-run.cjs` | same commands; font-sensitive, run on the fixed-font hosted image to be authoritative |
| desktop-build | `npx tauri build --debug --no-bundle` | same command; needs Tauri Linux system libraries |
| backend-build-test | every `tools/schema/*.cjs --check` of backend.yml, loadtest smoke, `dotnet restore/build/test` | exact commands |
| postgres-integration | `scripts/test-pg/run-isolated.sh <worktree> --build` (private namespace, own 5433 cluster, registry check) | same tests; one cluster instead of 4 hosted shards; needs root + unshare |
| e2e-fullstack | not wired (needs `scripts/e2e-fullstack/run.sh` with isolated PostgreSQL roles) | reported SKIPPED |
| picomatch-policy-validation | policy tests, frontend typecheck/test/build, `validate-picomatch-policy.cjs`, artifact capture | partial: Linux only, Node 22 locally vs Node 24 hosted |

## Cannot be reproduced locally (reported SKIPPED, never PASS)

- `merge-gate`: runs `verify-head.js` against GitHub check runs of the exact head SHA; exists only on hosted CI.
- `picomatch-artifact-inspection`: builds and inspects the Windows NSIS release installer (hosted Windows runner).
- `e2e-fullstack`: not yet wired locally (see table).
- Hosted-only environment facts: exact Node 24 / runner image / fonts, the 4-way PostgreSQL shard merge verification, artifact upload, and the
  post-merge `main` push runs. Native Windows/Tauri acceptance needs native evidence.
