<!-- Archived copy of docs/RESTART-HANDOFF.md of PR 738 (branch docs/handover-2026-12-10 @9fd68e8f), previous session 2026-12-10 (main 453f36a). -->
<!-- Superseded by the top handover section of docs/RESTART-HANDOFF.md (2026-12-11). Text below is unchanged history; trust GitHub over it. -->
<!-- Closed unmerged by the owner decision of 2026-12-11; nothing unique is lost. -->
# Restart handoff (lead), end of session 2026-12-10 (main 453f36a)

Status document for resuming autonomous work in a NEW session. It records state only and changes no approved decision. Owner decisions are recorded once in docs/DECISIONS.md and in the owner-decision register of docs/INTEGRATION-STATUS.md. TRUST GITHUB OVER THIS TEXT: every number below was read on 2026-12-10 shortly before the 21:00 Vienna shutdown and the lead re-verifies it at the final push. Older handover sections (2026-11-28 to 2026-12-09) were removed from this file on purpose; they remain in git history (`git log -- docs/RESTART-HANDOFF.md`).

## 1. Main and merged PRs

- **origin/main tip at shutdown: `453f36aa0d0567246b0a4dd43cd6c5da0a10d5b2`** (first 7: `453f36a`; merge of PR 704, 2026-12-10 evening; last verified at the final push with `git fetch` and `git log --first-parent origin/main`). The tip moves as merges land: the lead updates this line at 21:00. Post-merge push CI of the tip: NOT VERIFIED at writing. FIRST ACTION of the next session: `gh api 'repos/salem2020s/hasm/actions/runs?branch=main&event=push'`; a failing push run suspends merges.
- **PostgreSQL registry header on main: 2974 tests** (script sum on the merged tree of PR 704: 506 classes, sum 2974 = header, computed with parseRegistry of tools/verify/ci-guard.js logic). Recompute by script before every registry-bearing merge (section 6).
- **Merged this session (2026-12-10, first-parent merges on main, newest first):** 704, 698, 731, 725, 730, 724, 729, 728, 714, 718, 727, 723, 726, 707, 717, 720, 722, 721, 712, 713, 716, 696, 715, 711, 710, 689, 706, 692, 708, 709, 705, 702, 699, 700, 701, 694, 703, 697, 695 (source: `git log --first-parent --merges --since=2026-12-10T00:00Z origin/main`; titles via `gh pr view`).
- Migrations on main: company 0066 and SYSTEM 0045 (PR 704, sha256 eb1785233d20a0a0888fe821b81818c160c230cf2f7b059fa8c42e15d11aa94d, authorized by the owner and merged) are the latest; next free company number 0067 (not allocated; see section 3); next free system number 0046. Registry rows in docs/INTEGRATION-STATUS.md are authoritative.

## 2. Open pull requests (all Draft; exact heads read through the REST API at writing)

| PR | Head | CI at head (check-runs) | Review (record on branch `docs/review-prN`, file `docs/review-records/PR-N-review.md`; NOT on main) | Blocks merge / next |
|---|---|---|---|---|
| 732 3.14 PA-2 validation (5 tests, registry 9 to 14) | `11f6f33469ed73ebb671927e5e37968f831be403` | 9 success, 8 skipped, 3 failure (`ci-guard`, `guard-selftest`, `merge-gate`) | approve at reviewed head bd3893d0 (record); later head differs: NOT VERIFIED that it covers 11f6f334 | failing ci-guard/guard-selftest: read the failed step logs and fix the root cause (likely stale registry header/count after main moved); registry +5 |
| 733 3.13 O2-1 shape-2 hold-or-run classifier (inert, no migration) | `18b3335442dcb505220d1e421cd13d3df64010e8` (head after the queue merged main into it; reviewed at 249fe212, merge-only delta) | CI NOT VERIFIED at the new head | round 2 approve at 249fe212 | exact-head gates then merge |
| 734 3.15 S5 receipt valuation DESIGN + unauthorized draft (no migration) | `8b142023f87967b37e7857146b5820e3bcff881e` | 6 success, 5 skipped | round 4 delta approve at 8b142023 | DESIGN/draft only: stays Draft; no migration until the owner authorizes the exact SQL (section 3). Header-comment Low (Q-1) noted in the record |
| 735 3.14 PA-1 soft-closed policy (service only) | `455eb9b958d338be7d97a30c107d580958f50a7e` | 11 success, 13 skipped, 5 cancelled (dependency-scan, ci-guard, guard-selftest, secret-scan, docs-traceability), 1 failure (`merge-gate`) | round 2 approve at 455eb9b9 (merge only after main is merged in and exact-head gates repeat) | re-run cancelled checks after merging main; registry +2 |
| 736 3.14 PA-5 approval policy decides the single approval step of cash vouchers and transfers | `56122fef29b1f40d51b39c097d4d929ea56c2aa2` | no check runs at writing (combined status pending) | round 2 approve at 56122fef (H1, M1-M3 closed; N1 Low: cumulative-role semantics) | mergeable_state dirty: needs main merged AFTER 735; registry +8 incl. new counts; owner tier-semantics question (section 4) must be answered before cash approval is ACTIVATED (merge is possible: inert behind D-214) |
| 737 3.13 S4d-8 R1 recovery classifier (inert, no migration) | `fbeadcdc2f7b677953111af3bbcde53d85e258e2` | 18 success, 11 skipped, 1 failure (`merge-gate`) | round 2 approve at fbeadcdc | mergeable_state behind: merge main, repeat gates |
| 719 owner registry authorizations (docs) for PRs 714, 717, 718 | `50f3a575bf9f6b6772f006cdd8ac2fa50013935f` | 6 success, 5 skipped | approve (record on docs/review-pr719) | mergeable_state dirty: merge main (register conflict: keep both sides) |

