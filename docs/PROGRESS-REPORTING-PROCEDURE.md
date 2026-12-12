# Mandatory end-of-session progress reporting procedure (adopted 2026-12-11; applies to every session's shutdown)

Purpose: one comparable set of numbers every day, from verifiable sources, so progress is measured by implemented and verified requirements and not by PR counts. Referenced from `docs/SESSION-ROTATION.md` section 3 (shutdown). A pointer from CLAUDE.md needs the owner's explicit instruction (protected file; not added here). The procedure changes no gate and no approval rule.

## 1. When and by whom
The lead performs it during the graceful shutdown (before `drain` completes the handover), after the final merges and before `ready`. It takes about 15 minutes of reads; no new analysis. Output: (a) one new row in `docs/PROGRESS-HISTORY.md`, (b) the report below (replaces the dated section of `docs/PROGRESS-REPORT-<date>.md` or a new dated file for a new day), (c) the handover references both. Never skip the day: if the session ended early, write the row from GitHub with `n/r` where not evidenced.

## 2. Fixed metric definitions (do not redefine; add new metrics only by editing this file with a dated note)
| Id | Metric | Definition | Source command |
|---|---|---|---|
| M1 | Phase classes | Each of the 55 phases of `docs/ROADMAP-BASELINE-55.md` once, in its highest maturity class: F fully implemented and activated; P partially implemented and partly activated; MI merged to main but inactive; RU reviewed and unmerged (branch only, independently reviewed); B blocked (a specific owner/evidence decision is missing and no code exists); U unstarted. Counts sum to 55. | `git fetch`; `gh api repos/salem2020s/hasm/pulls?state=closed` and `git log origin/main`; branch heads; `docs/review-records`; ROADMAP rows (regenerate from `tools/roadmap/phases.js`) |
| M2 | Phase-level completion | F / 55 (percent, one decimal). The only headline percentage. | M1 |
| M3 | Slice completion per phase | merged slices / (merged + remaining midpoint) from the phase plan; report the plan source; "est." when the denominator is an analogy; also the reviewed-unmerged count. Never effort-weighted unless stated. | phase plans, `docs/ROADMAP-AUDIT-3.16-3.27-2026-12-10.md` section 4 |
| M4 | PRs merged | count of PRs with `merged_at` on the UTC date; context only, never a progress claim. | `gh api --paginate 'repos/salem2020s/hasm/pulls?state=closed&per_page=100' --jq` |
| M5 | Slice-level items merged / reviewed-unmerged | items named in merged PR bodies and branch notes; list the PR numbers; mark "lead's reading" unless counted per PR. | PR bodies, batch notes |
| M6 | Migrations | highest system and company number on `origin/main`; owner authorizations open (exact SQL pending), authorized-not-integrated. | `ls src/backend/Hasm.Infrastructure/{System,Company}Database/Migrations`, `docs/MIGRATION-AUTHORIZATION-INDEX-*.md` |
| M7 | Owner blockers | open owner decisions and protected-change requests, each once. | `node scripts/ops/hasm-query.js owner-open`, INTEGRATION-STATUS register |
| M8 | CI | hosted push-check state of each main head merged today (success/skipped/failed/pending counts); batch PR cycles; local-ci results of each batch. | `gh api repos/salem2020s/hasm/commits/<sha>/check-runs?per_page=100` |
| M9 | Efficiency | hosted CI cycles, waiting time, tokens: report only if measured; otherwise the literal text "NOT MEASURED". No saving claims without a baseline. | `docs/WORKFLOW-METRICS.md` |
| M10 | Forecast | four milestones: code completeness, functional activation, RC1, production Release 1, each optimistic/expected/conservative with assumptions and blocking owner decisions; refresh only when M1/M3 changed materially, otherwise state "unchanged". | the previous report |
Definitions of the milestones: code completeness = every Release 1 slice coded, independently reviewed and merged (gates may be off); functional activation = gates opened where decisions and accounting evidence permit; RC1 = functionally complete with automated suites and 5.1 results green and ready for structured owner testing; production Release 1 = 5.2 independent security review, 5.3 acceptance, licensing service deployed, native evidence and the owner's release decision (owner-reserved).

