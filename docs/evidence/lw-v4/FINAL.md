# LW-V4 / MASTER-04 final delivery record (Claude Local CLI)

Branch `local/cli-master-04`, base dc476ca7553e110cb2f62d70f3d88d440832bc98. Final remote head: the commit that adds this file (reported in the session's final message; code last changed in 1210cb3de7ed3d4f160ae896c7229b4592c6fde8).

## Delivered (new files only, all inside the 8-entry allowlist)
* P-M4-1: `packages/api-client/src/lw/` (routes for R1-R22 + aggregation with contract query keys, unknown-key/format rules; report transport over the authenticated client with route/key validation; upload transport for raw CSV; error mapping preserving server code and status; index; 3 test files). Aggregation trial-balance screen + AR/EN catalog + component tests. Four API-level report specs.
* P-M4-2: statement import Screen A (shared Combobox, CSV-only chooser, 10 MiB pre-check, 200 vs 201, 409/413/415/403, gated 501 panel, input preserved) + AR/EN catalog + component tests; operations spec.
* P-M4-3: assistance/Learning Mode spec and cascading-menu spec (source-backed assertions only, state restored in finally).
* Evidence: STATE, PLAN, NEEDS (N-1..N-7), CLOUD-REQUESTS (rows 1-10), EVIDENCE, METRICS, FINAL.

## Status
All three phases BLOCKED-PARTIAL: all implementation, unit/component, typecheck, build and discovery work is done; real-backend E2E is NOT RUN (N-1, owner-side setup below). No phase is DONE or DELIVERED-VALIDATED.

## Owner-side setup to run the real-backend E2E (N-1)
As user salem (no root), with no other test on ports 5433/4173/18443/18444:
1. `git -C ~/hasm-local/LW-V4 fetch /home/salem/hasm-cli local/cli-master-04 && git -C ~/hasm-local/LW-V4 merge --ff-only FETCH_HEAD` (the clone is clean at the pinned base; fast-forward only; its guards stay as they are)
2. `~/hasm-local/kit/run-local-v4-e2e.sh LW-V4 v4` (then `... LW-V4 smoke` and, if wanted, `... LW-V4 all`)
3. Hand the output to Local or Cloud; failures are fixed on local/cli-master-04 and rerun.

## Outstanding risks
* E2E specs are unexecuted: request shapes and status precedence were checked against backend source by two reviews, but real behaviour (privileged fixture identities, export files, hover media query in headless Chromium, nobody shell) is NOT VERIFIED.
* Design gaps N-2, N-3 need a Cloud/design decision; N-4 and the wiring rows of CLOUD-REQUESTS must land before the screens work in the app.
* Arabic texts have no human sign-off.
