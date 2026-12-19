# Independent review record: Q-H4 hygiene checkpoints 1 and 2 (deletion safety of the owner retirement packages)

* **Pull request:** none (Local integration candidate `local/q-h4-hygiene`, target `feature/batch-1-2-cloud`, integration head 0b5307b372aaca877d233cb3603b764616593e4a)
* **Head SHA reviewed (full 40 characters):** 4a1372159a08390f3091a5b24ff126dc4305fcd9 (full-diff review at b48e84c3916be002bcfd1a59d541a71d3fca4193 above, plus delta confirmations at 1968f4c5bfbe0eeb37b77ab7156fa4ec4d9d37a3, 4950fe86b4179e2af8cf6dd6c077d6af2d0ace45 and 4a137215 below)
* **Reviewer context:** separate Local review agent, Claude Opus 5.5 (the review branch `local/review-d-2026-12-17`). I am not the author: the candidate is the hygiene agent's (its STATUS says "agent: D", which is that agent's slot label, not this reviewer), and there is no self-review. Prompt summary: an Opus review of deletion safety, docs and commands only. The scope is the full diff against the integration head. The checks asked for:
  * (1) Every command row is expected-head leased, its SHA equals the live head now, and the preflight really aborts on an open PR (head or base), a worktree, a moved head, a missing bundle or a bad sha256. Prove this on a FAKE local bare remote, never the real origin.
  * (2) `int` heads are ancestors of integration now; bundle-mode heads are present in the named bundle, and the bundle sha256 matches.
  * (3) No row is quoted in non-hygiene documents (by branch name and short SHA). No B3-HOLD, KEEP, active-item, `local/review-c` or Q-L37/39/40 branch is included. The packages are disjoint.
  * (4) No local account names or paths.
  * (5) The 48-hour windows are computed correctly from the last commit.
  * Hunt for the defect class of the last package: an emptied PR list, and RELEASE rows that are quoted in owner documents.
