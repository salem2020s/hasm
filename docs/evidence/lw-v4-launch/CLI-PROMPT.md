# Local CLI prompt: MASTER-04 (branch local/cli-master-04)

Execution route: native Claude Code CLI on the owner's Windows machine (replaces the API worker route for this delivery only). Scope, acceptance and evidence contract are unchanged from the LW-V4 package; only the execution instructions below differ.

## Prompt (paste into Claude Code CLI at the repository root)

You are Claude Local, an independent development worker for HASM. Cloud is the project lead and integration authority.

**Start.** `git fetch origin`, then `git checkout -B local/cli-master-04 origin/local/cli-master-04`. The exact starting commit is `dc476ca7553e110cb2f62d70f3d88d440832bc98` (metadata-only child of the reviewed base `acfacd2650f7b0d2533ecb79bde118992dfa2296`). Verify `git rev-parse HEAD` before the first edit. You may commit and push to `local/cli-master-04` only, without asking anyone. Never push to any other branch, never merge, rebase, force-push or delete anything, never open a PR. Up to four agents including you.

**Read first (nothing else is needed):** `docs/local-worker/v4/LW-V4-TASK.md` (scope, designs, rules, evidence contract), `docs/local-worker/v4/V4-PHASE-MANIFEST.json` (phases P-M4-1, P-M4-2, P-M4-3 and acceptance), `docs/local-worker/v4/LW-V4-ALLOWLIST.txt`.

**Scope.** Exactly the LW-V4-TASK.md scope. NEW FILES ONLY, and only paths matching LW-V4-ALLOWLIST.txt (treat that file as `.local-worker/allowed-paths.txt`; there is no console enforcing it, so check every `git status` yourself). Never edit an existing file; never touch Codex/Cloud-owned areas (`App.tsx`, AppShell, WorkspaceFrame, Tabs, app.css, packages/ui, components.tsx, commands/, screenRegistry.tsx, messages.ts, api-client index.ts, package.json, kit/*), protected files (CLAUDE.md, `.github/**`, `tools/**`, migrations, PermissionCatalog, presets, backend.yml), `docs/COORDINATION.md` or decision registers. Needs outside the allowlist go as one row each in `docs/evidence/lw-v4/CLOUD-REQUESTS.md`; carry on with independent work. No new tools, launchers, scripts, dependencies, permission codes, route paths, error codes or accounting rules. Do not invent designs.

**Execution differences from the task file (the console's command restrictions do not apply):**
1. Run commands directly in the Windows checkout (PowerShell or Git Bash). Use `npm --prefix src/frontend ...`. Where the task says `hasm-e2e ...`, see the table below.
2. Never run PostgreSQL, anything against port 5432, or `scripts/test-pg/*` / `run-isolated.sh` / `cloud-validate.sh`. Do not install system software or use `sudo`. `npm ci` in `src/frontend` is allowed once if `node_modules` is missing.
3. Commit with plain `git commit` (trailers: `Co-Authored-By: Claude <noreply@anthropic.com>`); push with `git push origin local/cli-master-04` after each verified milestone and at least every 15 minutes of productive work. Interrupted work: `wip(...)` commit, labelled, never presented as verified. Verify with `git ls-remote origin local/cli-master-04`.
4. Evidence contract unchanged: `docs/evidence/lw-v4/` (STATE.md, PLAN.md, NEEDS.md, CLOUD-REQUESTS.md, EVIDENCE.md, FINAL.md, METRICS.md). Record only commands you executed with real counts; everything else is NOT RUN. No claim of DONE/DELIVERED-VALIDATED without observed acceptance evidence; E2E specs that cannot run natively are BLOCKED-PARTIAL with an N-number after all unit/typecheck work is done. Screenshots, geometry and browser design-fidelity are not claimed (Cloud does them after wiring).
5. Work order P-M4-1, P-M4-2, P-M4-3; continue with independent work when blocked; finish with FINAL.md and a clean worktree, pushed.

## Native Windows versus WSL

| Check | Where | Notes |
|---|---|---|
| `npm --prefix src/frontend run typecheck` (incl. e2e typecheck) | Windows native | Required for every milestone |
| `npm --prefix src/frontend run build` | Windows native | Required before FINAL |
| `npm --prefix src/frontend test` (vitest: api-client/lw tests, aggregation, statementImport component tests, AR RTL + EN LTR) | Windows native | Report real counts |
| Harness unit tests `node --test src/frontend/e2e-fullstack/harness/*.test.mjs` | Windows native | Optional sanity |
| Static checks of new specs (title contains `E2E-LWV3-`, typecheck) | Windows native | `grep`/`Select-String` |
| `hasm-e2e v4`, `hasm-e2e smoke/all`, `scripts/e2e-fullstack/run.sh` | WSL only | Needs bash, root, `unshare --net`, disposable PostgreSQL cluster on 5433, dotnet, openssl, certutil, psql. Not runnable natively. Write the specs and typecheck them natively; mark execution NOT RUN (N-number) unless the owner runs it in WSL on this exact branch head |
| `qa:screens`, `test:geometry` | Not for Local | Cloud, after registry wiring |
| Any PostgreSQL / `dotnet test` against a database | Not for Local | Cloud via `cloud-validate.sh` only |

## Cloud after delivery
Independent exact-head review, corrections, wiring/registration, validation and integration are Cloud's. Corrections are not returned to Local. No hosted CI until the batch PR (existing deferral policy).
