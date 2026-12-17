# HYG2 recoverability plan: deleting branches loses nothing

Status: plan and measured evidence. Nothing deleted. Not independently reviewed. Deletion through the agent proxy is blocked (HTTP 403); the owner or the lead performs any deletion after approval.

## 1. SHA recording alone is NOT a durable guarantee
A branch name to SHA mapping (HYG2-INVENTORY.tsv, column `head_sha`) tells you what to look for, but once the last ref to a commit is deleted on GitHub the commit is unreachable and is garbage collected after GitHub's retention (not under our control, not documented as a guarantee; forks, PR refs `refs/pull/N/head` and cached views may keep it for a while but must never be relied on). Only a retained ref or an off-repo copy of the objects makes a head recoverable.

## 2. (a) Mapping file
`HYG2-INVENTORY.tsv` (1030 rows, name, exact head SHA) and, for deletion candidates, `HYG2-DELETION-REGISTER-DRAFT.tsv` (621 rows). Both are in this branch.

## 3. (b) Reachability measurement (git plumbing, base: main e1da17897, integration branch 0a88a8700)
- 621 deletion candidates (617 FULLY-MERGED plus 4 DUPLICATE).
- Reachable from `origin/main` or `origin/feature/batch-1-2-cloud`: 449 heads. They stay reachable as long as those two refs exist (they are never deleted).
- NOT reachable from those two: 172 heads (170 when the other 409 retained branches are counted as retained refs). Their commits are not ancestors of the integration branch, but 151 of the 170 contain no unique content (every blob exists in the integration tree) and 19 are patch-equivalent (git cherry) to commits there; the SHAs themselves, authorship, commit messages and review-chat history would be lost. 260 commits (255 relative to all retained refs) and about 1,100 objects; the bundle is 488,416 bytes.
- Heads that become unreachable are listed in the register as `NOT reachable ... restore from hyg2-candidate-heads.bundle` (column `recoverability`).
- The 140 HISTORICAL-EVIDENCE and 93 ACTIVE branches are retained, so they are not part of this measurement.

## 4. (c) One mechanism, ordinary Git only: a single bundle stored OUTSIDE the repository
```
git fetch origin --prune
# refs.txt = one `refs/remotes/origin/<branch>` per candidate not reachable from main or the integration branch
git bundle create hyg2-candidate-heads.bundle $(cat refs.txt) ^origin/main ^origin/feature/batch-1-2-cloud
git bundle verify hyg2-candidate-heads.bundle
sha256sum hyg2-candidate-heads.bundle
```
Tested here (not a product test): 172 refs, 488,416 bytes, `git bundle verify` printed "is okay", sha256 `a25757ac6a37c166b9cd3ad8722a39746786cab85782dd8ef177c32d65dd90a1`. Copy kept at `/home/user/hyg2-candidate-heads.bundle` on the Cloud VM (the VM is NOT durable; the owner or lead must copy it to storage outside GitHub and outside the VM before any deletion). The bundle is binary, so it is NOT committed to the repository (public, and reproducible from the commands above plus the mapping file).

The bundle's prerequisites are main and the integration branch, which are never deleted, so it restores into any clone that has them. When the lead's set of candidates changes, the bundle is regenerated from the final register, compared against `git ls-remote` heads, and re-verified. Do this immediately before deletion: heads may have moved (two heads moved during this audit).

## 5. Restore commands (tested)
```
git init restore && cd restore
git fetch https://github.com/salem2020s/hasm.git main:main feature/batch-1-2-cloud:batch   # prerequisites
git bundle verify /path/hyg2-candidate-heads.bundle
# one branch:
git fetch /path/hyg2-candidate-heads.bundle refs/remotes/origin/<name>:refs/heads/<name>
# all of them:
git fetch /path/hyg2-candidate-heads.bundle 'refs/remotes/origin/*:refs/heads/restored/*'
# republish (owner action, new branch name or same name):
git push origin refs/heads/<name>:refs/heads/<name>
```
Tested in an empty repository containing only main and the integration branch: all 172 refs restored; every restored head equals the head in the inventory (0 mismatches); one named branch (`claude/lbm-03-wiring-review`, 0ca6d4e22) restored and compared byte-for-byte by SHA; `git fsck --connectivity-only` reported no errors. Republishing (`git push`) was NOT tested.

## 6. Preconditions and risks (state them in the owner request)
1. Bundle stored off-repo and off the VM, checksum recorded in the register before deletion.
2. Heads, open PRs, worktrees and reservations rechecked at deletion time (inventory is a snapshot of 2026-12-16T23:50Z).
3. Branch deletion does not remove PR conversations; closed PRs keep their diff on GitHub but not necessarily the head commits.
4. 140 HISTORICAL-EVIDENCE branches hold evidence that is preserved only if PR 826 merges (or if bundled). They are NOT in the deletion register.
5. The bundle contains commit messages of candidate branches: it must be treated like the repository (public); it was not scanned for secrets beyond what is already public on the branches.