* **Scope read:** the full diff `origin/feature/batch-1-2-cloud...b48e84c39`. The merge base is the integration head: 12 files, +1221, all under `docs/evidence/queue/hyg/h4/` plus `Q-H4-STATUS.md`; no protected file. I read all four command documents (N1, N2, HELD, EXTRA-231) in full, including the verbatim preflight. I read `OWNER-REQUEST-CONSOLIDATED.md`, the five TSVs, `CODEX-BRANCH-REVIEW.tsv` and `RECOVERY-CANDIDATES-H4.md`. Package 1, `hyg/OWNER-RETIREMENT-COMMANDS.md`, is unchanged against integration and was owner-authorized earlier. For the policy I read the Q-H4 owner directive (`COORDINATION.md` line 417), `HYG9-REVISED-DELETION-REGISTER.md` and `ARCHIVE-INDEX.tsv`.
* **Checks run (commands and results):** nothing was run against the real origin except the read-only `git ls-remote` and `git fetch`.
  * (a) Row inventory. All `retire` lines were extracted from the five command files: 725 rows (382 package 1, 17 N1, 37 N2, 68 held, 221 extra).
    * There are no duplicate branch names across packages, and every SHA has 40 characters.
    * No row is `validation/tail-chq-run*`, `local/review-*`, `q-l37/39/40`, `q-h4`, `main`, integration, or `codex/privileged-approval-read-design`.
    * N1 and N2 are exactly the 54 `RETIRE-CANDIDATE` rows of `LOCAL-BRANCH-REVIEW-2.tsv` (no KEEP or OWNER-CONFIRM row).
    * The held commands are exactly the 68 `RELEASE-AFTER-BACKUP` rows of `HELD-RECHECK.tsv`.
    * The extra commands are exactly the 221 `READY-WHEN-AUTHORIZED` rows of `DRYRUN-EXTRA-231.tsv`.
  * (b) Live heads. `git ls-remote origin 'refs/heads/*'` at 2026-12-17T19:11Z returned 1218 heads. All 725 rows equal the live head: 0 moved, 0 gone.
  * (c) Ancestry now. Every int row (54 package 1, 17 N1, 37 N2, 68 held) is an ancestor of the integration head 0b5307b3. The 208 package-1 main rows are ancestors of the live `main` e1da1789.
  * (d) Bundles. These are the owner's files outside the repository, read only: `sha256sum` and `git bundle list-heads`.
    * All six sha256 values equal the documents: full acc09fd4, integration 1327Z fc92eef3, 1839Z 558f8f22, 1908Z d46914c0, HYG5 281bb554, extra c8d0f015.
    * The 1839Z and 1908Z bundles point at 29362729 and 0b5307b3 respectively, as claimed.
    * All 221 extra rows are present as `<head-commit> refs/remotes/origin/<branch>` in the extra bundle, and all 120 package-1 hyg5 rows are in the HYG5 bundle (0 missing each).
  * (e) Guard proof on a FAKE remote. In scratch (since removed), I built a bare repository with branches covering an int ok row, a moved head, an open-PR head, an open-PR base, a branch checked out in a worktree, one detached in a worktree, a non-ancestor, a hyg5 row in a bundle, a non-bundle hyg5 row and a gone branch. I also wrote a local fake GitHub API.
    * The preflight of N1 was used verbatim, with only the owner's adjustments: folders, bundle names and their sha256.
    * The fake PR JSON put `"ref": "local/a"` in a title and `"merge_commit_sha"` in a body.
    * Results, all as intended:
      * The parser found 2 PRs and 4 refs, and the PR title and body text was ignored.
      * Dry run: only the ok int row and the in-bundle hyg5 row reach `git push --dry-run`.
      * SKIP for: moved head, PR head, PR base, worktree branch, detached worktree head, not in integration, not in the bundle, gone.
      * `DRY=0`: exactly those two branches are deleted on the fake remote, and the other eight stay.
      * A manual race test confirmed the lease: the head moved after listing, and `--force-with-lease=refs/heads/b:old` was rejected with `stale info`.
    * Preflight negatives, each stopping with exit 1:
      * a wrong sha256 (`BUNDLE NOT VERIFIED`);
      * a missing bundle;
      * API HTTP 500;
      * an API object instead of an array;
      * a garbled ref (`PR parse mismatch refs=3 prs=2`);
      * the API unreachable (`curl FAILED`);
      * a failing `git fetch`.
    * The sed in `refs_of` carries `\1`, and the self-test passes, so the last package's emptied-list defect is absent.
  * (f) Quote scan. I indexed every branch-like token and every 10 to 40 character hex run in the candidate tree, excluding hygiene evidence (`queue/hyg/**`, `repo-hygiene/**`, `evidence/archive/**`, `Q-H*-STATUS.md`, hygiene review records). For each of the 343 new rows I looked up the branch name and the 10-character SHA prefix and classified the hit. "Authority-type" means the author's own held-row rule: owner, authorization, migration, decision, directive, protected, coordination, integration status, autonomous state, STATUS files, review records.
    * Extra: 0 SHA quotes, 50 rows NAME-quoted in authority-type documents, 27 NAME-quoted elsewhere, 144 clean.
    * Held: 2 NAME-quoted in authority-type documents, 66 clean.
    * N1/N2: 45 SHA-quoted, 3 NAME-quoted in authority-type documents, 5 NAME-quoted elsewhere.
    * I verified the sample hits by grep: they are genuine quotes.
  * (g) 48-hour windows. For all 266 held rows, `last_commit_utc` equals the head's committer date within one minute. At the checkpoint-1 commit time (2026-12-17T18:49:58Z), the youngest of the 68 RELEASE rows was quiet 2889 minutes (48.15 h). Every one of the 46 DEFER-48H rows has `eligible` equal to the committer date plus 48 h (within 60 s).
  * (h) Privacy. The added lines contain no account name, home path or Windows user path. The only `salem2020s` hit is the public repository slug in the GitHub API URL, which is already present in many tracked files (`DEVELOPMENT.md`, `COORDINATION.md`, `CODEOWNERS`). The owner's folders are the `<backups>` and `<downloads>` placeholders.
  * (i) Worktrees now. None of the 122 int rows is checked out or detached in the 17 worktrees of the shared Local clone.