The `merge-gate` failure on several heads means required checks were pending or incomplete when it ran: re-run it after the other checks finish; it is not a defect by itself (NOT VERIFIED per PR). Never mark ready or merge without `node tools/verify/verify-head.js --pr N --expect-sha SHA` run from main's copy.

**Suggested merge order:** 719 (docs, no registry) and 733/737 (no registry unless they pin counts: check) can go first; then registry-bearing PRs one at a time, each merged as: merge main into the branch (own commit), recompute the header, exact-head CI, verify-head, merge: 735, then 736 (after 735), 732. (704 is merged.) 734 stays Draft. Record merges in docs/AUTONOMOUS-PROGRESS.md and docs/AUTONOMOUS-STATE.json through the next docs PR.

**Review records:** the records of this session's PRs (docs/review-records/PR-N-review.md, one branch `docs/review-prN` per PR for N = 695 to 737) are NOT on main unless a records PR merged them (the batch PRs 723 and similar merged some: check `git ls-tree origin/main docs/review-records`). Open-PR records are listed in the table; merge them in one docs PR.

## 3. Class B SQL authorizations (migration SQL needs the owner's exact-SQL authorization)

- AUTHORIZED AND MERGED: system 0045 (PR 704, sha256 above, merged 453f36a) and company 0066 (merged). The 0045 residual risk (one person controlling both administrator identities) is accepted by the owner subject to the procedural controls documented in docs/DEVELOPMENT.md; any material SQL change needs renewed authorization.
- NOT AUTHORIZED, pending, in this order of candidacy for company 0067: (a) PA-3 dimension guard draft (docs/drafts, merged as docs in PR 724; open owner questions PA-3a option A vs B, PA-3b scope); (b) 3.15 S5 receipt valuation (PR 734 draft: still needs the real generator `--check`, the money-decimals guard (section 6b) and the header comment fix, then the owner's exact-SQL authorization; Q-S5-1 pending); (c) Shape-2 O2-2 / O2-3 / O2-7 migrations (design merged in PR 727; each needs its own authorization).
- Numbering rule: the migration authorized FIRST takes 0067; a renumber requires re-presentation to the owner. Allocation rows live in docs/INTEGRATION-STATUS.md.

## 4. Unresolved owner decisions (recorded once; affected items stay fail-closed)

- Q-S5-1 (3.15 S5 confirmation); OQ-1, OQ-2, OQ-3 and S4d-8 Q3 (activation gates of Shape 2); P-SOD single-user options (a), (b), (c).
- **PR 736 TIERED APPROVAL POLICY QUESTION:** cash policies now require an approver to hold the role of EVERY matching role-bound policy. With a min-0 "clerk approver" policy and a min-10,000 "CFO" policy, a 50,000 voucher needs someone holding BOTH roles; it fails closed. Journal and commercial policies behave as "strictest single policy wins". The owner must decide the tier semantics before cash approval is activated. Options: keep additive (current); "highest-minimum matching policy wins"; per-policy tier groups. The source gives no recommendation and none is made here.
- PA-2 overdraft facility (not modelled); R-01 (Syrian IFRS applicability); ODP-22 (= P1-15 = OR-22, R5-OD3/4/5); the ODP items listed in docs/ROADMAP-AUDIT-3.16-3.27-2026-12-10.md; IFRS 9 / IAS 32 gaps; the PR 704 residual risk (accepted subject to the procedural controls in docs/DEVELOPMENT.md); 3.8C ODP-18 Q-R7.

## 5. Next dependency-ready work (docs/ROADMAP.md, `node scripts/ops/hasm-query.js ready`)

- **3.13:** O2-4 wiring needs the O2-2/O2-3 migrations (owner-gated); S4d-8 R2 (real-effect dry run in a read-only transaction plus the 5j concurrency test, PostgreSQL on 5433), then R3 onward; O2-5 and later display slices.
- **3.14:** PA-7 cash approver preset (Class B system migration DRAFT only; least privilege and SoD tests); PA-3 (after the owner's PA-3a/b answers); PA-8 offline review recording concept (revocation designed before activation); PA-4 rejection back to draft (drafting only); PA-6 not now; D-214 stays closed (voucher posting disabled).
- **3.15:** S5 after the exact-SQL authorization; S6 to S12 follow (S9, S11 UI on the Codex track, S12).
- **Independent:** PKG-WIN-04, performance follow-ups. Priorities per D-552: close 3.13, 3.14, 3.15 first to unblock 3.16 and 3.17 (audit: docs/ROADMAP-AUDIT-3.16-3.27-2026-12-10.md).

## 6. Process facts

- Strict maximum FIVE agents including the lead (D-541); Sonnet default, Opus only for critical accounting, security or architecture reviews (D-466). Agents are STOPPED at shutdown; their branches (feature/*, docs/review-prN) hold all work; worktrees are local and not durable. Arm the watchdog (`scripts/ops/agent-watchdog.sh`) for every new subagent.
- Standing registry bookkeeping policy is in force (PR 707 merged; docs/CLAUDE-OPERATIONS-REFERENCE.md section 7): per registry-bearing merge recompute the header BY SCRIPT against the then-current main and the per-class registry; never lower a count. Expected deltas of the queued PRs (to be re-derived at merge time, main moves): 704 +65 (incl. SecondAdministratorBootstrapTests 11), 732 +5, 735 +2, 736 +8 (incl. new counts), others as their diffs show. Header on main at writing: 2909.
- (6b) Money-decimals guard: the S5 draft must pass it before authorization (name as used in PR 734 record).
- GitHub REST quirks: `gh api --input` returned HTTP 500 (use `-f`/`-F` fields); transient 504s (retry). Merge: `node tools/verify/verify-head.js --pr N --expect-sha SHA` then `gh api -X PUT repos/salem2020s/hasm/pulls/N/merge -f merge_method=merge -f sha=SHA`. Draft PRs must be marked ready first; `merge-gate` queues after that: retry. Chain-merge scripts under the session scratchpad die on container restart: re-create merges by the commands above.
- The container restarted twice on 2026-12-10: crons and background jobs are lost; re-create shutdown check-ins and Monitor until-loops at the start of the next session (CronCreate does not wake an idle session).
- Never pkill by process name; remove clean pushed worktrees to keep disk below about 80% (`scripts/session/disk-guard.sh ensure 15`).

## 7. First steps of the next session

1. `session-lock.sh acquire`, read this file, `gh api 'repos/salem2020s/hasm/pulls?state=open'`, compare heads with section 2.
2. Check main push CI (section 1). 3. Work the merge order of section 2, re-running exact-head gates after every main move. 4. Re-present the owner questions of section 4 once (consolidated), keep affected items fail-closed, continue independent work (section 5). 5. Update docs/INTEGRATION-STATUS.md, docs/AUTONOMOUS-PROGRESS.md and docs/AUTONOMOUS-STATE.json after every merge (mark unverified items NOT VERIFIED).


## 8. Shutdown facts (2026-12-10)

The container restarted several times during the day: background merge scripts, watchdog monitors and crons are NOT persistent. At the 21:00 shutdown no agent, merge script or check-in of this session is left running; all PR branches hold their work. The merge queue (733, 734, 719, 732, 735) was stopped without merging anything after PR 704; PR 733's branch received a merge-main commit (18b33354) from the queue, not yet gated. No work was lost; the next session re-creates merges with verify-head then `gh api -X PUT repos/salem2020s/hasm/pulls/N/merge -f merge_method=merge -f sha=SHA`.
