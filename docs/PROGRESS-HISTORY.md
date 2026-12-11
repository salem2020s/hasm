# HASM progress history (one row per day; consistent metrics; definitions in docs/PROGRESS-REPORTING-PROCEDURE.md)

Rule: append exactly one row per calendar day (UTC date of merges) at the end-of-session report; never edit an old row except to correct an error (add a note, keep the original). Unknown values are written `n/r` (not reconstructed) or `NM` (not measured), never guessed. The 55-phase denominator is fixed (`docs/ROADMAP-BASELINE-55.md`). Forecasts are in the daily report, not here.

## Table A: daily series
Columns: Date | Workflow | main at end of day | PRs merged to main | of which phase-tagged (proxy) | Phases fully activated (cumulative, of 55) | Classes at end (F/P/MI/RU/B/U) | Slice-level items merged | Reviewed-unmerged items at end | Migrations on main at end (system/company) | Open owner authorizations (SQL) | Hosted CI cycles | Tokens
| Date | Workflow | main (end) | PRs merged | Phase-tagged (proxy) | Fully activated (cum.) | Classes F/P/MI/RU/B/U | Slice items merged | Reviewed-unmerged | Migrations sys/co | Owner SQL auth open | Hosted CI cycles | Tokens |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 2026-11-08 to 11-15 | old (per-task PR) | n/r | 4+5+2+5+4+12 = 32 (11-08, 09, 11, 13, 14, 15) | n/r | 13 (3.1A-3.6, last PR 27 on 11-15) | n/r | n/r | n/r | n/r | n/r | NM | NM |
| 2026-11-16 to 11-17 | old | n/r | 9+5 = 14 | n/r | 20 (3.7A-D, 3.8A, 3.8B, 3.9A merged by 11-17: PRs 31, 33, 35, 37, 40, 42-45, 46) | n/r | n/r | n/r | n/r | n/r | NM | NM |
| 2026-11-20 | old | n/r | 24 | n/r | 24 (3.9B, 3.9C, 3.10, 3.11 core PRs 54, 56, 63, 64, 75 merged) | n/r | n/r | n/r | n/r | n/r | NM | NM |
| 2026-11-18 to 11-30 (other days) | old | n/r | 2+112+28+24+3+5+37+47 on 11-18, 21, 22, 23, 24, 28, 29, 30 (=258) | n/r | 24 | n/r | n/r | n/r | n/r | n/r | NM | NM |
| 2026-12-01 | old | n/r | 32 | 10 | 24 | n/r | n/r | n/r | n/r | n/r | NM | NM |
| 2026-12-02 | old | n/r | 46 | 8 | 24 | n/r | n/r | n/r | n/r | n/r | NM | NM |
| 2026-12-03 | old | n/r | 45 | 6 | 24 | n/r | n/r | n/r | n/r | n/r | NM | NM |
| 2026-12-04 | old | e6f42037 (PR 494, from AUTONOMOUS-PROGRESS) | 36 | 5 | 24 | n/r | n/r | n/r | n/r | n/r | NM | NM |
| 2026-12-05 | old | n/r | 37 | 4 | 24 | n/r | n/r | n/r | n/r | n/r | NM | NM |
| 2026-12-06 | old | n/r | 39 | 3 | 24 | n/r | n/r | n/r | n/r | n/r | NM | NM |
| 2026-12-07 | old | n/r | 32 | 8 | 24 | n/r | n/r | n/r | n/r | n/r | NM | NM |
| 2026-12-08 | old | n/r | 30 | 15 | 24 | n/r | n/r | n/r | n/r | n/r | NM | NM |
| 2026-12-09 | old | c9cfdc37 (PR 643, per handoff) | 43 | 12 | 24 | n/r | n/r | n/r | n/r | n/r | NM | NM |
| 2026-12-10 | old until about 19:30 UTC, then Local-First | n/r (5cb22548 is the 12-11 merge) | 44 | 21 | 24 | 24/9/12/6/1/3 at the baseline reading (taken at the start of 12-11) | audit: 59 merged slices in 3.13-3.27 cumulative at 12-10 (audit estimate); per-day n/r | about 28 000 lines on about 20 branches (not slices) | sys 0045 / co 0066 | 0 authorized; 12 presented later | NM (about one per PR) | NM |
| 2026-12-11 | Local-First batches (PRs 740, 742, 743, 744, 745, 746, 747) plus legacy queue 732, 736 | e3b76290 | 9 (UTC; 7 batch/docs/UI, 2 legacy) | 3 (732, 736, 740 tagged; batches are mixed) | 24 (unchanged) | 24/10/16/2/0/3 | about 30 (lead's reading: Batch 1 about 12, Batch 3 about 8, Batch 4 about 8, plus PA-2, PA-5; UI-MOD-BATCH-1 31 UI items not counted as slices) | about 14 (batch 5: NC S1-S3, 3.27 M1, L4a; batch 6: 3.15 S6-S10; SQL branches 0072-0075 not counted) | sys 0048 / co 0071 (from 0045 / 0066) | 2 (0072 rev8, 0074 rev5) | 7 batch PRs with one cycle each plus merge-gate reruns; per-run counts NM | NM |

## Table B: reading rules and limits of the reconstruction
- Source: GitHub REST `repos/salem2020s/hasm/pulls?state=closed` (721 merged of 735 closed PRs at the time of writing; `merged_at` UTC date). The local clone is shallow (first-parent history starts 2026-12-07), so `git log` cannot be used for older days; the PR list is the only complete source. Local-time first-parent counts differ by a few PRs near midnight (for example 47 vs 44 for 12-10 in the Vienna time zone).
- "Phase-tagged (proxy)" counts merged PRs whose branch or title names a phase id (regular expression); the rest are UI (Codex/ChatGPT), docs, tests, CI, security or unattributed. It is a proxy, not slice completion; misclassification is possible in both directions. The 2026-12-10 audit sentence "roughly 8 to 15 merged PRs per day" does not match GitHub (43-44); the GitHub count is used here.
- PR counts are never phase completion: no phase changed to fully activated between 2026-11-20 and 2026-12-11. Day-by-day class counts for 12-01..12-10 were not recorded at the time and are not reconstructed (n/r); only the 12-11 start and end readings are evidenced. The 2026-11 milestone dates are the merge dates of the core PRs named in ROADMAP "Delivered"/phase rows; later follow-up PRs of the same phases are not tracked here.
- Slice-level numbers before 12-11 exist only as the audit snapshot (59 merged slices in 3.13-3.27 on 2026-12-10, estimate) and the audit's own estimate of 4-8 phase-slice PRs per day; they are not per-day measurements. The 12-11 slice count is the lead's reading (see the report) and includes work produced since about 19:30 UTC on 12-10.
- Old versus new workflow: December 4 to 10 (7 days) merged 36, 37, 39, 32, 30, 43, 44 PRs (mean about 37) with one hosted CI cycle per PR; 12-11 merged 9 PRs of which 7 were batch/docs/UI PRs of 150 files on average. Equating "fewer PRs" with "less progress" or "more lines" with "more progress" is invalid: the new workflow moved 4 phases from branch to main and recorded about 14 reviewed-unmerged items but did not change phase-level activation. Token use, CI minutes and waiting time are NOT MEASURED in either regime, so no saving is claimed.