## 3. Rules
1. Verified state only: `git fetch` and `gh api` REST (GraphQL is blocked); trust GitHub over any document. Unverified or stale items are written NOT VERIFIED; unmeasured items NOT MEASURED; unreconstructed history `n/r`.
2. The denominator is 55 and fixed. A new feature attaches to an existing phase as a sub-track (as the Notification Center did) and adds no phase.
3. Merged is never activated; a PR count never equals phase completion; local-only results never replace hosted CI and are labelled local.
4. Keep source, browser, real-backend and native evidence separate; never claim native acceptance without native evidence.
5. Reporting never changes classification rules retroactively; a changed rule is recorded with a dated note and both old and new numbers.
6. Do not edit protected files in the course of reporting.

## 4. Report template (copy; fill every field)
```
# HASM progress report <date> (lead; evidence: origin/main <sha>, REST at <time UTC>)
1. Headline table: classes F/P/MI/RU/B/U at start and end (sum 55); M2 percent; phases that changed class today with reason.
2. Per-phase table (55 rows or the changed rows plus the unchanged summary): start class, current class, done, remaining, impl % (est.), activation, blockers, next.
3. Merged today: PR number, UTC time, merge SHA, content, size (GitHub fields); legacy vs batch; post-merge main CI per head (counts).
4. Reviewed-unmerged / in progress: branch @ head, review record, what is missing before a PR.
5. Migrations (M6), owner blockers (M7), protected requests.
6. Workflow comparison: today vs previous days (PRs, slice items with source, hosted cycles, local validation durations); statement on efficiency (measured or NOT MEASURED).
7. Forecast table (M10) or "unchanged since <date>".
8. Uncertainties, NOT VERIFIED, NOT MEASURED.
9. History row appended to docs/PROGRESS-HISTORY.md (yes/no, with the row).
```
## 5. Maintenance
`tools/roadmap/phases.js` states are updated in the same pull request as the report (regenerate with `node tools/roadmap/generate.js`; `--check` must pass). The next free column or metric is added here first, then to PROGRESS-HISTORY.

## 6. Naming: delivery batch versus phase (owner request 2026-12-12)
A batch is a delivery container (one consolidated pull request), NOT a phase and not a unit of progress. The batch number is a sequence counter only. From 2026-12-12 every batch is reported by date and content, e.g. `2026-12-12 delivery 2: statement parsers, 4.6 support bundle, NC follow-ups (PR 752)`, always followed by the phases and slices it touches and their effect on the phase classes. Progress is stated only through phase classes (M1/M2), never through batch or PR counts. Older reports keep their historical "Batch N" labels; the mapping below is authoritative.

| Historical label | Merged | PR | Content (phases touched) |
|---|---|---|---|
| Batch 1-2 | 2026-12-11 | 740, 742 | foundations, docs/tooling |
| Batch 3 | 2026-12-11 | 745 | system 0046-0048, company 0067-0071, protected patches |
| Batch 4 | 2026-12-11 | 746 | licensing inert, DR token, hardening 1+2 |
| Batch 5 | 2026-12-11 | 749 | Notification Center S1-S3, 3.27 drafts, L4a licensing (inert), DataMigration |
| Batch 6 | 2026-12-12 | 750 | 3.15 S6-S10 pure components |
| Batch 7 | 2026-12-12 (merge c8e69ec0) | 752 | 3.20(c) parsers, 4.6 S2/S5/S7, NC follow-ups, CORS ETag |
| UI consolidation | 2026-12-12 (merge 9c9b876d) | 753 | NC-S5/S6 UI, D1, routine import wizard, workspace header |
