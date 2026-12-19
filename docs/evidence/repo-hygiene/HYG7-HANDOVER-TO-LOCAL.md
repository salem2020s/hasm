# HYG7: repository hygiene and historical recovery handed over to Claude Local (2026-12-17)

From now on Local owns hygiene and historical recovery and continues from the evidence below; do NOT repeat the inventory. Cloud stops recovery and deletion work and keeps independent review of every recovery and deletion proposal. **No branch deletion is authorized.** Deletion stays owner-side: the agent proxy refuses GitHub ref deletion (HTTP 403, NOT VERIFIED beyond that denial); never work around it. The documentation of each step is on the branches below (these branches are NOT merged into the integration branch; they stay preserved and undeleted).

## Hygiene branches and exact remote heads (2026-12-17, verified with ls-remote)
| Step | Branch | Head |
|---|---|---|
| HYG1 / PR #826 (open Draft, base `main`) | `claude/repo-hygiene-01-archive` | e09c451d2f04b81f2bf63a1eb212d81dee223574 |
| HYG1 source | `claude/repo-hygiene-01` | 6adaacd8ba71 (full SHA via `git rev-parse origin/claude/repo-hygiene-01`) |
| HYG2 inventory (1,030 branches) | `claude/hygiene-02-inventory` | b761c764ea03 |
| HYG2 independent review | `claude/hygiene-02-review` | ad1a197eb778 |
| HYG3 recovery analysis | `claude/hygiene-03-recovery` | 9b71da44d6c3 |
| HYG4 recovery analysis B | `claude/hygiene-04-recovery-b` | 9d4341c5e8b4 |
| HYG5 corrected register | `claude/hygiene-05-register` | 7749cd4674d3 |
| HYG5 independent review | `claude/hygiene-05-review` | baf63ea87c8b |
| HYG6 consolidated owner deletion request | integration branch `feature/batch-1-2-cloud`, files `docs/evidence/repo-hygiene/HYG6-*` | `bd98bbe5830f` or later |

## Evidence index (read these, in this order)
HYG2: `HYG2-SUMMARY.md`, `HYG2-INVENTORY.tsv` (every branch and its classification), `HYG2-RETAIN-LIST.tsv`, `HYG2-DELETION-REGISTER-DRAFT.tsv`, `HYG2-RECOVERABILITY.md`, `HYG2-RECOVERY-CANDIDATES.md`, `HYG2-PR826-NOTES.md`. HYG3: `HYG3-RECOVERY-ANALYSIS.md`, `HYG3-LW-V3-SLICES.md`. HYG4: `HYG4-BRANCH-VERDICTS.tsv`, `HYG4-TRIAGE*.tsv`, `HYG4-QUEUE-CANDIDATES.md`, `HYG4-RECOVERY-ANALYSIS.md`. HYG5: `HYG5-SUMMARY.md`, `HYG5-DELETION-REGISTER.tsv`, `HYG5-RETAIN.tsv`, `HYG5-RECOVERY-PLAN.md` (the ordered open items RP-01..RP-18), `HYG5-EXPORT.md`, `HYG5-BUNDLE-HEADS.txt`. Independent reviews: `docs/review-records/hygiene-05-register-review-2026-12-17.md` (APPROVE; delta review of the corrected register) and the HYG2 review on `claude/hygiene-02-review`. HYG6: `HYG6-OWNER-DELETION-REQUEST.md` and the three request TSVs (sha256 inside the request).

