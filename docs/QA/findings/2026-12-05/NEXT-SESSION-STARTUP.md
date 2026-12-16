# Next-session startup brief (written 2026-12-05, end of weekly allowance)

Compact on purpose. Trust GitHub over this text; verify every SHA below before acting. Load detailed documents ONLY when a step needs them.

## 0. Rules that apply immediately
- Concurrency: the six-agent authorization was for 2026-12-05 ONLY; restore the standing policy (max 3 agents incl. lead; Sonnet implements, Opus for critical independent review) per `docs/SESSION-ROTATION.md` section 13.
- The audit is read-only planning: findings are auditor reading, NOT tests; 42 of 45 are unvalidated. Nothing in the audit or this brief is an owner approval.
- Protected files (`CLAUDE.md`, `.github/workflows/**`, `required-checks.json`, `tools/verify/**`, CODEOWNERS) need an explicit owner instruction.
- Do not modify the 2026-12-05 handover; supersede it with a new end-of-session section only.

## 1. Development handover (authoritative state)
- Branch `docs/handover-2026-12-05`, commit `0d3426c0d7e2289c7535cc64664c32826187b7d3` (draft PR 529).
- File `docs/RESTART-HANDOFF.md`, section "END OF SESSION 2026-12-05" (read that section only). Companions updated on the same branch: `docs/AUTONOMOUS-PROGRESS.md`, `docs/AUTONOMOUS-STATE.json`, `docs/INTEGRATION-STATUS.md`.
- Read it with: `git fetch origin docs/handover-2026-12-05 && git show origin/docs/handover-2026-12-05:docs/RESTART-HANDOFF.md`.
- Session lock state at drain: `HANDOVER_READY`. Acquire it normally: `scripts/session/session-lock.sh acquire` (see `docs/SESSION-ROTATION.md`).
- `main` at last check: `3dfb0f15bc244dc202b387bff3e3d8ab585c56a0` (company migration 0053 / system 0044; PostgreSQL test registry 2464). Re-verify main CI is green before merging anything.

## 2. Open PRs (verified via GitHub at brief time; re-check heads with `scripts/ops/pr-status.sh`)
| PR | Branch | Head | Last known status / next action |
|---|---|---|---|
| 526 | feature/r5-refresh-binding-4 | `ae8aa0dd6dc03363eaf6a5596b46e07680877f3e` | independently APPROVED (PR-526-review.md); CI was in progress at drain. Verify green, `verify-head`, merge (merge main in first only if it moved) |
| 525 | feature/r6-german-catalog-2 | `094fbc2f61d04a55baefc18e746016b989d90d7f` | German pilot catalog 2 (unbundled); NOT reviewed: independent full-diff review needed |
| 527 | feature/r6-language-selector | `46509b9f28f9e937bfeabdfdf172edb0af74f597` | device-only Language group (D-438); NOT reviewed |
| 528 | docs/windows-preview-16 | `93d48d78b95a98807647fc3c092cafd4fb6b586c` | docs for run 16; NOT reviewed; also verify run 16 hashes against the job logs |
| 529 | docs/handover-2026-12-05 | `0d3426c0d7e2289c7535cc64664c32826187b7d3` | DRAFT handover pointer; do not merge before the owner/lead decides how handover text reaches main |
- WIP without PR: `feature/phase-3-8c-s1b` head `fc564f3f684c2bdddcafd7d6c356fbc30855de53` (migration company 0054, NOT verified; decision-id collision D-436 -> renumber D-440). Re-verify everything before continuing.

