# Independent review record

* **Pull request:** #411
* **Head SHA reviewed (full 40 characters):** 945bd0e2e83925901ca240d6d767bb530620e4c5
* **Reviewer context:** separate agent (Sonnet 5.5), fresh context, not the author's session; prompt: adversarial review of the full docs-only diff, spot-check at least 8 claims against GitHub REST and repo files, check verified/assumed split, protected-file recommendations, unsupported savings, secrets, workflow changes
* **Scope read:** full `git diff origin/main...945bd0e2` (one added file, docs/CI-EFFICIENCY-ASSESSMENT-2026-12-02.md, 94 lines); `.github/workflows/{backend,frontend,desktop,verification}.yml` trigger and concurrency blocks on origin/main
* **Checks run (commands and results):**
  * `session-lock.sh verify-owner ... --for finish` printed OWNER ok.
  * `gh api` (REST only), all CONFIRMED: repo private=false, owner type User, allow_merge_commit true, allow_auto_merge false; branch protection 404; ruleset ProtectMain 27403223 active with deletion, non_fast_forward, pull_request (0 approvals), required_status_checks (the 5 named contexts), strict=false, no merge_queue rule, no bypass actors; run 46969209508 push created 20:58:19, jobs started 21:12:54 (14.6 min wait), updated 21:29:55 (31.6 min); run 46969275978 shard durations 930/772/914/670 s and aggregator after the slowest shard; #379/#391/#392/#400/#403/#404/#405/#407/#409 all merged 2026-12-02 with docs titles; backend runs sample 25 PR + 15 push.
  * Repo: `git grep merge_group origin/main -- .github/workflows` finds nothing (confirmed); backend.yml push trigger has no path filter, PR concurrency cancel-in-progress only for pull_request, matrix shard [1,2,3,4] (confirmed); frontend/desktop/verification push triggers unfiltered (confirmed).
  * Diff touches only the one docs file; no workflow, tools/verify, ruleset or settings change; secret grep found only the words "secret-scan" (a check name), no credentials.
* **Findings:** 1 Medium, 3 Low, no Critical or High:
  * Medium (section 4(4)): "up to about 460 runner min per day ... if half were avoidable" is internally inconsistent: 8 heads x 58 min = about 464 is the whole amount, half is about 230. The figure is also an estimate resting on an unmeasured split (the document admits the split is NOT MEASURED). Resolution: reword to about 230 or label as upper bound; not a blocker for a measurement/options document, to be fixed by the author.
  * Low (section 4(1)): "9 of 27 PRs merged today"; REST shows 40 PRs with merged_at on 2026-12-02 in the first 100 closed PRs, so 27 is not reproduced (the 9 docs PRs are correct). Resolution: correct or state the basis.
  * Low (section 2 heading): "15 Backend runs" conflicts with the stated sample (40 runs; 7 and 8 job-detail runs). Resolution: fix wording.
  * Low: the 33% share of docs-only merges (option 2) and section 4(1) counts were not independently recomputed beyond the 9 docs PRs.
  * Positive: V/A markers are used consistently; every protected-file route (verification.yml, tools/verify weights, required-checks, ruleset, repo transfer) is stated as needing the owner and none is recommended unilaterally; option 2 explicitly cites the CLAUDE.md equivalence condition; queue-merge is declined with reasons; no workflow modified.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** per-run elapsed medians and runner-minute means (only the cited runs were re-derived); TRX durations; merge queue availability for personal accounts (documentation-based, as the document itself states); changed files per main-merge head; GitHub Actions status of the PR (docs-only review, not run by this reviewer).
* **Verdict:** approve

* **Resolution (lead):** Medium fixed (230 runner min/day), Lows 1-2 reworded in the document; Low 3 (33% docs-only share) not recomputed, stated as an estimate in the document. The verdict covers head 945bd0e2e83925901ca240d6d767bb530620e4c5; the later commit changes wording only and adds this record.