## Classification and the deletion register
- Population: 1,030 remote branches at HYG2. The corrected register (HYG5) after review: **HYG6 request A** 303 rows (unconditional; 183 are ancestors of `origin/main`), **B** 31 rows (reachable only from `feature/batch-1-2-cloud`, only after it merges as a MERGE COMMIT), **C** 23 historical-register rows. 409 retained. Excluded from the eligible set by the review: `claude/lw-v4-launch-candidate` (allowlist base of the live LW-V4 reservation), 230 recent `claude/*` session branches (T2), 16 rows resting on analyst notes, 8 rows whose SHA is quoted in authorization docs. The 15-30 target is not reachable (realistic 40-80 beyond A).
- Pre-deletion recheck for every row (done by the owner-side executor): remote head equals the listed head; no open PR; not named in `docs/COORDINATION.md` (r), a STATUS record, a reservation or a worktree; request B only: ancestor test against `origin/main`. At most 50 rows per sitting.
- **Never delete** (in addition to the register's holds): `main`, `feature/batch-1-2-cloud`, every branch named in `docs/COORDINATION.md` and in `docs/evidence/queue/TRANSITION-2026-12-17.md` (Q-C*, Q-L*, review branches, `claude/q-c14-l5-fixes`, `local/q-l5-offline-drafts`, `local/q-l10-draft-sync`, `claude/recover-cloud-ops-1`, `claude/lw-m12-installer`, `claude/mig-guard-harden` and its review branches, `claude/v20-fix2`, `claude/vite-lockfile-bump`, `claude/roadmap-generator-request`), all `local/*`, all hygiene branches above.

## PR #826
Draft, base `main`, head `claude/repo-hygiene-01-archive` e09c451d2f04, title "docs(hygiene): preserve historical review records and QA evidence from retired branches (REPOSITORY-HYGIENE-01)". Outstanding: the independent review exists (HYG2 review) but the PR must pass the repository's required checks and merge gates; it is excluded from the "no PR" deferral only as the REPOSITORY-HYGIENE-01 exception. RP-14: archive the evidence to `main`, then the 38 evidence rows not in the PR, then retire the 102 evidence-only source branches. A separate PR to `main` of `claude/vite-lockfile-bump` (lockfile only, vite 8.3.6 to 8.3.8) is needed before PRs to `main` can pass the security check; it needs the owner's authorization.

## Historical recovery: completed (merged in the integration branch)
RP-01 CLOUD-OPS-1 continuation (Q-C9, Opus APPROVE); RP-02 N-6 guard tests (Q-C10); RP-03 test warning triage (Q-C11); LW-V3 slices recovered earlier (Q-L1, Q-L3, Q-L6, Q-L7); `local/*` deliveries Q-L1..Q-L12 reviewed and integrated except Q-L4 evidence (see transition report).

## Historical recovery: still outstanding (from `HYG5-RECOVERY-PLAN.md`)
RP-04a LW-V3 slice D `CostOfSales` sign-contract guard (accounting-sensitive: Opus review before integration); RP-04b slice E / I04 scoped entity pickers in the Lw16 report kit (27 FE files, `b71e91af5`; needs design fidelity review); RP-05 V-20 TOTP flake `claude/v20-fix2` @ 50660175c4fb (+ `docs/review-v20-fix2`; PG run via `cloud-validate.sh` by Cloud); RP-06 `feature/pg-template-db` @ af5826bbf (owner decision to revive); RP-07 mobile web card fallback `feature/mobile-web-slice-4` (needs design clearance); RP-08 `integration/chain-with-security` @ 85526937e (93 paths, protected paths: Opus + owner visibility, never merged blindly); RP-09 `docs/phase-4-1-plan` @ 3771ffa29 (D-120 edit diff review); RP-10 orphan lock-state branch decision; RP-11 archive PR-85/PR-352 measurement evidence before retiring; RP-12 protected-diff documents into the integration branch (docs only); RP-13 name `claude/mig-guard-harden` @ dcc05fa2c162 in the owner package; RP-15 Local SDK/launcher retention decision (recover `scripts/ops/merge-only-check.js` or record rejection); RP-16 verify `docs/ui-wave2-plan` against the REMEDIATION-ROADMAP; RP-17 optional audit docs; RP-18 done (HYG5 review APPROVE). Local selects the order; Cloud reviews each proposal; anything touching protected paths, migrations or owner-reserved decisions stays a request.

## Protected, active and owner-reserved branches
Protected by GitHub: `main` only (ruleset ProtectMain 27403223; `delete_branch_on_merge` is already true). Active: the integration branch and every branch in the Rolling Work Queue claims table. Owner-reserved: all HYG6 deletions, the Q-C4 protected package, any change to `main`, the exemption patch (revision 3, Cloud recommends NO).

## Recoverability evidence and the bundle
- Backup bundle (owner copy): `hyg5-unreachable-heads.bundle`, 183 heads, 479,522 bytes, sha256 `281bb55475a3ef137d01f709eac7f596f5f5dc795afa2edf091d1d6d6057b40f`; branch-to-HEAD mapping `refs.txt` (one `refs/remotes/origin/<branch>` line per head, 7,555 bytes) and `HYG5-BUNDLE-HEADS.txt` on `claude/hygiene-05-register`. Cloud VM path: `/tmp/claude-0/s/831320790235/scratchpad/hxfer2/` (also `hyg5-all-heads.bundle`, 224,313,314 bytes, all heads; may be lost with the VM). The small bundle and `refs.txt` are being sent to the owner with the transfer capability available in this session so Local can verify with `git bundle verify` and `git bundle list-heads` before ANY deletion; the full set is always regenerable with `git clone --mirror https://github.com/salem2020s/hasm.git`.
- Deleting a branch does not delete merged commits or PR history; closed or merged PR heads stay reachable through `refs/pull/*` on GitHub.
- GitHub restrictions: agent proxy refuses ref deletion (policy denial); no protection beyond `main`; hosted CI deferred.