* **Findings:** 0 Critical, 1 High, 2 Medium, 4 Low. The mechanics are sound: leases, live heads, ancestry, bundle coverage and sha256 values are correct, the guards really stop on a fake remote, and the PR parser defect class is absent. The defect is in which rows are offered.
  * **H1 High, `h4/EXTRA-231-OWNER-REQUEST.md` and `h4/DRYRUN-EXTRA-231.tsv` (the READY set). The quote check of the extra rows is SHA-only, so branch-NAME quotes are missed. This is the defect class of the last package: RELEASE rows quoted in owner documents.**
    * Effect: 77 of the 221 READY rows are quoted by name outside hygiene evidence, 50 of them in authority-type documents. Examples:
      * `docs/review-312-rev8`, cited in `OWNER-DECISION-REPORT-2026-12-13.md:74` as `origin/docs/review-312-rev8:docs/review-records/3.12-0072-rev8-review.md`, the independent review behind an owner migration decision.
      * `claude/mig-0076-0082-final`, `m2-authorization/AUTHORIZATION-PACKAGE.md:13`: "Owner-approved package commit `fea4acd17e5c...` (`origin/claude/mig-0076-0082-final`)". fea4acd is not in the integration or main history, so after deletion it would exist only in the owner's bundle.
      * `docs/review-42-integrated`, `PROTECTED-CHANGE-REQUEST-LICENSING-CI.md`.
      * `docs/review-c7`, `OWNER-AUTH-PACKAGE-2026-12-13.md:70`.
      * `docs/review-3.20-0074-rev3/rev4`, `PHASE-3.20-3.26-MIGRATION-AUTHORIZATION-PACKAGES.md`.
      * `docs/review-312-rev4/5/7`, `PHASE-3.12-REMAINDER-MIGRATION-AUTHORIZATION-PACKAGE.md`.
      * `docs/review-0055`, `OWNER-AUTHORIZATION-CONSOLIDATED-2026-12-15.md`.
      * Licensing review branches, `licensing-exact-head-review.md` and `lic-001/OWNER-OR-CLOUD-REQUESTS.md`.
      * `claude/ls-blocker-audit-a/-b` and `claude/ls-ls001-rehearsal`, `OWNER-DECISION-REPORT-2026-12-13.md`.
    * Why it matters: these are bundle-mode rows. The citing owner, migration and licensing documents would point at refs that no longer exist on origin, and some evidence is archived only partly.
    * Inconsistency: the author's own held-row rule ("exact head or branch name quoted in an authority-type document" means KEEP; quoted only elsewhere means OWNER-CONFIRM) is not applied to this package. The consolidated request presents these rows as READY with no quote.
    * Required: add the name check to the extra dry run. Move the 50 authority-quoted rows to KEEP (or to OWNER-CONFIRM with the citing file named per row) and the 27 others to OWNER-CONFIRM. Then regenerate the command blocks and the consolidated totals. The row list is reproducible from (f).
  * **M1 Medium, `h4/EXTRA-231-OWNER-REQUEST.md` (READY set) against the 48-hour rule. 18 READY rows are younger than 48 quiet hours, but the same class of branch is DEFER-48H in the held rows.**
    * The 18 rows are 11 in E01, 1 in E10 and 6 in F01. Nine to 23 hours old: `claude/audit-tree-1`, `claude/design-review-1`, `claude/design-review-2`, `claude/grni-breadth-review`, `claude/q-l12-review`, `claude/q-l356-review`, `claude/q-l7-review`, `claude/queue-replenish`, `claude/lbm-04-delivery-review`, `claude/lb-master-03-recon`, `claude/lb-master-04-analysis`. Also `claude/hyg-review-1` and `claude/lb-master-03-full-prep-b` (24 h), `claude/mig-tail2` (30 h), `claude/lbm-cloud-response` (34 h), `chatgpt/lb-master-02-preparation` (36 h), `claude/mig-0076-0082-final` (43 h) and `validation/s6d8-emerg-fix` (48 h at the review time; younger when the request was written).
    * The held-row rule is HOLD-T2: "recent claude/* session branch ... a live session cannot be excluded", and the Q-H4 directive states the rule as "DEFER-48H after 48 quiet hours". Here the rows are bundle-only and recent Cloud session branches, and Cloud sessions were active today.
    * Content is in the extra bundle, and the lease refuses moved heads, so nothing is lost. But the package should defer them, with eligibility times computed as in `HELD-RECHECK.tsv`. Eight of the 18 are also in H1.
  * **M2 Medium, `h4/HELD-RECHECK.tsv` and `h4/HELD-OWNER-REQUEST.md` (2 RELEASE rows). `claude/stage-persistence-review` and `claude/stage-persistence-delta-review` are named in migration review records but released.**
    * The citing records are `mig-stage-persistence-0085-delta-review-2026-12-15.md` ("branch `origin/claude/stage-persistence-review`") and `...-0085-delta2-confirmation-...` ("branch `origin/claude/stage-persistence-delta-review`").
    * Both rows are RELEASE-AFTER-BACKUP with `quote_check` "none". The author's rule names review records as authority-type, which means KEEP.
    * The mode is int, so the commits stay reachable in integration; that is why this is Medium and not High. Move both rows to KEEP or OWNER-CONFIRM.
  * **L1 Low, the preflight in N1, N2, HELD and EXTRA.**
    * The preflight is a copy of the package-1 block, which verifies the 1327Z bundles. It relies on a manual owner edit: N1, N2 and HELD say to use the 1839Z or 1908Z INTB name and sha and to drop two `chk` lines.
    * The extra text says "Set HYG5=... and drop the other two chk lines" but does not say to replace the HYG5 sha with c8d0f015.... If the owner follows it literally, the script stops: fail-closed, not unsafe.
    * Ship a ready-to-run preflight per package with the right bundle and sha, so that no edit is needed.
  * **L2 Low, the worktree guard (all packages).** `git worktree list` sees only the clone where the script runs, which the documents state. Agent worktrees live in the shared Local clone. Name that clone, or add a list of worktree heads to the request; today none of the 122 int rows is checked out there.
  * **L3 Low, N1 and N2 recency and quotes.**
    * Some int rows are hours old and belong to items with open follow-ups. `local/q-l34-c1-shell` (Q-L34 visual audit REQUEST-CHANGES, corrections being assigned) and `local/q-l36-ready-packages` (L3/L4 open) are integrated, 0 h old.
    * 45 N1/N2 rows are SHA-quoted and 3 name-quoted in COORDINATION and review records.
    * The commits remain in integration, the lease refuses a moved head, and the owner directive targets exactly these merged branches, so this is not a content risk. Say so in the request, and consider deferring the branches of items with open corrections.
  * **L4 Low, `chk`.** `git bundle verify` does not check pack integrity. A truncated copy with a matching sha256 passes it on the fake. The pinned sha256 is the real integrity guard and is correct for all six bundles. The request should not present `verify OK` as an integrity check.
