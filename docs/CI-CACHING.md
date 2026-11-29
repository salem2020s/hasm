# CI dependency caching

Package caches only (NuGet, npm, Playwright browsers). No build output (`bin`, `obj`, `dist`, `target`) is cached, so a cache can never mask a stale build or change a test result. Measured against `docs/CI-BASELINE.md` (candidates 3 and 4); the measured numbers are in the PR description.

| Job | Cache | Key (all include the runner OS) |
|---|---|---|
| `backend-build-test`, `postgres-integration` | NuGet global-packages via `actions/setup-dotnet` `cache: true` | hash of `src/backend/**/*.csproj` and `tests/**/*.csproj` (no `packages.lock.json`, `Directory.Packages.props`, `global.json` or `nuget.config` exists) |
| `desktop-build`, `picomatch-artifact-inspection` | npm cache via `actions/setup-node` `cache: npm` | hash of `src/frontend/package-lock.json` and `src/desktop/package-lock.json` |
| `picomatch-policy-validation` | npm cache | hash of `src/frontend/package-lock.json` |
| `e2e-smoke` | `~/.cache/ms-playwright` via `actions/cache@v4` | `playwright-<os>-<hash of src/frontend/package-lock.json>` (the lock pins the Playwright version) |

`npm ci` and `dotnet restore` still run in every job; the caches only avoid downloads. A changed project or lock file changes the key, so a package or version change is a cache miss, never a silent reuse. There are no broad `restore-keys` fallbacks except those built into the setup actions (same OS, same lock family).

Invalidate: edit any listed project or lock file, or delete the cache in the repository Actions > Caches page.

Build reuse between `backend-build-test` and `postgres-integration` is deliberately NOT done: sharing `bin`/`obj` needs either an artifact hand-off (a build-output cache this change forbids) or a `needs` edge that delays one required check and changes its skip semantics, for about 1 minute.

Cache keys are created on the first run after a project or lock file changes; the second run on the same files restores them.
