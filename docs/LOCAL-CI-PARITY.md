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
| e2e-smoke | `npx playwright test` | same commands (`--trace off`); pre-installed Chromium via env shim, see below |
| ui-geometry | known-gaps pin test, geometry build, `npm run test:geometry`, `check-run.cjs` | same commands; font-sensitive, run on the fixed-font hosted image to be authoritative |
| desktop-build | `npx tauri build --debug --no-bundle` | same command; needs Tauri Linux system libraries (installed by apt, see below) |
| backend-build-test | every `tools/schema/*.cjs --check` of backend.yml, loadtest smoke, `dotnet restore/build/test` | exact commands |
| postgres-integration | CLOUD VM: `local-ci.sh` DELEGATES this check to `scripts/test-pg/cloud-validate.sh --sha <HEAD>` (pushed commits only; lead-only `HASM_CLOUD_TRUSTED_REF` for a reviewed branch; see `docs/CLOUD-PG-VALIDATION.md`); local WSL: `scripts/test-pg/run-isolated.sh <worktree> --build` (private namespace, own 5433 cluster, registry check) | same tests; one cluster instead of 4 hosted shards; needs root + unshare |
| e2e-fullstack | `scripts/e2e-fullstack/run.sh` in its LOCAL mode (private network namespace, own cluster on 127.0.0.1:5433 inside it, never 5432; one of 2 capacity tokens of `/tmp/hasm-iso-capacity`, `HASM_ISO_WORKERS=2`, no `/tmp/hasm-test.lock`) | same scenarios; cluster instead of the hosted postgres:16 container; needs root + `unshare --net` + PG16 binaries + certutil, else SKIPPED (78) |
| picomatch-policy-validation | policy tests, frontend typecheck/test/build, `validate-picomatch-policy.cjs`, artifact capture | partial: Linux only, Node 22 locally vs Node 24 hosted |

## Cannot be reproduced locally (reported SKIPPED, never PASS)

- `merge-gate`: runs `verify-head.js` against GitHub check runs of the exact head SHA; exists only on hosted CI.
- `picomatch-artifact-inspection`: builds and inspects the Windows NSIS release installer (hosted Windows runner).
- Hosted-only environment facts: exact Node 24 / runner image / fonts, the 4-way PostgreSQL shard merge verification, artifact upload, and the
  post-merge `main` push runs. Native Windows/Tauri acceptance needs native evidence.

## Local wiring notes and measured results (2026-12-11, shared 4-CPU machine, Node 22)

- Browser shim (`pw_shim` in local-ci.sh, env only, no workflow or config edit): the proxy blocks the Playwright Chromium download, and the pre-installed `/opt/pw-browsers/chromium-1243` differs from the revision Playwright 1.56.1 expects (1194). local-ci.sh symlinks it under the expected name in a private `PLAYWRIGHT_BROWSERS_PATH` and skips `playwright install`. Geometry is font- and browser-revision-sensitive: a local PASS is evidence, hosted stays authoritative.
- desktop-build: needs `libwebkit2gtk-4.1-dev libgtk-3-dev libsoup-3.0-dev librsvg2-dev libayatana-appindicator3-dev libssl-dev build-essential` (gdk-3.0 and webkit2gtk-4.1 were missing); `apt-get install` works in this sandbox (root, mirrors reachable). On a machine without them the check still fails at the missing package, install them first.
- picomatch-artifact-inspection stays hosted (Windows NSIS installer).

| Check | Result on main 5cb22548 | Duration |
|---|---|---|
| e2e-smoke | PASS | 310 s |
| ui-geometry | PASS | 114 s |
| e2e-fullstack | PASS | 729 s |
| desktop-build | PASS | 236 s |
