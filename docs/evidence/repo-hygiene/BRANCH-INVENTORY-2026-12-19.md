# Branch inventory 2026-12-19 (Agent 2, Local hygiene)

Snapshot: `git ls-remote --heads` at 2026-12-19 (555 branches, before Package 3b continuation). Ancestry computed against `origin/main` e1da17897 and the integration branch `origin/feature/batch-1-2-cloud` a5c9406df (fetched at the start of this task). Per-branch facts (exact head, ancestry, unique commits and path summary, last commit date, open PR, register mentions, backup bundles, category) are in `BRANCH-INVENTORY-2026-12-19.tsv`. Classification of the 373 non-ancestor branches reuses Agent 4's survey (`docs/evidence/recovery/RECOVERY-SURVEY-2026-12-19.md` on `origin/local/recovery-2026-12-19`: patch-id, tree and blob-presence evidence); it was not repeated here. No branch is classified by age, name or similarity alone.

## Category counts (555)
| Cat | Meaning | Count |
|---|---|---|
| A | fully integrated (ancestor of main or integration), exact head in a verified bundle | 159 (9 ancestors of main, the rest of integration only) |
| B | content present elsewhere (survey: patch-id, tree or blob equivalence) | 185 |
| C | completed but not integrated | 0 (none; survey finding) |
| D | partial and still required | 3 |
| E | superseded, rejected or throwaway (survey) | 155 |
| F | historical evidence to recover | 1 |
| G | active, protected-name, open PR, or checked out in a worktree | 37 |
| H | protected or owner-blocked | 15 |
| I | uncertain | 0 |

Category G wins over the survey verdict: 6 branches that the survey rates B/E (`chatgpt/*`, `claude/adoring-keller-0esvwk`, `claude/preview18-operational-presets`) stay because of the never-delete list. `design-artifacts/revision-3-final` is H by lead instruction (only repository copy of the binding Revision 3 design zip).

## Input for Agent 4 (C/D/F/H/I; unique paths)
| Branch | Head | Unique commits | Unique path summary |
|---|---|---|---|
| `claude/lbm-03-runtime-v08-review` | 89345882f | 61 | src/frontend(27); docs/local-worker(22); scripts/ops(19); docs/evidence(5) |
| `feature/local-v3-continuous` | 078a9dea3 | 10 | src/frontend(27); docs/local-worker(19); docs/evidence(5); scripts/linux(3) |
| `local/LW-V3` | 9ac163e7b | 54 | src/frontend(27); docs/local-worker(19); tests/unit(18); docs/evidence(7) |
| `claude/lbm-n23-delta-review` | 9a9c2a8e6 | 5 | tests/unit(5); docs/evidence(4); src/backend(4); docs/review-records(1) |
| `claude/lw-m12-installer` | 2521a5fe9 | 4 | docs/owner-requests(2); .github/workflows(1) |
| `claude/mgharden-review` | 6e9d2f942 | 7 | tests/integration(21); src/backend(15); tests/unit(15); tools/schema(6) |
| `claude/mig-0076-0082-final` | 5b96964eb | 6 | docs/strategy(19); docs/DECISIONS.md(1) |
| `claude/mig-guard-harden` | dcc05fa2c | 8 | tests/integration(21); tests/unit(16); src/backend(15); tools/schema(6) |
| `claude/mig-tail1` | 923cfbb52 | 10 | docs/strategy(23); docs/DECISIONS.md(1) |
| `claude/mig-tail2` | 7da28f89d | 14 | docs/strategy(33); docs/DECISIONS.md(1) |
| `claude/migguard-review-2` | 1d59106ad | 9 | tests/integration(21); tests/unit(16); src/backend(15); tools/schema(6) |
| `claude/q-c5-review` | a4cc438c3 | 5 | docs/owner-requests(2); .github/workflows(1); docs/review-records(1) |
| `claude/tail-review-3` | f6ccd1439 | 5 | tests/integration(21); src/backend(15); tests/unit(14); tools/schema(6) |
| `claude/tail-v2-review` | 31c5a78f7 | 3 | tests/integration(21); src/backend(15); tests/unit(14); tools/schema(6) |
| `design-artifacts/revision-3-final` | a2e4d157c | 1 | design-artifacts/HASM-Revision-3-Final.zip(1) |
| `feature/mobile-web-slice-4` | 45ac93d82 | 1 | src/frontend(8); docs/MOBILE-WEB.md(1) |
| `feature/pg-template-db` | af5826bbf | 7 | tests/integration(40); src/backend(2); .github/workflows(1); docs/CI-DESIGN-PG-TEMPLATE-DATABASE.md(1) |
| `validation/tail-on-lbase` | 2e1233cef | 1 | tests/integration(21); src/backend(15); tests/unit(14); tools/schema(6) |
| `validation/tail-on-lbase-a` | 84a90b307 | 4 | tests/integration(21); src/backend(15); tests/unit(14); tools/schema(6) |