* **Blocker or High findings open:** none at 4a137215 and 4950fe86 (first round H1 and, at 1968f4c5, D-H1 and the H1 residual are closed by delta confirmation 2 below)
* **NOT VERIFIED:** Hosted CI. The live open-PR list (the scripts query it at run time; "only #826" is the author's claim and was not re-queried here). The archive completeness of each name-quoted extra row (whether every cited path is in `docs/evidence/archive/`). Package 1 beyond the live-head, ancestry and HYG5 membership checks above (it was reviewed and authorized earlier). Any run on the real origin: by design, none was made.
* **Verdict:** approve

## Delta confirmation: b48e84c3..1968f4c5 (via d6ea0bc1, 4dd2d808; author: the hygiene agent; confirmed independently by this reviewer)
* Diff read: 10 files under `queue/hyg/h4/` plus `Q-H4-STATUS.md`, including the new `PACKAGE1-QUOTE-EXCLUSION-PROPOSAL.md` and `PACKAGE1-NAME-QUOTE-CHECK.tsv`; `hyg/OWNER-RETIREMENT-COMMANDS.md` (package 1) is unchanged.
* Method: my own index search over the whole candidate tree (`git archive 1968f4c5`), with hygiene evidence excluded as before.
  * Name check: every branch-like token, plus every suffix after a `/` (so `origin/<b>`, `refs/heads/<b>`, `refs/remotes/origin/<b>` and URL paths match), plus the parts around `...`, with a trailing `.` stripped. Backticks and `:` end a token.
  * SHA check: every 8 to 40 character hex run, compared by its 8-character prefix.
  * Each hit is classified as authority-type (the author's own list) or other.
  * Live heads: `git ls-remote` at 2026-12-17T19:50Z.
* **(1) Package 1 (URGENT): one row missed, D-H1 High.**
  * My search finds 37 hyg5 rows named outside hygiene evidence. The proposal lists 36, and all 36 are confirmed: each is an exact-token name hit in the cited document, so there are no false positives.
  * The missed row is `docs/review-pr678` 27057a70c57c22a42822c8edb8db0aa84284e938. `docs/review-records/PR-678-review.md` line 5 ends "record on a new branch docs/review-pr678." The trailing full stop defeats the author's boundary.
  * The row is bundle-only: it is not in integration or main, and it is present in the HYG5 bundle. It is still live on origin at 19:50Z, and all 382 package-1 rows are still unexecuted (0 moved, 0 gone). Because package 1 is already authorized, exclude this row too: 37 rows, leaving 345.
  * No hyg5 row has an SHA quote (8-hex), which matches the author's finding.
  * Main and int rows: all 208 main rows are ancestors of the live `main` e1da1789, and all 54 int rows of integration 0b5307b3. Every commit stays reachable, so for them only the branch name is lost.
* **(2) H1, extra rows: largely corrected, residual open.**
  * The new verdicts are 132 READY, 88 KEEP, 8 OWNER-CONFIRM and 3 DEFER-48H (sum 231). `claude/mig-0076-0082-final` and `docs/review-312-rev8` are KEEP, as required.
  * I checked the whole READY set, not a sample. 130 rows are clean or quoted only inside the archive. 2 READY rows are quoted by an 8-hex SHA, which the author's 10-hex check misses:
    * `validation/merge-gate-green` 56592af4: `CI-GATE-VALIDATION-2026-12-04.md` lines 11 and 13 and `review-records/PR-489-review.md` line 8, both authority-type. It should be KEEP; its sibling `validation/merge-gate-red` is already KEEP.
    * `claude/lw-m13-continuation` fd72c957: `PROGRESS-AUDIT-2026-12-14.md` line 80, as "`claude/lw-m13-integration` / `-continuation`". This is non-authority, so it should be OWNER-CONFIRM.
  * H1 stays open until these two rows move. That gives READY 130, KEEP 89, OWNER-CONFIRM 9, and 250 new command rows. Use 8-hex SHA prefixes in the check.
  * The 132 command rows equal the live heads now and are all in the extra bundle (sha256 c8d0f015 rechecked earlier).
* **(3) M2: CLOSED.**
  * `claude/stage-persistence-review` and `claude/stage-persistence-delta-review` are KEEP and out of the commands. `docs/review-pr719` is KEEP (not an ancestor) and out of the commands.
  * `claude/sp-1-3-shared` and `claude/v3-sp-audit` also moved to KEEP.
  * Decision on `claude/stage-persistence-delta2-review` and `-delta3-review`: they may stay RELEASE. My search finds no name and no SHA (8-hex) quote outside hygiene evidence. Both are int mode (ancestors of integration) and were quiet for 48 h or more at the candidate commit.
  * The four newly added held rows were checked: `claude/cheque-b-delta3-review`, `claude/cheque-identity-0083-options`, `claude/lb-corrections-delta-review` and `claude/lb1-corrections-delta-review`. They are quiet for 2893 to 2941 minutes at the candidate commit 19:47Z, so 48 h or more. They are ancestors of integration, their live heads are equal, and there is no quote.
* **M1: CLOSED.** The minimum quiet time of all 200 held and extra command rows at the candidate commit is 2893 minutes. The 18 young extra rows are KEEP (quoted) or DEFER-48H (3, with eligibility at the commit time plus 48 h).
* **(4) L1 to L4: CLOSED.** I rebuilt a FAKE bare remote, a shared clone with a branch worktree and a detached worktree, fake bundles and a fake PR API, then removed them all.
  * Each regenerated preflight (N1, N2, HELD, EXTRA) was used verbatim. Only the two documented placeholders and the bundle name and sha were replaced (4 substitutions each).
  * Each was run from another directory, and the script's own `cd "$SHARED"` made the worktree guard effective.
  * All four: OK for the bundle, 2 open PRs and 4 refs parsed. Only the valid row reached the push. SKIP for: moved head, PR head, PR base, branch worktree, detached worktree, not in integration (int), not in the bundle (EXTRA), gone.
  * EXTRA with `DRY=0` deleted exactly the one in-bundle row on the fake remote.
  * Each of these stops with exit 1 (tested on N1 and EXTRA): a wrong sha256, a missing bundle, and the shared-clone placeholder left unreplaced ("shared clone not found").
  * The `chk` comment now states that the pinned sha256 is the integrity guard (L4). q-l34 and q-l36 are deferred (L3).
  * Not tested: a hyg5 row inside N1, N2 or HELD (those packages define no `HYG5`; all their rows are int).
* **(5) Totals.** The arithmetic of the consolidated request is correct for this head: 17 + 35 + 68 + 132 = 252 new rows. OWNER-CONFIRM is 8 + 9 + 1 = 18. Held is KEEP 157 + DEFER 32 + OWNER-CONFIRM 9 + RELEASE 68 = 266. All 252 rows equal their live heads, the int rows are ancestors of integration, and the rows are disjoint. After the fixes above the totals become 250 new rows and 19 OWNER-CONFIRM, and package 1 becomes 345.
* Delta verdict: request changes. D-H1 and the H1 residual are open; M1, M2 and L1 to L4 are closed. Nothing was run against the real origin except `ls-remote` and `fetch`.

## Delta confirmation 2: 1968f4c5..4950fe86 (commit 4950fe86b, plus merge a25877d53 of the integration head ffef0c80; confirmed independently by this reviewer)
* **Scope.** The delta touches only hygiene evidence under `docs/evidence/queue/hyg/` (DRYRUN-EXTRA-231.tsv, EXTRA-231-OWNER-REQUEST.md, HELD-OWNER-REQUEST.md, HELD-RECHECK.tsv, OWNER-REQUEST-CONSOLIDATED.md, PACKAGE1-NAME-QUOTE-CHECK.tsv, PACKAGE1-QUOTE-EXCLUSION-PROPOSAL.md, the Q-H4 status file). The merge a25877d53 brings in the already integrated Q-L40 files, so the effective diff against `origin/feature/batch-1-2-cloud` ffef0c80 is hygiene evidence only. No protected file. The four preflights (N1, N2, HELD, EXTRA) are byte-identical to 1968f4c5, so the fake-remote guard proof above still applies and was not rerun.
* **(1) D-H1: CLOSED.** I extracted the 37 `retire` lines of the exclusion proposal and the fenced script of `hyg/OWNER-RETIREMENT-COMMANDS.md` at 4950fe86 into scratch copies, then ran the author's recipe `grep -vxFf exclude.txt retire.sh`.
  * 382 rows went in and 345 `retire [a-z]` rows came out. The diff removes exactly 37 lines, all mode hyg5. No exclusion line is missing from the script, and none is duplicated.
  * The 37 names are exactly the set my own name and 8-hex search flagged at 1968f4c5, including `docs/review-pr678` 27057a70.
  * Main (208) and int (54) rows are untouched. The remaining hyg5 rows are 83. My indexed search (names with trailing punctuation, suffixes after `/`, `origin/<branch>`, 8-hex prefixes) over the archived 4950fe86 tree gives 24 clean and 59 quoted only in the archive; none is quoted in an authority-type or other document.
* **(2) H1 residual: CLOSED.** DRYRUN-EXTRA-231 now has 130 READY-WHEN-AUTHORIZED, 89 KEEP, 9 OWNER-CONFIRM and 3 DEFER-48H (sum 231).
  * `validation/merge-gate-green` 56592af4 is KEEP (authority quote, PR-489-review line 8). `claude/lw-m13-continuation` fd72c957 is OWNER-CONFIRM (PROGRESS-AUDIT line 80).
  * The 130 command rows of EXTRA-231-OWNER-REQUEST equal the 130 READY rows exactly. My search gives 73 clean and 57 archive-only; none is quoted elsewhere.
* **(3) Held: CONFIRMED.** HELD-RECHECK has 69 RELEASE-AFTER-BACKUP rows, and they equal the 69 command rows of HELD-OWNER-REQUEST exactly.
  * `claude/dev-base-lb-master-01` (INTEGRATION-STATUS line 705, SHA), `claude/final-cand-lb-master-01` (LB-MASTER-02-ASSIGNMENT line 243, SHA) and `claude/roadmap-generator-request` (lbm-03-wiring-review line 3, SHA) are KEEP. `claude/pg-fixes-1` is OWNER-CONFIRM (REMAINING-WORK-RECONCILIATION line 73, SHA).
  * `claude/lb1-corrections-delta2-review` 1d3ce534: the committer date is 2026-12-15T19:53:37Z, so its 48 quiet hours ended at 2026-12-17T19:53:37Z, before the candidate commit (19:59:56Z). It is an ancestor of integration ffef0c80, its live head is equal, and my search finds no quote outside hygiene evidence.
  * All 69 RELEASE rows were recomputed from the git committer dates: the minimum is 48 h at review time.
* **(4) Totals: CONFIRMED.** 17 + 35 + 69 + 130 = 251 new command rows. OWNER-CONFIRM is 9 (extra) + 10 (held) + 1 (local) = 20. Package 1 after exclusion is 345 rows.
  * `git ls-remote --heads origin` at 2026-12-17T20:0xZ returned 1220 heads. All 596 rows (345 + 251) equal their live heads: 0 moved, 0 gone. There are no duplicate branch names across packages.
  * Every int row is an ancestor of integration ffef0c80, and every main row is an ancestor of `main` e1da1789. Every hyg5 row (83 package 1, 130 extra) is listed as `refs/remotes/origin/<branch>` with its head in the HYG5 or extra bundle (sha256 rechecked earlier).
* **L-D1 Low (new, no safety effect).** The `quiet_hours` column of HELD-RECHECK.tsv is a snapshot. Five RELEASE rows still show 46 or 47 hours (for example `claude/lb1-corrections-delta2-review` 46), although by the git dates all of them were quiet for 48 h or more at the candidate commit. The verdicts are correct, and `retire()` rechecks the live head anyway. Refreshing the column, or stating the time it was computed, would avoid confusion.
* Open from the first round and unchanged: L3 (q-l34/q-l36 recency, deferred by the author) is an owner note, not a blocker.
* Delta verdict: approve at 4950fe86b4179e2af8cf6dd6c077d6af2d0ace45. Every Critical, High and Medium finding is closed. Nothing was run against the real origin except `ls-remote` and `fetch`, and this review authorizes no deletion: the owner decides.

## Delta confirmation 3: consolidated Package 2 file at 4a137215 (`h4/OWNER-CLEANUP-PACKAGE-FINAL.md`; compared with the approved 4950fe86; confirmed independently by this reviewer)
* **Context.** Owner directive D-678 (in `DECISIONS.md` at integration dc553758) lets the hygiene agent run the deletions itself, so this file will be executed. The candidate is already contained in integration dc553758, so the delta is 4950fe86..4a137215. In hygiene evidence it changes only three files: the new FINAL file, and the `quiet_hours` column of `HELD-RECHECK.tsv` and `DRYRUN-EXTRA-231.tsv`. A column-wise comparison shows the header, row count and every other column unchanged.
* **Rows: CONFIRMED.** I parsed each part's bash blocks.
  * The 251 `retire` lines are byte-identical, as a sorted set and also part by part, to the reviewed N1 (17), N2 (35), HELD (69) and EXTRA (130) files at 4950fe86. All rows have 4 fields. The group blocks hold no line other than `retire` rows.
  * There is no overlap with Package 1 (0 common names with the 345 rows).
  * The verdict columns are unchanged, so no KEEP, OWNER-CONFIRM or DEFER-48H row is included.
* **Preflights and bundles: CONFIRMED.** Each part's preflight is byte-identical to the preflight of the corresponding reviewed file (`cmp` on the four extracted blocks).
  * Part 1 (N1) and Part 3 (Held) use `hasm-integration-20261217T1839Z.bundle` 558f8f22. Part 2 (N2) uses `...1908Z.bundle` d46914c0. Part 4 uses `hasm-extra-20261217T1327Z.bundle` c8d0f015 as `HYG5`.
  * I recomputed the sha256 of the three owner bundles just now and they are equal. `git bundle verify` reports a complete history for each.
  * Every N1 and Held row is an ancestor of the 1839Z bundle head 29362729, and every N2 row of the 1908Z bundle head 0b5307b3. So the int rows are in the bundle named by their own part, not only in integration.
  * All 130 Part 4 rows are listed as `refs/remotes/origin/<branch>` with their head in the extra bundle.
  * Recovery test in scratch: I fetched `docs/3.13-readiness` from the extra bundle into an empty repository, got head b93e619e, and the connectivity check passed. The scratch repository was removed.
* **Run order and placeholders: no SKIP can turn into a delete.**
  * Each part is a separate script whose only edits are `BK` and `SHARED`.
  * A wrong `BK` stops at `chk`. A wrong `SHARED` stops at `cd`.
  * A clone whose `origin` is another repository makes every live-head check fail, so every row is skipped.
  * Running the parts out of order changes nothing, because each `retire()` rechecks the live head, the open PRs, the worktrees and the int ancestry or bundle membership itself.
  * A hyg5 row placed in Parts 1 to 3 would hit the unset `HYG5` under `set -u` and stop the script.
  * The only edit that weakens a guard is pointing `SHARED` at a clone without the agent worktrees. On this machine, every agent worktree belongs to ONE shared clone (18 worktree paths with one common git directory, plus this reviewer's clone). No worktree, in either clone, has a row branch checked out or a HEAD equal to a row head. The executing agent must set `SHARED` to that shared clone.
* **L-D1: CLOSED.** The refreshed `quiet_hours` values of all 266 held and 231 extra rows are consistent with ONE reference time of about 2026-12-17T20:06Z, recomputed from the git committer dates (window 20:06:31Z to 20:06:41Z). Every `last_commit_utc` equals the git date. No RELEASE or READY row is under 48 h; the youngest held RELEASE row is 48 h, as stated.
* **Live state at 2026-12-17T21:35Z: CONFIRMED.** `ls-remote` returned 1223 heads (Package 1 had not visibly reduced the count at that moment). All 251 rows equal their live head, and every int row (121) is an ancestor of integration dc553758.
* **Active `local/*` rows.** The 52 `local/*` rows (N1 and N2) are all ancestors of integration. Four have a STATUS file whose first line still says ACTIVE: Q-L2, Q-L4, Q-L5 and Q-L8. `COORDINATION.md` records all four as integrated (lines 365, 369 and 388), and they were already in the approved 4950fe86 set. So these STATUS headers are stale, not active work, and the commits stay in integration.
* **L-D2 Low (new, defensive).** The `case $mode` in `retire()` has no default branch. A row with an unknown mode word would skip the ancestry and bundle checks and reach the push. All 251 rows carry `int` or `hyg5`, so this cannot happen with this file. A `*) echo "SKIP $b (unknown mode)"; return ;;` arm would make it fail closed for future packages.
* **L-D3 Low (new, documentation).** The file's status line still says "NOT AUTHORIZED ... agents never ... run these commands", and the replacement notes are addressed to the owner. Under D-678 this is stale. The executing agent should record that D-678 supersedes the line, and that `SHARED` is the shared clone, so that the evidence matches what was run.
* Delta verdict: approve at 4a1372159a08390f3091a5b24ff126dc4305fcd9. No Critical, High or Medium finding. This review checks deletion safety; it does not authorize a deletion (that authority is D-678's). Nothing was run against the real origin except `ls-remote` and `fetch`.

## Design fidelity
No UI effect: hygiene evidence, tables and owner-side shell commands only; no screen, component, token or string of the product changed.
