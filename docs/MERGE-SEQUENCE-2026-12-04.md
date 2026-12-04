# Dependency-aware merge sequence for the approved PR backlog (prepared 2026-12-04; UPDATED after the ProtectMain ruleset was applied and validated: ordinary merges resumed, see `docs/CI-GATE-VALIDATION-2026-12-04.md`; merged so far: 480, 493, 481, 477)

Rules that apply to every step (CLAUDE.md "Autonomous merge policy", `docs/CI-GATE-HARDENING.md`): merge only on the EXACT full 40-hex head; independent review recorded and bound to that head; no Critical/High/Medium open; mergeable; every required check green (`verify-head.js` from `main`'s copy + the lead's own listing of all check-runs of the head); `main` already contained in the head; after each merge run `verify-head.js --main-push <merge-commit>` and record the result. Heads below are the heads at preparation time and WILL change (record-only commits and main merges): re-read them at merge time.

## 1. Inventory
| PR | Branch | Head (prep) | Size | Class | Needs owner instruction |
|---|---|---|---|---|---|
| 480 | feature/ci-gate-hardening | 6a9900cd | 34 files | protected files (workflows, tools/verify, manifest) | YES (label `ci-change-approved`, merge); first |
| 481 | feature/claude-md-token-optimization | ebe59b58 | 4 | CLAUDE.md + reference | YES (CLAUDE.md is never-self-merged) |
| 478 | docs/roadmap-reconciliation-2026-12-04 | 59ee9760 | 6 | docs + `tools/roadmap` sources | no (CODEOWNERS-listed only; not in the never-self-merged list); confirm |
| 477 | docs/migration-wizard-design-pilot | 51832400 | 3 | docs | no |
| 485 | feature/sessionstart-hook-evidence | 7b224abe | 2 | docs | no |
| 489 | docs/session-enforcement-2026-12-04 | (see PR) | docs | docs only: section 13 allocation rule, audit, trust/identity/merge-sequence/validation/owner-package docs, register rows, V-10/V-11 | no (INTEGRATION-STATUS/SESSION-ROTATION are not protected) |
| 488 | feature/phase-3-12-quota-scan | (see PR) | backend | 3.12 quota + scanning, no migration, PG registry +12 (2360 -> 2372 on its own); Lows L-D1/L-D2 to fix with the main merge | no |
| 492 | feature/axe-scan-extension | (see PR) | frontend (shared ViewMenu fix) + e2e-qa | axe scan extension, D-413 | no |
| 479 | feature/token-efficiency-automation | d6bf9a60 | 9 | `.claude/skills`, `scripts/ops`, docs | no (not protected) |
| 483 | feature/agent-definitions | cb8b3e3e | 3 | `.claude/agents` | no; owner question: protect `.claude/agents/**`? |
| 482 | feature/doc-retrieval-tools | 86201c7b | 5 | `scripts/ops`, skill, doc | no |
| 484 | feature/test-summary | 47f0b857 | 6 | `scripts/ops`, skill, doc | no |
| 475 | feature/r4-7e-tab-register-guard | dfe858a7 | 4 | frontend test only | no |
| 476 | feature/r5-b3-import-filters | 1f034f8c | 7 | frontend | no |
| 486 | feature/r5-5a-command-palette | dd2bf255 | 13 | frontend (palette) | no |
| 471 | feature/phase-3-13-s4d-6d | c1536843 | 23 | backend accounting (inert, behind seam), PG registry +18 | no (independent Opus accounting review recorded) |
| 487 | feature/phase-3-14-s5-cash-movement-report | 4bed806e | 9 | backend report, PG registry +8 | no |
Pending reviews at preparation: deltas for 486 and 487 (reviewer queue).

## 2. Conflict hotspots (resolve by keeping every row, in id order; never drop a row)
- `docs/DECISIONS.md`: D-403 (471), D-404..D-406 (merged), D-407 (475), D-408 (476), D-409 (480), D-410 (486), D-411 (487): every PR adds a row at the same table position.
- `docs/QA/design-enhancement/revision-5-tracker/IMPLEMENTATION-TRACKER.md`: 475, 476, 477, 478, 486.
- `.github/workflows/backend.yml` pinned PostgreSQL registry count: 471 raises 2360 -> 2378 (+18); 487 raises 2360 -> 2368 (+8). Each PR must be re-pinned to the running total after merging `main` into it: 471 (+18) -> 2378; then 487 (+8) -> 2386; then 488 (+12) -> 2398 (recount each time: `pg-trx-check` fails on any mismatch); `pg-trx-check` fails on any mismatch. Do not let two PRs both claim 2360-based counts.
- `docs/SESSION-ROTATION.md` and `docs/INTEGRATION-STATUS.md`: 480 (13a, rows) versus the docs branch (13, rows): different sections; keep both.
- `scripts/ops/`, `.claude/skills/`, `.claude/agents/`: 479, 482, 483, 484 add distinct files (no overlap).

## 3. Why order matters under the new protection
After the ruleset is applied (strict up-to-date), EVERY remaining PR becomes "behind main" after each merge: it needs `main` merged in (one push) and a full CI run before its own merge. 13 sequential full cycles would be wasteful. Therefore: (a) merge the cheap documentation/tooling PRs first (their CI is short or path-filtered); (b) take the heavy ones (frontend with e2e-fullstack about 7.5 min, backend with PostgreSQL about 20 min) LAST and in an order that avoids repeated heavy runs; (c) do not push anything to a PR that is waiting for its CI unless required (every push cancels its superseded PR run).

## 4. Proposed sequence
0. Owner: merge PR 480 with the label (its CI on the exact final head is green; the independent review approves). Owner applies the ruleset (`docs/CI-GATE-HARDENING.md` section 12.4). Lead runs the authorised validations. Only then does step 1 start.
1. Protected: 481 (needs the owner's instruction; independent review recorded; do it right after 480 so CLAUDE.md and the reference move together).
2. Docs/tooling batch, each updated with `main` and merged as soon as its short CI is green (order: smallest conflict surface first): docs branch PR (open it first), 485, 477, 478, 479, 483, 482, 484. Re-bind each review record to the final head before merging (record-only commits move the head: ask the reviewer for one batch re-bind pass; each re-bind must not trigger a full rerun of heavy CI: these PRs have no heavy CI).
3. Frontend batch: 475, then 476, then 486 (all touch the R5 tracker and DECISIONS: conflicts expected, trivial). Each needs fresh `main`; frontend CI is about 10 minutes.
4. Backend: 471 first (its PostgreSQL run is the longest; it has no overlap with 487 except backend.yml's count), then 487 re-pinned to 2386 (merge `main`, update the registry sum, rerun, verify), then any new product PRs.
5. After EVERY merge: `verify-head.js --main-push <merge-commit>` (must be 0), record in `docs/AUTONOMOUS-PROGRESS.md` / `AUTONOMOUS-STATE.json` (via the next docs PR), keep the next PR's evidence (check-run listing) in its review record or the PR body.
6. Measurement: after deployment record per-PR agent tokens/time and the number of manual probes avoided (`scripts/ops/pr-status.sh`, `session-brief.sh`, `hasm-query.js`) as actual data: no savings are claimed beforehand. The SessionStart hook is NOT activated (owner decision).

## 5. What can run in parallel without waste
Reviews and fixes (no CI cost until a push), the preparation of the docs PR, and product development on new branches. Pushes to PRs waiting in the queue are batched: one `main`-merge push per PR, immediately before its own merge turn.
