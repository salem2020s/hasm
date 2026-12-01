# Independent review record

* **Pull request:** #354 (docs/ci-a1-measurement, docs/CI-BASELINE.md section 12.5: A1 record-only reuse measured), round 2 (delta confirmation after merging main and fixing L1-L5 of round 1)
* **Head SHA reviewed (full 40 characters):** a62a0d5c55ccbd704fb0a41fa6497cb5f3cf2444
* **Reviewer context:** separate agent (Claude, Anthropic Opus family, claude-opus-5-5), own detached worktree under the scratchpad, not the author's context. Prompt: confirm the L1-L5 fixes of round 1 (2c1d4522), re-derive at least five numbers from the jobs API, check that the merge of main kept section 12.6 intact (diff against origin/main only in 12.5), run check-docs, main's hardened guard without CI_CHANGE_APPROVED and verify-head.
* **Scope read:** full diff origin/main (ec303eb4)...a62a0d5c: docs/CI-BASELINE.md (+24/-3: one label sentence in 12.2 and section 12.5) and docs/review-records/PR-354-review-1.md (new).
* **Checks run (commands and results):**
  * `gh api repos/salem2020s/hasm/actions/runs/<id>/jobs` for 46654234505, 46657502375, 46658038265, 46658632077, 46674689650, mapped by job name: full run shards 1..4 = 563, 951, 561, 858 s, aggregator 101, build 174 (17/15 steps, none skipped); record-only 1 = 27, 31, 33, 36 / 10; record-only 2 = 27, 26, 24, 34 / 7; record-only 3 = 33, 31, 26, 34 / 11; every record-only shard 9 of 16 skipped, aggregator 8 of 14 skipped. PR 350 run 46674689650 (head 017cd6d0): shards 26, 36, 24, 25 s (9 of 16 skipped), aggregator 19 s (8 of 14), build 210 s, sum 340 s = 5.7 runner minutes. All match the document.
  * origin/main is an ancestor of the head; `diff` of section 12.6 to end of file between origin/main and the head: identical. The only change outside 12.5 is the 12.2 "Before" label sentence (median of 56 runs, single job sample), which is the L5 fix and is correct.
  * `node tools/verify/check-docs.js`: passed. main's `tools/verify/ci-guard.js --base origin/main` with CI_CHANGE_APPROVED unset: "no weakening of verification found".
  * main's `node tools/verify/verify-head.js --pr 354 --expect-sha a62a0d5c...`: first run "dependency-scan: still in_progress" (CI was running), re-run later: "All required checks are green on a62a0d5".
  * `gh api repos/salem2020s/hasm/pulls/354`: mergeable=true.
* **Findings:** 0 Critical, 0 High, 0 Medium, 0 Low new. L1-L5 of round 1 are all fixed as described in the resolution section.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** the `record-reuse: reuse=true` log lines (inferred from step conclusions, as the document states).
* **Merge condition:** exact-head gates on a62a0d5c (all green at review time); any new commit repeats them.
* **Verdict:** approve
