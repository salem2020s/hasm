# MASTER-05 Local CLI delivery: assignment (prepared 2026-12-16; not started)

Executor: native Claude Code CLI in WSL (HASM-Worker), up to four agents including its lead. Branch `local/cli-master-05`. MASTER-05 is a Local delivery package inside Batch 0/1/2 (no new strategy). Analysis inputs: `part-a/PART-A.md` (backend, tests, Linux), `part-b/PART-B.md` (desktop, E2E, installer), with their REJECTED.md and SOURCE-CHECKS.md. Nothing here was built or run; every effort figure is an ESTIMATE (about -35/+60 percent). Lead decisions below are routine D-048 decisions (reversible, no merged migration, no accounting policy).

## 1. Honest size
The remaining independent scope is thinner than assumed (stale inventory rows, empty screen registry, held designs). Committed core: about **103-183 agent-hours (mid ~140)** across four parallel streams, plus a secondary backlog of about 33-58 h. The longest stream bounds wall-clock; with four agents an overnight run is realistic for roughly the first 60-90 h of work, not the whole backlog. Nothing was added to make the package larger. Further scope appears only as Cloud clears held items (section 6).

## 2. Lead decisions made for this package
1. **A1 tasks named (the LW-M29 instruction):** G-1 cross-company read matrix; G-2 and 21.7 recurring run into a closed period or against approval rules; 21.6 retry matrix; 19.5; 21.5 only as far as the engine allows; mutation probes. Test files only, on the D-644 test-only D-214 composition; never `src/`.
2. **A2 policy:** D-663 (DECISIONS.md) confirmed as the basis (submit-into-approval, catch-up 0..31 days configurable, 30-minute stale claim, bounded idempotent retry). The retry ROUTE stays 501; H-1 (enabling it) is NOT assigned.
3. **V3 carry-forward:** A3/B3-1 may take from `origin/local/LW-V3` @ `9ac163e7b` ONLY the paths `scripts/linux/**`, `deploy/linux/**`, `docs/runbooks/linux/**` (`git checkout 9ac163e7b -- <path>`, then review the diff). NOT taken: `RecurringScheduler.cs`, `CostOfSalesDerivation.cs` (Cloud decides separately).
4. **S-4 (perf baseline) dropped** (entry point unconfirmed). S-1, S-2, S-3, S-5 stay as backlog.
5. **Tauri host assigned:** `src/desktop/src-tauri/src/**` and `capabilities/default.json` are assigned to Local for B2-1/B2-2. NOT assigned: `tauri.conf.json` (CSP), `Cargo.toml`/`Cargo.lock` (no new crates; a needed crate is a Cloud request), signing, updater keys.
6. **B2-2 limited** to the non-visual client foundation with a key-provider TRAIT and a test provider; no DPAPI/OS provider, no UI strings.
7. **B1-1 limited** to routes the existing harness allowlist can seed; R19 standard-templates (needs `company.printtemplates.design`, not allowlisted) is asserted for denial only; the harness allowlist is a Cloud request.
8. **B3-2 (Windows installer OS-slice ports) NOT committed:** waits until Cloud has reviewed and merged `claude/lw-m12-installer` @ `2521a5fe`. Listed as conditional.

## 3. Streams (one agent each; the lead may take a stream itself)
| Stream | Agent role | Content | Effort h | Depends on MASTER-04 |
|---|---|---|---|---|
| S1 | Agent 1 | A1 acceptance-scenario test program (PostgreSQL via `scripts/test-pg/local-pg-test.sh`) | 28-45 | No |
| S2 | Agent 2 | A2 recurring completion (requeue method additive on `RecurringRunEngine`, PG advisory-lock lease store without migration, tick driver, not a hosted service), then backlog S-3, S-2 | 12-19 (+ backlog) | No |
| S3 | Agent 3 | A3 + B3-1 Linux server validation in WSL (suites, package, install layout, real API on a throwaway DB, defects/pins, runbook), with V3 carry-forward | 14-26 (+10-18 B3-1 overlap: do once, not twice) | No |
| S4 | Lead or Agent 4 | Readiness probe first; B2-3 Windows/Tauri validation via interop; B2-1 WIN-007 F2/F3; B2-2 non-visual offline-draft foundation; later B1-1 | 25-49 (+14-26 B1-1) | B1-1 only |
Lead: coordination, evidence index, intake of agent output, evidence assembly; one writer per worktree/branch; heavy builds and PostgreSQL runs serialized (single build lock, WSL 5433 cluster, no new heavy job below 4 GiB RAM, no 5432, no root).
Switch rule when blocked: S1 -> S-1 -> S-2; S2 -> S-3; S3 -> B3-1 remainder; S4 -> B1-1 once MASTER-04 is on the base; S-5 only after MASTER-04 intake.

