---
name: hasm-pr-review-merge
description: Take a HASM PR from Draft to merge: independent review, delta confirmation, exact-head gate verification and merge. Use when a PR opens, a review returns, or CI finishes. Never merges while a gate-integrity freeze is in effect.
---
# PR review and merge
Canonical gates: `CLAUDE.md` "Autonomous merge policy" and "Development efficiency"; `docs/review-records/TEMPLATE.md`; `docs/review-records/CI-GATE-AUDIT-2026-12-04.md`. Check the owner-decision register for a merge freeze FIRST; if one is active, only review, fix and prepare.

1. Independent review: separate Opus agent, FULL diff vs `origin/main`, own worktree, writes `docs/review-records/PR-<n>-review.md`. Critical/High/Medium are fixed by the author, then the SAME reviewer delta-confirms the new head. Lows are fixed or recorded.
2. Before merge (all on the exact 40-hex head): merge `origin/main` into the branch if behind (keep every DECISIONS/tracker row in id order) and let CI rerun; `scripts/ops/pr-status.sh <n>` must show no pending/failed and `behind_main` 0; list the check-runs once (`commits/<sha>/check-runs?per_page=100`) and confirm none required is missing or skipped in place of a run; run `node tools/verify/verify-head.js --pr <n> --expect-sha <full-sha>` from main's copy; `scripts/session/session-lock.sh verify-owner --session <id> --for finish`.
3. Mark ready (`gh api -X POST repos/<r>/pulls/<n>/ccr/ready_for_review`), re-verify, then `gh api -X PUT repos/<r>/pulls/<n>/merge -f merge_method=merge -f sha=<full-sha>`. `postgres-integration` red on a superseded head is the "cancelled" gate step, not a defect: look at the CURRENT head.
4. After merge read the `main` push runs; a failure suspends merging.
5. The never-self-merged list (protected files) needs an explicit owner instruction recorded in the conversation.
