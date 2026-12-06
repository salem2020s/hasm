# Token efficiency and workflow automation: audit, plan and baseline (owner instruction 2026-12-04)

Status: PHASE 1 implemented in this PR (skills + read-only scripts). Phases 2-4 are PROPOSALS. Nothing here weakens a gate. `CLAUDE.md`, `tools/verify/**`, workflows and rulesets are untouched (`CLAUDE.md` and the CI tooling are owner-protected; the CI-gate remediation PR owns that area).

## 1. Audit (measured facts, 2026-12-04)
- There was NO `.claude/` directory: no skills, agents, hooks or commands. Every recurring procedure was re-derived by the model each time.
- Always-loaded context: `CLAUDE.md` = 27,149 bytes (about 7k tokens, estimate at 4 bytes/token). It repeats several policies in overlapping sections (merge policy, autonomy, efficiency).
- Large documents that sessions re-read: `docs/DECISIONS.md` 634 KB, `docs/INTEGRATION-STATUS.md` 239 KB, `docs/ROADMAP.md` 79 KB, `docs/AUTONOMOUS-PROGRESS.md` 66 KB, `docs/RESTART-HANDOFF.md` 60 KB, `docs/SESSION-ROTATION.md` 35 KB. Reading one of them whole costs roughly 15k tokens (60 KB) to 150k+ tokens (634 KB) at about 4 bytes per token (estimate, not measured). Handover and merge procedures need only a few rows of each.
- Existing deterministic tools reused, not duplicated: `scripts/session/session-lock.sh`, `disk-guard.sh`, `deadlines.py`; `tools/verify/*` (verify-head, check-docs, check-qa, check-review-record, scan-secrets, ci-guard); `tools/roadmap/generate.js`; `scripts/test-pg/run-isolated.sh`.
- Repeated avoidable work observed in this session: (a) re-probing PR heads, check-runs and `main` runs by hand before every merge; (b) re-analysing CI events of superseded heads (cancelled `postgres-integration` gate step); (c) repeated watchdog turns that reprobe the same state; (d) re-explaining the merge/review pattern in every agent brief; (e) classification of "which checks are needed" by reading diffs.
- Measured agent usage (subagent usage lines, this session; tokens as reported): authors 60k-160k, independent reviews 65k-265k, gate audit 149k, roadmap reconciliation 241k. These are per-task totals, not per-workflow baselines.

## 2. Phase 1 (this PR): skills and read-only scripts
- Skills (short, point to canonical docs, no duplicated rules): `hasm-session-resume`, `hasm-next-task`, `hasm-pr-review-merge`, `hasm-ci-diagnose`.
- `scripts/ops/pr-status.sh <pr>`: exact-head check summary as one JSON line (exit 0 clean, 1 pending/failed/none, 2 evidence missing = fail closed). INFORMATIONAL: it is not the merge gate; `verify-head.js` and the independent review remain mandatory.
- `scripts/ops/classify-changes.sh [ref] [base]`: changed-file risk classification (renames counted under both paths), flags protected paths and whether the comprehensive-check rule of CLAUDE.md applies.
- `scripts/ops/session-brief.sh <session-id>`: lock owner, `main` head and push runs, every open PR summary, disk, in one call.
- Scripts only read; they never write, merge, push or change state; failures are not swallowed.

## 3. Deferred phases (proposals, each its own reviewed PR)
- Phase 2: shrink always-loaded context by moving rarely needed procedures from `CLAUDE.md` into skills. Needs the owner's explicit authorization (protected file) and must not weaken any safeguard: list candidate sections first, owner approves.
- Phase 3: more deterministic helpers: review-record completeness (extend `check-review-record.js`; `tools/verify` is protected and needs the owner's explicit instruction, which the CI-gate work currently owns), roadmap status query over `tools/roadmap` (CODEOWNERS-reviewed), agent-capacity reporter (not scriptable from the shell: agents are session-internal, keep in `hasm-next-task`), test-result summarizer for `.trx` (read-only).
- Phase 4: compact handover (one structured state file instead of prose appends to 60 KB and 240 KB documents). Requires the handover owner documents to be updated in `docs/SESSION-ROTATION.md`.

## 4. Hooks evaluation (NOT adopted yet)
Candidate command hooks: SessionStart (print `session-brief.sh`), PreCompact (print the open-work summary), SubagentStop/Stop (nothing: reports already arrive as messages). Cloud compatibility is UNVERIFIED: this PR did not add `.claude/settings.json` hooks, because an unverified hook can inject context on every event (token cost) or fail every session. Verification plan: add ONE SessionStart hook in a scratch branch, confirm in a fresh cloud session that it runs, is bounded (<2 s, <60 lines of output) and silent on error, then propose it.

## 5. Model allocation (unchanged policy, made explicit)
Deterministic script first; Haiku only for low-risk classification/summaries (none adopted yet; no safe candidate measured); Sonnet for implementation and coordination; Opus only for genuinely complex accounting/security/architecture reviews (D-466; routine independent reviews use Sonnet). No review is downgraded. The agent cap is respected: this work added no agents.

## 6. Reporting and monitoring
Prefer PR event subscriptions (already event-driven) over polling; ignore events whose `head_sha` is not the PR's current head (see `hasm-ci-diagnose`); watchdog turns stay silent when `session-brief.sh` output is unchanged.

## 7. Measurement
Baseline (above) is measured only for document sizes, file counts and per-agent token totals. Not measured: total session tokens, context size over time, model/tool call counts, repeated reads (no usage export is available to the shell). To measure the effect: record, for the next sessions, tokens per independently accepted PR from the subagent usage lines, and the count of manual probes avoided (each `session-brief.sh` call replaces about 8-12 separate API calls: estimate, not a saving claim). No percentage savings are claimed.

## 8. Safety
Skills and scripts are security-sensitive: they sit under `.claude/` and `scripts/ops/`, are reviewed like code, contain no secrets, never merge/push, and never override the canonical rules (they cite them).