## 3. Audit deliverables (branch `audit/weekly-budget-2026-12-05`; pushed; fetch it, do not merge it into main without a PR)
All under `docs/QA/findings/2026-12-05/`:
- Index and corrected totals: `AUDIT-SUMMARY.md` (45 findings: 2 High / 28 Medium / 15 Low after F-221 was lowered; 26 confirmed defects, 6 suspected, 13 improvements; authoritative corrections in `remediation/CONSOLIDATION.md`).
- Findings (one file each): F-100; F-120 F-121; F-140 F-141 F-142; F-160 F-161 F-162; F-180..F-184; F-200 F-201 F-202; F-220 F-221 F-222; F-240; F-310..F-313; F-330..F-333; F-350..F-352; F-370 F-371; F-390..F-393; F-410..F-416 (`F-<id>-<slug>.md`; `ls docs/QA/findings/2026-12-05/F-*`).
- Validations (reading only): `V-F-120-validation.md`, `V-F-121-validation.md`, `V-F-221-validation.md`.
- Eight remediation documents in `remediation/`: `REMEDIATION-INDEX.md` (start here: finding -> package -> class -> effort), `CONSOLIDATION.md`, `FINANCIAL-INTEGRITY-PLAN.md`, `SECURITY-AND-PERMISSIONS-PLAN.md`, `WINDOWS-ONBOARDING-PLAN.md`, `PERFORMANCE-TESTS-UX-PLAN.md`, `NEXT-SESSION-EXECUTION-PLAN.md`, `OWNER-DECISIONS-REQUIRED.md`.

## 4. Highest-priority actionable tasks (each starts with a FAILING reproduction test = the verification; details in the named plan)
1. Housekeeping first: merge PR 526 when exact-head green; independent review + merge 525, 527, 528 (handover next-session steps 1-3).
2. PKG-SEC-02 (F-371): purchase-order price setter can approve; set `last_edited_by`; no migration; the feature is live. XS-S.
3. PKG-UX-01 (F-160): pinned-command id regex `[a-z0-9.]` rejects hyphens (`quickAccess/model.ts:11`); XS.
4. PKG-FIN-01 (F-330, F-331): closing/opening reversal date rule + service-side default date; company trigger migration 0055 or later (0054 belongs to S1b; allocate in INTEGRATION-STATUS); M. Opus review.
5. PKG-SEC-05 (F-100 incl. stocktake), PKG-WIN-01 (F-410/411/415 docs), PKG-DOC-01 (F-161, F-221 API snippet), PKG-WIN-09 (F-202): all XS.
6. Next: PKG-FIN-02 (F-332), -05a (F-333), -07 (F-351/F-352 diagnostics), -08a (F-310), then -03 (F-312, after FIN-01, never alongside PERF-02), then FIN-04 (F-121/F-350 refusal guard) AFTER S1b.
7. Windows tooling sequence (same files, strictly sequential): PKG-WIN-02 -> -03 -> -04 -> -05 (+ -06).
- Exact order, waves and parallelism/conflict map: `remediation/NEXT-SESSION-EXECUTION-PLAN.md`.

## 5. Recommended initial agent assignments (max 3 incl. lead)
- Lead (session model): lock, state recovery (`hasm-session-resume`), PR 526 merge, review coordination, decisions log.
- Slot 2, `hasm-implementer` (Sonnet): PKG-SEC-02 + PKG-SEC-05, then PKG-UX-01/WIN-09/docs packages (small separate PRs; `git add` specific files only).
- Slot 3, alternate: `hasm-reviewer` (Opus) for PRs 525/527/528 reviews first, then for PKG-FIN-01; implement PKG-FIN-01 with a Sonnet implementer only after the reviewer slot is free.
- Never two agents on the same file: JournalService.cs (FIN-01/06, SEC-01), FiscalYearClosingService.cs (FIN-01/02), ledger SQL (FIN-03 vs PERF-02), scripts/windows-preview/setup-*.ps1 (WIN-02..05).

## 6. Dependencies and pending owner decisions
- Dependencies: 525 on 522 (merged), 527 on 505 (merged), S1b on 515 (merged) + contiguous migration number; FIN-03 after FIN-01; FIN-04 after S1b; WIN-03..05 after WIN-02; any migration number allocated at merge time.
- Owner decisions: ALL OPEN, none approved: `remediation/OWNER-DECISIONS-REQUIRED.md` (OD-FIN-A..G, OD-SoD-1..4, OD-ADM-1, OD-UI-1, OD-PERF-1/2, OD-PROT-1/2, OWNER-WIN-1..4/CI). Plus the older `docs/OWNER-DECISION-PACKAGE-2026-12-05.md` (on main; S4D3 items, OD-8, purchasing/cash presets). Record answers once in `docs/INTEGRATION-STATUS.md`; keep affected behaviour fail-closed; do not re-ask.
- V-10 and V-11 remain HASM 1.0 release blockers (per handover).