## Active, protected or checked-out (G)
- `chatgpt/console-v08` 23ab0bd9f: never-delete list
- `chatgpt/lb-master-02-preparation` d0438a554: never-delete list
- `chatgpt/local-backend-next` f765af073: never-delete list
- `claude/adoring-keller-0esvwk` bc56e3e8e: never-delete list
- `claude/preview18-operational-presets` 12d2ce2fe: never-delete list
- `claude/repo-hygiene-01-archive` e09c451d2: open PR #826 head
- `codex/file-import-visual-fixture` 3cf267c8e: never-delete list
- `codex/nc-d1-frontend` 66da210a5: never-delete list
- `codex/privileged-approval-read-design` a7327a77c: never-delete list
- `codex/ui-f1-f6-design-review` 34046c51b: never-delete list
- `codex/ui-mod-wave1` f18559363: never-delete list
- `feature/batch-1-2-cloud` 5934ad808: never-delete list; open PR #827 head; checked out in a worktree
- `launch/lb-master-01` 838cf9537: never-delete list
- `launch/lb-master-02-full` 128b5c080: never-delete list
- `launch/lw-v4` dc476ca75: never-delete list
- `local/cli-master-04` 61887d17c: checked out in a worktree
- `local/consolidation` 72346b2f1: never-delete list; checked out in a worktree
- `local/lead-queue` 5d827a98a: checked out in a worktree
- `local/p18-wiring` 426bbc0bb: never-delete list; checked out in a worktree
- `local/preview18-candidate` 28a6ff307: never-delete list; checked out in a worktree
- `local/q-h1-recover-rp04a` 5b9140cf5: checked out in a worktree
- `local/q-h1-recovery` 50f70c0de: checked out in a worktree
- `local/q-h2-recover-session-continuity` c3aff6912: checked out in a worktree
- `local/q-h4-hygiene` dde5a124c: checked out in a worktree
- `local/q-i1-desktop-gate-e2e` a4cbd0f33: checked out in a worktree
- `local/q-l37-c2-wp6` 17b640ea8: checked out in a worktree
- `local/q-l39-c1-fidelity` 94edc316c: checked out in a worktree
- `local/q-l40-date-drafts` de1d7fe24: checked out in a worktree
- `local/q-l41-company-date` 6196c3732: checked out in a worktree
- `local/q-l42-company-selection` 99672f5b4: checked out in a worktree
- `local/q-l43-sync-readonly` 732dd4e89: checked out in a worktree
- `local/review-2026-12-17` 29c5a2070: never-delete list; checked out in a worktree
- `local/review-a-2026-12-17` a83258f56: never-delete list; checked out in a worktree
- `local/review-b-2026-12-17` 88761cfca: never-delete list; checked out in a worktree
- `local/review-c-2026-12-17` f90cdb8fb: never-delete list; checked out in a worktree
- `local/review-d-2026-12-17` 865312068: never-delete list; checked out in a worktree
- `main` e1da17897: never-delete list; open PR #827 base,#826 base

## Retirement routes
- Package 3b (exact owner-authorized pairs, residual bundle): see `PACKAGE-3B-EXECUTION-2026-12-19.md`.
- Package 3c candidates (category A, not in any earlier package): `PACKAGE-3C-CANDIDATES-2026-12-19.tsv`; NOT deleted, awaiting independent review (Agent 5) and the lead's go. B and E branches outside Package 3b also need that review or a new authorization.
