# CI dependency caching: measured, not adopted

Candidates 3 and 4 of `docs/CI-BASELINE.md`, measured on PR 266 (hosted runs, 2026-11-29) with a cold run (cache miss) and a warm run (same keys). Result: no cache gave a gain that survives noise, so no workflow was changed. This record exists so the experiment is not repeated blindly.

Tried (package caches only, never build output): NuGet via `actions/setup-dotnet` `cache: true` keyed on the hash of `src/backend/**/*.csproj` and `tests/**/*.csproj` (no `packages.lock.json`, `Directory.Packages.props`, `global.json` or `nuget.config` exists); npm via `actions/setup-node` `cache: npm` in `desktop-build` and both Picomatch jobs; `actions/cache@v4` on `~/.cache/ms-playwright` keyed on `src/frontend/package-lock.json` in `e2e-smoke`. `frontend.yml` already had the npm cache.

| Step (seconds) | Baseline | Cold | Warm | Net |
|---|---|---|---|---|
| `backend-build-test` setup-dotnet + restore | about 6 + 12 | 6 + 13 | 24 + 12 | about 17 s slower |
| `postgres-integration` setup-dotnet + restore | about 9 + 16 | 9 + 14 | 13 + 5 | about 7 s faster of a 27 min job |
| `desktop-build` and Picomatch Windows, npm ci (frontend, desktop) | 11 and 1 | 11 and 1 | 9 and 1 | 2 s, within noise |
| Picomatch Linux npm ci | 2 (already warm from the Frontend cache) | 2 | not measured | none |
| `e2e-smoke` Playwright (cache step + `install --with-deps`) | 22 to 24 | 34 (+1) | 4 + 14 | about 4 to 6 s |

Total job time is dominated by tests and builds (PostgreSQL job 27 min, Tauri build 2 to 4 min), so the best case is about 0.5% of a job. Restoring the NuGet cache costs about as much as the restore it saves, because the packages are fetched from a nearby mirror in 12 to 16 s. Recommended revisit only if restore time grows or runners move to a slower network.

Build reuse between `backend-build-test` and `postgres-integration` (candidate 4) is not done: sharing `bin`/`obj` needs either an artifact or cache of build output (could mask a stale build) or a `needs` edge that delays one required check and changes its skip semantics, for about 1 to 1.5 minutes. The postgres job also builds the whole solution only so the test step can use `--no-build`.
