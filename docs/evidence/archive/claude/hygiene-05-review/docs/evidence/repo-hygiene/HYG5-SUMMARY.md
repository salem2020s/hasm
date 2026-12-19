# HYG5 summary: corrected deletion register (REPOSITORY-HYGIENE-05)

**NOT AUTHORIZED: owner approval required; remote head and reservations to be rechecked immediately before deletion.** Nothing was deleted, no ref changed, no PR opened, no PostgreSQL used. Prepared by the HYG5 agent (Sonnet 5.5) for session_01JFrf3ZBnAJiwKhccGDcYgQ. The HYG5 corrections are NOT yet independently reviewed (RP-18 in HYG5-RECOVERY-PLAN.md).

Basis (all read-only git plumbing and REST GET): `git ls-remote --heads origin` 2026-12-17 = **1,042** branches (1,030 in the HYG2 inventory plus 12 created since: 5 hygiene/recovery/vite branches, `claude/lbm-04-delivery-review`, 5 `local/q-l*`); `origin/main` e1da17897; integration branch `origin/feature/batch-1-2-cloud` 83b31f255 (HYG2 used 0a88a8700, the review 2011de272; ancestry only grows). Inputs: HYG2 inventory/register/retain list/recoverability, the independent review `docs/review-records/hygiene-02-review-2026-12-17.md`, HYG3 and HYG4. Scripts were run from the scratchpad and are not committed (the TSV columns carry the evidence).

