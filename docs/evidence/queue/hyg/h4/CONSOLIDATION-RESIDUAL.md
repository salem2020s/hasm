# Consolidation residual classification (D-679; lead, Agent 1; verification by the independent Local verifier, Agent 2)

Scope: the 624 remote branches that are not in Package 1 (345) or Package 2 (251), at the listing of 2026-12-17 (1,220 heads). Per-branch table: `RESIDUAL-CLASSIFICATION.tsv` (branch, exact head, D-679 category, action, reason). Rows with a valid final verdict from Q-H3/Q-H4 (HELD, EXTRA, LOCAL, CODEX reviews) keep that verdict and were not re-inventoried. The 304 rows without one were analysed against integration `141598c0`: ancestry of `main` and integration; for every file the branch changed since its merge base with integration, whether the branch blob equals the integration blob, appears anywhere in the integration tree, or equals an earlier version of the same path in integration history (SUPERSEDED); anything else is UNIQUE.

| Category / action | Rows |
|---|---|
| 6 reserved or preserved / RETAIN (earlier reviewed KEEP verdicts) | 264 |
| 4 partial evidence (unique docs only) / OWNER-APPROVAL-OR-IMPORT | 93 |
| 2 superseded or duplicated (not an ancestor; content fully in integration) / OWNER-APPROVAL | 89 |
| unique code or tooling / RETAIN-UNTIL-REVIEWED (branch-by-branch reading follows) | 75 |
| 1 already integrated / DEFER-48H (quiet period) | 55 |
| 6 / OWNER-CONFIRM | 20 |
| 1 already integrated / PACKAGE-3A (executable under D-678) | 16 |
| 1 already integrated / REVIEW-NEXT, 5 history / REVIEW-NEXT | 4 + 2 |
| 1 already integrated / RETAIN (detached worktree on the owner machine) or DEFER (agent worktree) | 2 + 2 |
| 7 active operational / RETAIN (`main`, `feature/batch-1-2-cloud`) | 2 |

Backup: `<backups>/hasm-residual-20261217T2213Z.bundle`, every one of the 624 residual heads under `refs/hygbundle/<branch>`, sha256 5948974167256677edf18226d1e2de35b230ed1c41ff32a2077a70155790f98c; `git bundle verify` OK; recovered into an empty repository with all 624 heads identical and `fsck --connectivity-only` clean.

Package 3a (`retire-package3a-int.sh`): 16 rows, each an ancestor of integration, quiet for 48 hours or more, no open PR, no worktree (branch or head), not one of the owner-machine detached rows. Preflight: the Package 1 preflight unchanged plus a `chk` of the residual bundle. D-678 standing authority covers it after independent verification. Name quotes do not block an `int` row (its content stays in integration history), as in Packages 1 and 2.

Not executable under the standing authority (D-678: not an ancestor of `main` or integration): the 89 content-identical rows and the 93 evidence rows go to one owner approval list once verified; the 75 code rows are read one by one and classified (superseded, rejected, recover through review and integration, or retain with reason).
