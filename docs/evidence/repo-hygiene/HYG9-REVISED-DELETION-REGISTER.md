# HYG9: revised deletion register (Q-H2, Local agent D, 2026-12-17)

Base: integration branch `feature/batch-1-2-cloud` @ 2ada66c19 (it moved from 8778874d3505, which is its ancestor), `origin/main` @ e1da17897. Every number below was executed in this session against fresh `git ls-remote` output (1,087 remote heads) and local objects; nothing was merged again, deleted or renamed. **No deletion is authorized by this document; deletion is owner-side** (the proxy refuses ref deletion and is never worked around). Cloud reviews each group before the owner is asked; one owner authorization per group.

## 1. Verification results (the evidence files carry per-row values)
| Set | Rows | Result |
|---|---|---|
| B (HYG6-REQUEST-B) | 31 | 31/31: remote head equals the listed head; 31/31 are ancestors of `origin/feature/batch-1-2-cloud`; 0/31 are ancestors of `origin/main` (so they depend on the integration branch). Tree check (`HYG9-B-VERIFICATION.tsv`): for each branch the files changed since its merge-base with main are compared with the integration tree: identical, evolved later (integration blob differs; superseding commit named), or absent (deleting commit named). Result: every branch's content is either identical, evolved, or absent for an identified reason: rename/move (`77f528644` Reader to Providers; `82b5d4a2e` and `728c342ea` renumbering and rewrite of the 0078-0082 drafts and `final/company` candidates, D-668), or a **revert** (`69858a5f2` "Revert Merge claude/tail-review": the tail cheque and migration-evidence stack 0083/0084/0085, system 0049 and its tests, tools/schema generators are NOT in the integration tree; they exist only in history). |
| A (HYG6-REQUEST-A) | 303 | 303/303 head unchanged; 183 ancestors of `origin/main`; 120 not reachable from main or integration but covered by the HYG5 bundle head list (`HYG5-BUNDLE-HEADS.txt`) and, for those 120, tree check (`HYG9-A120-TREE-CHECK.tsv`): 161 files changed since the merge-base with main, 161 blob-identical in the integration tree, 0 evolved, 0 absent. |
| C (HYG6-REQUEST-C) | 23 | 23/23 head unchanged and ancestors of `origin/main`. |
| Open PRs | whole repo | Unauthenticated public REST listing: exactly one open PR (#826, head `claude/repo-hygiene-01-archive`, not in A/B/C/D). |
| Dependencies | A/B/C/D | No branch of A, B, C or D is a worktree branch here (`git worktree list`), none is in a STATUS file, the claims table (origin/local/lead-queue), CLOUD-REQUESTS or TRANSITION. Only `claude/cloud-pg-lows` and `claude/local-sdk-lows2` are mentioned (Q-L7 STATUS: historical duplicate check, "ancestors of the integration head"; both are ancestors of main, group A). None is a `local/*`, hygiene, Q-C* or never-delete branch of HYG7. |

Name-only mentions in historical docs (about 130 A rows are named in old plans and reviews) are historical references; HYG5 already excluded the rows whose exact SHA is quoted in authorization documents. Rows of B whose head SHA is quoted in docs are separated below (B2/B3).

## 2. What the existing backup covers (stated exactly)
* Bundle `hyg5-unreachable-heads.bundle` (183 heads, 479,522 bytes, sha256 281bb55475a3ef137d01f709eac7f596f5f5dc795afa2edf091d1d6d6057b40f): restore-verified by Q-H1 (HYG8-BUNDLE-VERIFICATION.md: 183/183 recovered from main + integration + bundle; fsck clean). **I did not re-run it here: the owner copies were not present on this machine (NOT VERIFIED by me; relies on HYG8).** HYG6 names the same set `hyg2-candidate-heads.bundle`; the verified file is the HYG5 one. It covers all 120 non-main A rows (checked by SHA against the head list) and 63 other heads (held/retained branches). It does NOT cover: B (see next), the 183 main-reachable A rows and C (permanent in main), group D.
* B heads: all 31 are ancestors of the integration branch, so they are preserved by its history, **provided the integration branch is never rewritten, force-pushed or deleted, and is merged into main as a MERGE COMMIT** (a squash or rebase merge followed by auto-deletion of the integration branch would orphan them; `delete_branch_on_merge` is enabled). Not covered by the bundle. Optional belt-and-braces bundle for the owner (heads only, excluding main history): `git fetch origin && git bundle create hyg9-b-heads.bundle ^origin/main $(cut -f1 HYG9-GROUP-B1.tsv HYG9-GROUP-B2.tsv HYG9-GROUP-B3-HOLD.tsv | grep -v '^branch$' | sed 's#^#refs/remotes/origin/#')` then `git bundle verify hyg9-b-heads.bundle`.
* Group D (HYG8 proposals) heads are **not covered by any verified backup** (not ancestors of main or integration, not in the 183-head bundle). Extra bundle required BEFORE any D deletion, then `git bundle verify` and `git bundle list-heads` compared with the group file: `git fetch origin '+refs/heads/*:refs/remotes/origin/*' && git bundle create hyg9-d-heads.bundle ^origin/main refs/remotes/origin/docs/phase-4-1-plan refs/remotes/origin/docs/ui-wave2-plan refs/remotes/origin/measure/a1-record-only refs/remotes/origin/feature/session-rotation-review-test-r2931612124 refs/remotes/origin/integration/chain-with-security refs/remotes/origin/docs/lw-packages-2 refs/remotes/origin/docs/lw-m12-package refs/remotes/origin/docs/local-worker-packages refs/remotes/origin/docs/lw-m6-package refs/remotes/origin/claude/v20-totp-flake refs/remotes/origin/feature/tooling-linux-pg-test-harness refs/remotes/origin/claude/v20-fix2 refs/remotes/origin/docs/review-v20-fix2 `

## 3. Why B may be retired before the final main merge (conditions, binding)
1. The integration branch keeps its history: never force-pushed, rewritten or deleted before the final integration; the final merge is a merge commit (otherwise the B rows are re-checked per row with `git merge-base --is-ancestor <head> origin/main`).
2. Implementation and evidence verified: section 1 and the per-row file.
3. Backup state per section 2; the owner may require the optional B bundle.
4. No active dependency: section 1 "Dependencies"; the executor repeats the pre-deletion recheck of HYG6 per row (head equals, no open PR, not in COORDINATION/STATUS/reservation/worktree).
5. A group is authorized as a whole by the owner; rows whose recheck fails are skipped, never deleted.

## 4. Approval groups (at most 50 rows each; exact heads in the group files)
| Group | Rows | Content and condition | File sha256 |
|---|---|---|---|
| **B1** | 19 | `docs/review-*` review branches: all content identical or evolved/moved (moves: `77f528644`, `82b5d4a2e`); no head SHA quoted in docs. Retire now under section 3. | b2664cca3766437d56133c8bd6d1972be93d691b2ca5cd550412f44e9324f519 |
| **B2** | 6 | `docs/lw-batch1-master`, `feature/lw-batch1-refresh-base-v2`, `validation/r7-run-b`, `validation/r8-run-b`, `validation/s6d8-unreg7`, `validation/s6d8-unreg7-fix`: verified like B1, but their exact head SHA is quoted in validation, owner-authorization or review documents (the SHAs stay valid because the commits stay reachable through the integration branch; the documents would then name a branch that no longer exists). Retire only if the owner accepts that. Superseding commits for absent files: `728c342ea` (D-668 dense renumbering), `82b5d4a2e`. | 6ca5c7f4851c641460e2cdb116ca4ad0967343f9c53779c88a18d56a6ccfae7d |
| **B3-HOLD** | 6 | `validation/tail-chq-run` .. `-run6`: NOT recommended. Their tail stack (0083-0085, system 0049, tests, generators) was reverted out of the integration tree by `69858a5f2`; the commits exist only in history. Keep until the tail stack is re-integrated or the owner explicitly decides. Lead instruction 2026-12-17: these 6 rows stay held; the reverted tail stack (company 0083-0085, system 0049) is an owner-authorized migration matter (D-214 / Q-C4 package) and is never re-applied by Local. | bb8be5037011648b83ad6f65bd1c8a478570b79aabcb77633182fe1d546c4513 |
| **A1-A4** | 46+46+46+45 | HYG6 request A rows that are ancestors of `origin/main` (183): permanent in main, no extra backup needed. Recheck then delete. | 4672267375aee649ec1bdf82bb7c5392746946960cf2aeb6af252274bb4dd391 / 91424f9519f78de0fc9cd5c66fbe1dc01624948784187127c59850c8a6dbb456 / 27277cf26995a44c74806a91d8f7e6350c284c73ba4ca2267c746d005b4d505d / 491c8f32215978589d4e98e5b966be73bbe51d8a6089ff5f663cfa43bafdc26e |
| **A5-A7** | 40+40+40 | HYG6 request A rows covered by the verified bundle (120), tree check 161/161 identical. The owner keeps `hyg5-unreachable-heads.bundle` (sha256 above) before authorizing. | 9efc2edd9a1eade45b0c4e276749c01ef727d1f3b8cd2f7bd4dd41e3fb3bc445 / 0b4a5582a612e8027b76670a3e69f1f875d8742f1035ae245d645039d86698eb / 7df5102af9c1fbbb09c7c6847f21f5de0e4821c9f52e5eaef2fcfc6b5efcec7f |
| **C1** | 23 | HYG6 request C: ancestors of main, named in INTEGRATION-STATUS / AUTONOMOUS-STATE as historical; authorize only if those documents may name a deleted branch. | ed918c73f9f9a33e8cbefd883babd2d3b560454098852dcf4e49c04a66714ada |
| **D1** | 10 | HYG8 deletion PROPOSALS (agent C; Cloud confirmation first): phase-4-1-plan (RP-09), ui-wave2-plan (RP-16), measure/a1-record-only (RP-11), session-rotation-review-test (RP-10), integration/chain-with-security (RP-08, protected paths, all 93 present), the four LW package branches (RP-17), v20-totp-flake. Needs the extra bundle in section 2 first. | 3108ba7b535b9755cde2e02a49a92fadc4a3ee362e7769bf37bd164303aed23e |
| **D2-DEFERRED** | 3 | `claude/v20-fix2`, `docs/review-v20-fix2`, `feature/tooling-linux-pg-test-harness`: only after the recoveries (rp05, rp11) are merged into the integration branch (HYG8). Not requestable yet. | b5e4019db279fc1da54d8fdccebbed56c921385ae790921229ca261f93a60853 |

HYG8 files are referenced, not edited (`HYG8-REGISTER-DELTA.tsv` on `origin/local/q-h1-recovery`); retained there: v20/pg-template-db/ls-000/mig-guard/protected-diff and LW-V3 rows.

### Owner authorization wording per group
"Authorize deletion of group <ID> of HYG9 (file `docs/evidence/repo-hygiene/HYG9-GROUP-<ID>.tsv`, sha256 <value above>), rows and exact heads exactly as in the file, after the executor's pre-deletion recheck; rows failing the recheck stay." (B groups additionally: "on the condition that the integration branch is never rewritten and merges into main as a merge commit".)

## 5. Prevent accumulation
This work created no review or archive branch. The only new branch is `local/q-h2-consolidation` (purpose: HYG9 evidence and the prepared historical merges; owner Local agent D; work item Q-H2; retire after Cloud fast-forwards or rejects its merges). Redundant branches shown above carry their retirement reason in the group tables (rename/move, revert, supersession).

## 6. Not verified
Owner bundle restore re-run by me; hosted-side facts beyond the public REST open-PR list; that an owner executor's recheck will pass at deletion time; the rows excluded by HYG5/HYG6 (T2, analyst-note, SHA-quoted) were not re-examined.

## 7. Further approval groups from the retained and held branches (checkpoint 2)
Source: `HYG9-RETAINED-CLASSIFICATION.tsv` (718 branches, per-branch check result and class) and `HYG9-RECOVERY-CANDIDATES.md`. These groups contain only branches whose class is COVERED (main, integration history or blob/superseded), EVIDENCE-PRESERVED or SUPERSEDED-ITERATION, that are not ACTIVE-named, not worktree branches, not never-delete patterns (`local/*`, Q-C*, hygiene, LW-V4 base) and not HYG5 retain categories A-D. Excluded and kept: 118 EVIDENCE-DISTINCT-AT-RISK (379 documents exist nowhere else), 24 launcher-chain, 23 protected/migration, the known-RP and active rows, 2 orphans, and all category B/C/D rows.

| Group | Rows | Class | Backup cover (heads) | File sha256 |
|---|---|---|---|---|
| E01 | 14 | COV-BLOB | NONE 14 | 0abc236e35d73475b67674a27fade47594c80047d84987acacd5855831c933bc |
| E02 | 49 | COV-BLOB-HELD | BUNDLE 49 | 94f31424cb4032253cb7a33651aaa99d15ed0caa98eb2703df7820521df39174 |
| E03 | 32 | COV-INT | INTEGRATION 32 | 765ee14358cdb8d7d8b72f17aff3bcaa41d06591a5bcdb06535deabca8ea2004 |
| E04 | 50 | COV-INT-HELD | INTEGRATION 50 | 8c0cb4391aa1685fba672f4d43e5db9c60f32a22532c041d1978f4c77df2eb5f |
| E05 | 50 | COV-INT-HELD | INTEGRATION 50 | a478c6a3489a1ad33805b59741629de17720d9728718ef39d12b094c95bd606d |
| E06 | 50 | COV-INT-HELD | INTEGRATION 50 | eeb1fc299f6589e653c73782cdd79ddf64e193f794d562fe1046d5c7a16b4695 |
| E07 | 48 | COV-INT-HELD | INTEGRATION 48 | 45e66806bd28246e898d860848d3adac88cb0982d1e6cee3be515e2b4cc416e8 |
| E08 | 2 | COV-MAIN | MAIN 2 | 116e188aa6753ca3a07887133717560facbba08d5da65312bad52cfab9b8bc6c |
| E09 | 9 | COV-MAIN-HELD | MAIN 9 | a298b2b8e2ec792abcc90fb905e5794bb1b69a1c604f93a1bd26c3ecc001d9f7 |
| E10 | 39 | EVD | NONE 39 | 2d877d9e6377c40a2d3f114222441a55e6e7d44879e87dc643b529349b641027 |
| E11 | 39 | EVD | NONE 39 | 4fbb55fab695398d1b7c4dee2430edb6cff9c9085e3d11fa75dcaec440671bc7 |
| E12 | 37 | EVD | NONE 37 | 99931f403cbf751ed07a3df21158484a0daebfabac349124913fba11eaee3ebe |
| E13 | 10 | SUP-HELD | BUNDLE 10 | ef577dd6e3977ed4000dbfd8fbe539f18fc9d3653997a69688087fcc763b481f |

Reading the groups:
* **\*-HELD** (E02, E04-E07, E09, E13): rows HYG5 held (230 T2 recent `claude/*` session branches, rows whose SHA or name is quoted in authorization or handover documents, analyst-note rows). They are NOT requestable until the lead releases the T2 hold and, for SHA/name-quoted rows, the owner accepts documents naming a deleted branch. Backup: integration history (E04-E07), main (E09), bundle (E02, E13).
* **E08, E03** (COV-MAIN, COV-INT): E08 is permanent in main; E03 is preserved by the integration history under the same condition as group B (never rewritten; final merge a merge commit).
* **E01 (14)** blob-identical or superseded rows and **E10-E12 (115)** evidence-only rows have NO backup cover: they are not ancestors of main or integration and not in the verified 183-head bundle. Before any of these four groups is authorized the owner creates the extra bundle: `git fetch origin '+refs/heads/*:refs/remotes/origin/*' && git bundle create hyg9-e-heads.bundle ^origin/main $(cut -f1 HYG9-GROUP-E01-COV-BLOB.tsv HYG9-GROUP-E10-EVD.tsv HYG9-GROUP-E11-EVD.tsv HYG9-GROUP-E12-EVD.tsv | grep -v '^branch$' | sed 's#^#refs/remotes/origin/#')`, then `git bundle verify hyg9-e-heads.bundle` and `git bundle list-heads` against the four group files.
* **Evidence groups E10-E12** additionally depend on the PR 826 archive: their documents are preserved by `claude/repo-hygiene-01-archive` (the archive branch tree, 402 files; PR 826 is still an open Draft, not merged to main) and, for variants, by newer living documents. Authorize only while that archive branch is kept or after PR 826 merged.
* Same wording as section 4 per group, with the group id (E01..E13) and the sha256 above.

Groups B1/B2, A1-A7, C1, D1 (section 4) and E03, E08 are the immediately requestable ones after Cloud review (E03 under the integration condition); E01 and E10-E12 after the extra bundle; the HELD groups after the lead's release.
