# Independent review record

* **Pull request:** #354 (docs/ci-a1-measurement, docs/CI-BASELINE.md section 12.5: A1 record-only reuse measured), round 1
* **Head SHA reviewed (full 40 characters):** 2c1d4522294272646826c8f90183f4ea9291c37e
* **Reviewer context:** separate agent (Claude, Anthropic Opus family, claude-opus-5-5), own detached worktree under the scratchpad, not the author's context. Prompt: verify every number of the 12.5 measurement tables and the before/after summary against the hosted job data (wall-clock = max(job completed) - min(job started); runner minutes = sum of job durations), flag wrong, irreproducible or overstated figures and check the honesty of the sample caveat; docs-only guard and check-docs.
* **Scope read:** full diff origin/main...2c1d4522 (docs/CI-BASELINE.md only, +19/-2, section 12.5); context sections 5, 12.1, 12.2 of the same file.
* **Checks run (commands and results):**
  * `gh api repos/salem2020s/hasm/pulls/352` and `/files`, `/commits`: closed, never merged, draft, branch measure/a1-record-only, base ec3841fb; files = tests/MEASUREMENT-A1.txt + 3 review-record files; commits 31dd03bc (parent ec3841fb) then 23dacc48, 7b350af0, 257ae689 (each `docs(review)`). Registry title at 31dd03bc: 2159 tests. Method paragraph confirmed.
  * `gh api repos/salem2020s/hasm/actions/runs/<id>` and `/jobs` for 46654234505, 46657502375, 46658038265, 46658632077 (all Backend, pull_request, success, heads as cited). Recomputed:
    * full 31dd03bc: jobs build 174, shards (API order 4,3,1,2) 858, 561, 563, 951, aggregator 101; sum 3208 s = 53.5 min; jobs max-min 17.93 min; run created->updated 18.0 min. All shard/aggregator steps success (17/15).
    * rec 1: 154; 36, 31, 27, 33; 10; sum 291 s (4.85 min); jobs max-min 2.57 min; run 2.65 min.
    * rec 2: 176; 24, 27, 34, 26 (API order 3,1,4,2); 7; sum 294 s; jobs max-min 2.93; run 3.02.
    * rec 3: 164; 33, 34, 26, 31; 11; sum 299 s; jobs max-min 2.73; run 2.78.
    * record-only shard jobs have 16 steps (7 success, 9 skipped), aggregator 14 steps (6 success, 8 skipped).
  * Summary arithmetic: 28 -> 18.0 = -35.7% (about 36%: ok); 53.5/29.5 = 1.81x (ok); 9.35-15.85 min, 951/561 = 1.70x (ok); medians 2.78 min / 294 s = 4.9 min (ok); 18.0/2.8 = 6.4x, 53.5/4.9 = 10.9x (ok); backend-build-test median 164 s = 2.7 min (ok); 37% from section 5 (37 of 100) ok; 28 min / 29.5 / 27 min / 1968 match 12.1-12.2.
  * Representativeness of the full-run figure, other sharded full Backend runs: 6aedd296 (46632894085) 18.30 min / 56.5 runner min; dd273e09 (46636351741) 17.92 / 52.6; ec3841fb main push (46653970152) 19.07 / 50.4; PR 355 4075771f (46680451045) 18.38 / 54.2; PR 347 0c477330 (46650368908) 19.75 / 64.1. So 6x and 11x hold across 6.4-7.1x and 10.3-13x: not overstated.
  * Extra real reuse evidence (not in the PR): PR 350 head 017cd6d0 (`docs: PR 350 third review record`), run 46674689650: shards 25, 24, 26, 36 s (9 of 16 steps skipped each), aggregator 19 s, backend-build-test 210 s, jobs max-min 3.50 min, 340 s = 5.7 runner min. No reuse in the PR 347 or PR 355 runs found (all full; their heads were code commits).
  * main's (ec303eb4) `tools/verify/ci-guard.js --base origin/main` without CI_CHANGE_APPROVED on a local trial merge of origin/main into the head: "no weakening of verification found"; `tools/verify/check-docs.js` on the trial merge: passed. (At the unmerged head the guard fails only because the branch lacks main's newer registry and golden; artefact of the stale base.)
  * main's `verify-head.js --pr 354 --expect-sha 2c1d4522...` (REST): "All required checks are green on 2c1d452".
  * `gh api repos/salem2020s/hasm/pulls/354`: mergeable=false, mergeable_state=dirty. Trial merge: CONFLICT in docs/CI-BASELINE.md (main added 12.6 "Guard residual limits" right after the old 12.5 plan text). Trial merge aborted; nothing committed or pushed.
* **Findings:** 0 Critical, 0 High, 0 Medium, 5 Low. No figure is wrong beyond rounding/labelling; the sample caveat is honest (3 heads, one throwaway PR, reuse share NOT MEASURED, Frontend/E2E not covered).
  * L1 (process, merge gate 3): PR is CONFLICTING with main (12.6 added by PR 351/355). Resolve by keeping the new 12.5 text and main's 12.6 unchanged; new SHA needs every exact-head gate and a delta confirmation.
  * L2: "Shard jobs (s)" lists the REST job order (full run 858, 561, 563, 951 = shards 4, 3, 1, 2; shard 1..4 = 563, 951, 561, 858). Label as unordered or reorder by shard index.
  * L3: step counts: record-only shard jobs have 16 steps (9 skipped), the aggregator 14 (8 skipped), not "9 of 17" / "8 of 15" (the full-run jobs have 17/15).
  * L4: "Backend wall-clock" is run created->updated (includes queueing: 18.0, 2.65, 3.0, 2.8); job max-min gives 17.93, 2.57, 2.93, 2.73 min. Within 0.1 min; state the method.
  * L5: column header "Before sharding (baseline, 1968 tests, single sample)": the 28 min is the median of 56 successes (12.1); only the job breakdown is a single sample. Optionally add the PR 350 017cd6d0 real-reuse observation above.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** the `record-reuse: reuse=true` log lines (job log download not attempted/blocked; inferred, as the PR states, from step conclusions). Required checks on the post-conflict-resolution SHA (does not exist yet).
* **Merge condition:** merge only after the L1 conflict is resolved and the exact-head gates are repeated on the new SHA.
* **Verdict:** approve

## Resolution (author, validated against reviewed head 2c1d4522294272646826c8f90183f4ea9291c37e)

* **L1 fixed:** origin/main (with 12.6, PRs 351 and 355) merged into the branch; `docs/CI-BASELINE.md` keeps BOTH main's section 12.6 unchanged and the 12.5 measurement (main's superseded "plan" paragraph of 12.5 is replaced by the measurement, as the PR intended). New head requires the exact-head gates and a delta confirmation.
* **L2 fixed:** shard times are listed in shard order 1 to 4 (full run 563, 951, 561, 858).
* **L3 fixed:** record-only heads skip 9 of 16 shard steps and 8 of 14 aggregator steps (the full run has 17 and 15). Re-derived from `gh api .../runs/<id>/jobs`.
* **L4 fixed:** the wall-clock method is stated (created to updated; max job end minus min job start is within 0.1 minute).
* **L5 fixed:** the 28 min is labelled as the median of 56 successful runs (section 12.1); runner minutes and the shard line are one sample. PR 350 run 46674689650 (head 017cd6d0: shards 26, 36, 24, 25 s, aggregator 19 s, about 3.5 min, 340 s = 5.7 runner minutes) is added as real-PR evidence, with the note that PRs 347 and 355 had no reuse runs. Every number was re-derived from the jobs API before writing.