## 4. Acceptance and validation (per stream; details and per-item criteria in PART-A.md section 2 and PART-B.md section 2)
- Common: expected counts written BEFORE a run, executed equals expected, skipped zero for PostgreSQL facts, failures named; every command, exit code and tool version recorded in the evidence folder; not-run items listed as NOT RUN/NOT VERIFIED; local results are LOCAL EVIDENCE only. No accounting rule, permission code, route, error code or design is invented; a needed product change is a Cloud request row, never edited outside the assignment.
- S1: each test pins documented existing behaviour; findings go to Cloud. S2: no second document per (template, cycle) under parallel requeue, never beyond `MaxAttempts`, stable refusal codes, lease released on failure. S3: suites 44/39 (or stated new totals), package builds and installs into a non-root prefix, API health smoke on loopback; label "WSL2, not a server host"; does not close T-LNX-006. S4: probe results recorded first; Rust/Tauri results labelled via interop and unverified for acceptance.
- Run locally: WSL unit filters, `local-pg-test.sh` for PG classes, node/npm/cargo commands. Cloud-only after delivery: registry lines in `backend.yml` (DP-02), `cloud-validate.sh`, hosted CI, design fidelity, `qa:screens`, geometry, independent review, merge.

## 5. Ownership and reservations
Assigned (reserved at pin, see COORDINATION (l) rows LW-M5-S1..S4): new test folders `tests/integration/.../Acceptance/`, `tests/unit/.../Acceptance/`; `Recurring/RecurringRunRequeue.cs`, `Recurring/Scheduler/*`, additive method in `RecurringRunEngine.cs`, recurring tests; `deploy/linux/*`, `scripts/linux/*`, `docs/runbooks/linux/*`; `src/desktop/src-tauri/src/**`, `capabilities/default.json`, `src/frontend/apps/web/src/desktop/drafts/**`; new e2e specs named `e2e-lwv3-print-and-lookup`, `e2e-lwv3-discovery-and-migration-templates`, `e2e-lwv3-write-gates`; `docs/evidence/lb-master-05/**`.
Cloud keeps: Program.cs and all Add*/Map* wiring, `RecurringApiSetup.cs`, PermissionCatalog/presets, `.github/**`, `tools/**`, migrations, backend.yml registry, D-214/D-569 gates, endpoint-matrix pins, preview endpoint, N-1 caller, cheque finality, screenRegistry/App.tsx/messages.ts/api-client index, Codex-owned UI files, `tauri.conf.json`, Cargo manifests, harness permission allowlist, report-family catalogue codes.

## 6. Held until Cloud clears (not in the package, about 125-185 h of UI plus items in the two REJECTED files)
Screen B visual workbench, allocation host, designers/print preview, purchasing/sales, FX/cheque/inter-branch screens (per-screen clearance and designs); report-family catalogue registrations (needs catalogue-only codes); B3-2 installer ports; payables views (no codes); posting-dependent work (D-214); licensing (D-569).

## 7. Source base and branch
Base: the integration head recorded in `LAUNCH.md` of this folder (contains M2, MASTER-03 with wiring, company 0076..0082, this folder). `origin/main` is NOT a sufficient base. After Cloud takes in MASTER-04 the CLI is told to run `git merge origin/feature/batch-1-2-cloud` into its own branch (read from the integration branch; never the reverse) before starting S-5/B1-1 follow-ups.

## 8. Risks
NuGet offline restore for `local-pg-test.sh` on the WSL host NOT VERIFIED (owner prefetch may be needed); Chromium/Playwright, `run.sh` under the WSL user, Tauri on Windows via interop, systemd/nginx in WSL, DPAPI/ACL all NOT VERIFIED (readiness probe is the first action); no measured Local throughput exists.