## 7. Windows Preview 16 status
- FALLBACK run 15: workflow run 47527161549 (`fe1f7e27...`, 0.0.0-internal.15), artifact expires 2026-12-12T13:56Z.
- REFRESHED run 16: workflow run 47537600763, built from main `3dfb0f15`, 0.0.0-internal.16, installer SHA-256 `4cd6f746290132d64fb22adfb1cae88cddf1343ee640fde5fa6fe8ddfc678571`, backend zip `301cc8d5c52722ee4ffd68dcc57f14b1978b40c6804ef667fb009e0720d70d41`, expires 2026-12-12T15:45:50Z (re-dispatch per `docs/WINDOWS-PREVIEW-FINAL-RUNBOOK.md` if it expires). Hosted smoke 47538101956 (34 PASS) and upgrade rehearsal 47538111976 (25 PASS) green. Download needs the owner signed in to GitHub (session proxy blocks it).
- NOT VERIFIED: native Windows 11 install, elevated deferred-start flow, PostgreSQL 18.6 with TLS, desktop page content, upgrade 15 -> 16.
- Owner install guide: `docs/WINDOWS-PREVIEW-2026-12-05.md` (main). Run-16 doc is in PR 528.
- KNOWN INSTALLATION PROBLEMS (audit F-410..F-416, unvalidated, from reading): execution policy / Mark-of-the-Web not documented (the owner hit this on Preview 16; interim per-process route: `powershell -ExecutionPolicy Bypass -File <script>` or `Unblock-File` on the extracted folder; never a machine-wide policy change); quick start tells the owner to run setup elevated (API would run with the admin token); no prerequisite preflight, half-install not repeatable, no cleanup; API is an unmanaged process (dies on reboot/closed shell, options must be retyped); 7-day test certificate has no renewal mode; runbook treats upgrade exit 5 as failure although the elevated flow ends in exit 5 by design; no user-admin UI (second user via HTTP API sequence in `V-F-221-validation.md`). Fix plan: `remediation/WINDOWS-ONBOARDING-PLAN.md`.

## 8. How to load context efficiently
- Start with `hasm-session-resume` (runs `scripts/ops/session-brief.sh`); do not re-read the handover whole.
- Decisions/roadmap/register lookups: `hasm-query` (`node scripts/ops/hasm-query.js ...`), never load DECISIONS.md / INTEGRATION-STATUS.md / ROADMAP.md whole.
- For one package: read only its section of the matching plan file and the finding file it names, then the cited source lines.
- CI: `hasm-ci-diagnose` (failing step only); results: `test-summary`; PR gates: `hasm-pr-review-merge`; next task: `hasm-next-task`.
- Skills in `.claude/skills/`: hasm-session-resume, hasm-next-task, hasm-ci-diagnose, hasm-pr-review-merge, hasm-query, test-summary. Agents in `.claude/agents/`: `hasm-implementer` (Sonnet, scoped implementation), `hasm-reviewer` (Opus, independent full-diff review; writes `docs/review-records/`).
- Scripts: `scripts/ops/session-brief.sh`, `pr-status.sh`, `classify-changes.sh`, `hasm-query.js`, `test-summary.js`; `node tools/verify/verify-head.js --pr <n> --expect-sha <40hex>` run from main's copy; merge via REST `PUT repos/salem2020s/hasm/pulls/<n>/merge` with `merge_method=merge` and the exact `sha`.

## 9. Known operational traps (from this program)
Fetch before merging main into a branch; mark ready BEFORE the final push; rerun a cancelled merge-gate run ALONE; backend-only PRs skip the frontend `errorCodes` test, so ship AR/EN texts for every new error code in the same PR; add specific files only (never `git add -A`); session-local schedules vanished once (cause unknown), re-create watchdogs and verify they fire.