## Method (what was recomputed, not copied)
1. Heads: all 621 draft register heads re-compared to `git ls-remote` (621 of 621 equal; moved heads in the repo are only `feature/batch-1-2-cloud`, `feature/session-coordination`, `local/cli-master-04`, none in the register).
2. Integration proof per row: (a) tip ancestor of main, (b) ancestor of the integration branch, (c) the FULL BLOB TEST: `git diff --raw --no-renames merge-base..tip` over every changed path (merge-base against the integration branch, else main); each tip blob must be identical at the SAME path on the integration tip or main; a deleted path must be absent upstream; a blob that exists only at a different path counts as a FAILURE (needs explanation). `git cherry` is not used (it skips merge commits). Merge-commit heads are covered because the net diff is taken, not per-commit patches.
3. Reservation checks: open PRs (REST: only #826, `claude/repo-hygiene-01-archive`), `git -C /home/user/hasm worktree list` (26 worktrees with branches plus detached heads; every register head compared to every worktree HEAD), `docs/COORDINATION.md` section (r) and Cloud claims, the 5 STATUS records on `origin/local/q-l1..q-l5` (`docs/evidence/queue/*-STATUS.md`), `docs/INTEGRATION-STATUS.md`, and the head-SHA scan (L4): 7,582 hex tokens (7-40) from docs/, scripts/, tools/, .github/ and root `*.md` matched by prefix to every head, and all branch names matched as tokens in 2,346 doc/script files.
4. HYG3/HYG4 verdicts applied: a branch with unrecovered implementation, a queue/recovery item, an owner decision pending or an owner-recorded freeze stays in HYG5-RETAIN.tsv.

## Counts
| Quantity | Value |
|---|---|
| Remote branches before (incl. `main`) | 1,042 |
| HYG2 draft register rows | 621 (draft "eligible" 391 after the review's tiering) |
| Rows REMOVED from the draft | 4: `feature/lw-batch1-refresh-base`, `integration/chain-with-security`, `docs/phase-4-1-plan`, `feature/session-rotation-review-test-r2931612124` (new) |
| Rows ADDED from HYG3/HYG4 analyst verdicts (tier T4, held) | 16 |
| HYG5 register rows | **633** (verdict 1: 462, verdict 2: 0, verdict 3: 168, verdict 4: 3) |
| of which ELIGIBLE after owner approval and recheck | **358** (T1 330, T1-B 25, T3-DUPLICATE 3; verdict 1: 238, verdict 3: 120) |
| of which HELD (not executable) | **275**: 18 SHA-pinned unreachable (review M1 17 + `ci/dependency-caching` found by the SHA scan), 9 unreachable rows named in authorization/handover docs, 1 named in COORDINATION (`docs/rm8-ready`), 1 duplicate whose head a detached lead worktree sits on (`claude/final-cand-lb-master-01-reg`), 230 T2-HOLD (recent claude/* session branches, lead release only), 16 T4 (analyst verdicts, no independent review) |
| Retained (HYG5-RETAIN.tsv) | **409** (A 1, B 42, C 28, D 63, E 218, F 57) |
| Remaining if ONLY the 358 eligible rows are deleted | **684** (1,042 - 358) |
| Remaining if also the 230 T2-HOLD are released by the lead | 454 |
| Remaining if also the 29 pin/worktree holds and the 16 T4 are cleared | 409 (= the retain list) |
| Remaining if additionally the 52 integrated name-pattern rows (category F with verdict 1/3) are released | 357 |

Retain categories (HYG5-RETAIN.tsv): A GitHub-protected 1 (`main`; ruleset ProtectMain 27403223 is the only GitHub protection); B owner-reserved/authorization reference 42 (protected-diff branches C-1/C-3/C-4/C-6/C-7, migration-tail source `claude/mig-guard-harden`, FREEZE-MULTI-AGENT/BROKER-DISCONTINUED branches, Local SDK/launcher tooling pending owner decision, COORDINATION/LOCAL/OWNER references, `feature/lw-batch1-refresh-base` as the pinned LW-BATCH1 base); C active agent/worktree/open PR 28; D active unmerged implementation 63 (Q-C2, Q-C4, Q-C5, Q-C9..Q-C12, RP-04, RP-06..RP-12, and unmerged code with no queue item yet); E historical reference retirable after preservation 218 (140 HISTORICAL-EVIDENCE depending on PR 826, docs-only unmerged ACTIVE rows, SUPERSEDED/UNKNOWN doc snapshots, validation/* provenance); F conservative-classification-only 57 (name-pattern holds: they are lead/owner conventions, not GitHub protection, review L1; 52 of them are already integrated and would carry verdict 1/3 if the lead releases the pattern). Only 4 retained branches are reachable solely from the bundle; 340 retained heads exist as a single branch copy (no bundle, not ancestors), so a bundle is needed before any of them is ever retired.

## Corrections to the draft (why rows left or were held)
* H1 `feature/lw-batch1-refresh-base` cf84251c8: passes the blob test but is the exact base SHA of live LW-BATCH1 reservations (COORDINATION, 3 places); not reachable from main/integration. Retained (B).
* H2 `integration/chain-with-security` 85526937e: confirmed wrong. Net diff 93 paths, 29 identical, 64 tip blobs absent from main and integration, protected paths. Retained (D, RP-08).
* M2 `docs/phase-4-1-plan` 3771ffa29: confirmed wrong (2 paths, 0 identical, merge commit hidden from `git cherry`). Retained (D, RP-09).
* **Further wrong FULLY-MERGED row found by HYG5:** `feature/session-rotation-review-test-r2931612124` 9a8c11825: orphan history without a merge base; its only file `LOCK.json` (blob eaebaef5) is on neither main nor integration; the draft text "every non-deleted blob is present in the integration tree" is false. Retained (RP-10). Over all 617 draft FULLY-MERGED rows the recompute found exactly these 3 wrong rows (2 known + this one) and 1 pinned row (H1); 0 other rows fail (216 ancestors of main, 234 ancestors of integration only, 167 blob-identical with 2 of them merge-commit heads, which passed on net content).
* M1: the 17 SHA-pinned unreachable rows named by the review are held, plus `ci/dependency-caching` (head quoted in `docs/AUTONOMOUS-STATE.json`, unreachable). Extension (stricter than the review): 9 further unreachable rows (`docs/review-3.15-s6-draft-2/-3/-4/-6`, `review-5.2-h1-fix-2`, `review-accounting-research`, `review-pr643-3`, `review-pr672`, `review-pr719`) are named in owner authorization or handover documents and recoverable only from the bundle; held until the owner confirms the off-VM bundle is the canonical source of pinned names.
* 120 ELIGIBLE rows are recoverable ONLY from the bundle (verdict 3, not ancestors); 33 are ancestors of the integration branch only (permanent once the batch PR merges as a merge commit; never delete the integration branch before that).
* The 16 T4 rows (HYG4 F5/F6/F10 verdict 1, HYG3 `purchasing-s2-lows`, `validation/merge-gate-red`, `ci/diag-e2e`, `ci/diag-pr`) are not in the bundle (unreachable, not previously candidates): HYG5-BUNDLE-HEADS.txt lists the heads to add. HYG4 itself states per-file equivalence for some of them is path-rename based and tests were not run.

## Before the owner deletes (preconditions, none performed here)
1. Regenerate the bundle so it contains every head of the executed set plus all single-copy retained heads (`cd <clone with all remotes fetched>; git bundle create hyg5-all-heads.bundle --remotes=origin; git bundle verify hyg5-all-heads.bundle; sha256sum`), and keep an off-VM copy (the HYG2 bundle exists only on the Cloud VM, review M3).
2. Save the PR/issue export (HYG5-EXPORT.md).
3. Recheck immediately before each deletion: `git ls-remote` head equals the register head; no open PR; not in `git worktree list`; not named/pinned in COORDINATION (r), STATUS records, INTEGRATION-STATUS or authorization records; head-SHA scan.
4. An independent review of this HYG5 register (RP-18). The proxy refuses branch deletion (documented; HTTP 403 NOT VERIFIED): the owner deletes from the GitHub UI or own credentials.

## Why 15-30 branches is NOT reachable now
After every eligible, held-but-releasable and name-pattern row is released the floor is the retain list minus category E and F-integrated: A 1 + B 42 + C 28 + D 63 + F-other 5 = **139** (E 218 retires only after PR 826 merges and the 38 unarchived evidence rows are copied, which in turn is blocked by the main `dependency-scan` failure and the lockfile PR Q-C13; E is already counted as retired in the 139). Categories B/C/D are active or owner-reserved work (17 of the 63 D rows are one recovery family: the N-6 guard and review branches); they shrink only as Q-C9/Q-C10/Q-C11/Q-C12, the Local items and the batch PR merge and as the owner decides Q-C4 and the Local SDK/launcher branches (about 35 B rows). Reaching 30 would need the owner to authorize releasing owner-reserved and recovery branches, which would contradict the "zero loss of implementation" directive; the honest range after the full plan is about 40-80 branches, not 15-30.

## NOT VERIFIED
Independent review of HYG5; any build/test of recovered code; HTTP status of a deletion attempt; reservations or worktrees on the owner machine (invisible from the Cloud VM); the owner-side deletion procedure; Local worktrees' base SHAs beyond the 5 STATUS records; per-file behaviour of the 16 T4 verdicts; whether `integration/chain-with-security` and `docs/phase-4-1-plan` were superseded (diff review RP-08/RP-09); republishing from a bundle by `git push` (not tested). Tags and releases were not inventoried (HYG2: none exist).

Files: HYG5-DELETION-REGISTER.tsv, HYG5-RETAIN.tsv, HYG5-RECOVERY-PLAN.md, HYG5-EXPORT.md, HYG5-BUNDLE-HEADS.txt, this file.
