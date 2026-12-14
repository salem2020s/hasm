# Pre-merge target-environment validation (owner directive 2026-12-14; canonical text)

Trigger: PR #801 (single-worker Broker) was merged after Linux-only CI and review, and Windows-specific failures (`os.devNull` rejected by Git for Windows) were found only afterwards, costing extra PRs. This rule prevents a repeat.

## Rule (permanent, all HASM components)
Code is validated on the platform it runs on BEFORE it is merged. Mock tests and Linux-only CI are not substitutes.

| Change touches | Required pre-merge validation (exact head SHA) |
|---|---|
| Windows-specific code (PowerShell, Windows services/tasks, paths, Git for Windows behaviour, installer, Tauri/desktop host) | run on real Windows by the owner (or a verified Windows runner) against the exact candidate head |
| WSL/Linux-specific code (worker distro scripts, console, outbox, shell scripts) | run in the real WSL distro / Linux target |
| Database changes (schema, SQL, repositories, grants, accounting queries) | real PostgreSQL via the sanctioned entries (`scripts/test-pg/cloud-validate.sh`, `local-pg-test.sh`, hosted CI); never mocks alone |
| Desktop and installer changes | on the target platform (Windows + Tauri build, installer on a clean Windows) |
| UI changes | browser, geometry and visual gates AR RTL / EN LTR at 1920x1080, 1366x768, 960x600 (`docs/VISUAL-LOCALIZATION-QA.md`) |

## Procedure
1. The candidate branch is built and pushed (no PR needed yet). The lead gives the owner exact, SHA-256-pinned update and test commands for that exact head BEFORE any merge.
2. Independent review and hosted CI run in PARALLEL with the owner's target-platform validation (safe because neither changes the head).
3. If target validation fails, fix the SAME branch, re-pin, repeat the target validation. No extra PR is opened merely to correct a failure that target validation could have caught.
4. Merge only when ALL hold on the same head: independent review, hosted CI, target validation evidence (command, environment versions, result), plus every existing security, accounting and CI gate. Evidence names the exact head SHA; any later commit repeats the affected validations.
5. Where a target platform is unavailable to the agent, the result is stated NOT VERIFIED and the owner is asked once; the item is never reported as validated.
6. Use existing local infrastructure wherever possible (WSL worker, local PostgreSQL runner, Playwright suites).

## Scope and limits
- Adds to, never weakens, existing gates (independent review, exact-head CI, protected-file rules, database safety).
- Windows-only validation by the owner is a manual step; agents never claim it was done without the owner's reported result.
- Records of results go in the PR description and `docs/LOCAL-WORKER-P0-VALIDATION.md`-style evidence files, with environment versions.

## Owner clarifications (2026-12-14, authorization of the protected patch sha256 f11f561d...b8d7)
- Inert, disabled or feature-flagged code is NOT an automatic exemption from target-platform validation: code that will run on a target platform is validated there before merge (a gated code path is exercised with its gate opened in the test environment).
- Target-platform testing, independent review and hosted CI run in parallel wherever possible; failures are corrected on the same branch before merge.
- Use verified local or hosted target-platform runners (WSL worker, local PostgreSQL runner, hosted CI, a Windows runner once one is verified) to minimize owner intervention; the owner is asked only for what no verified runner can provide.
- All existing security and accounting gates are unchanged.
