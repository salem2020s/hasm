# HYG2 notes for the independent reviewer of PR 826 (REPOSITORY-HYGIENE-01)

Facts only. I (HYG2 agent) did NOT review PR 826 and make no approval claim. Checked 2026-12-16 against PR head `e09c451d2f04b81f2bf63a1eb212d81dee223574` (branch `claude/repo-hygiene-01-archive`, still equal to the remote head), base `origin/main` e1da17897.

## Blob verification (all rows, not a sample)
- ARCHIVE-MANIFEST.tsv: 406 rows, 399 distinct paths, 381 distinct blobs, 104 distinct source branches (the PR text says 105; the manifest has 104; the difference is NOT explained).
- For all 406 rows: the blob at `path` on the PR head equals the manifest blob (406 of 406), and the blob at the same path on the CURRENT tip of the named source branch equals the manifest blob (406 of 406; every source branch still exists). So the copies are byte-identical to the sources by blob SHA, as of now.
- 7 rows are repeated paths (same path from two branches with the same blob).
- PR diff against main: 402 files (399 archived paths plus the three files in docs/evidence/repo-hygiene), +10,326 lines, all under `docs/`; 1 commit on main.

## Secret/credential scans over the 399 archived paths (git grep on the PR head, text files only; JPG screenshots are binary and were not scanned for text)
- Keyword scan (password, secret, token, credential, api key, private key, connection string, case-insensitive): 486 line hits. They are discussion text in security review records; I read the one assignment-like hit (`PR-783-review.md`: `password=<canary>`, `Bearer <canary>`, `password=[REDACTED]`): placeholders, no value. The other hits were NOT read line by line (NOT VERIFIED).
- High-confidence pattern scan (PEM private key header, AKIA keys, ghp_ and github_pat_ tokens, xox tokens, sk- keys, JWT shape, `password|secret|token|apikey = <12+ chars>`): 0 hits. `password|pwd=<value>`, `postgres://user:pass@` and `Bearer <20+ chars>`: only the placeholder line above.
- The repo's own `secret-scan` check on the PR head: success.

## Already in the integration branch?
No. None of the 399 paths exists on `origin/feature/batch-1-2-cloud` (0 of 399; 20 blobs exist there under other paths). The PR head is NOT an ancestor of the integration branch. So the preserved evidence is only on PR 826 (and on the source branches); any deletion of those source branches depends on PR 826 merging first.

## What blocks it (check runs on the exact head, REST)
- `dependency-scan`: failure (also a skipped duplicate), `merge-gate`: failure; `secret-scan`, `docs-traceability`, `ci-guard`, `guard-selftest`: success. PR is draft, mergeable true, mergeable_state `blocked`. The cause of the dependency-scan failure was NOT investigated by me (check-run output is empty; the lead's note says vite); the PR is documentation-only, so the failure is presumably a repository-wide advisory on main, NOT something the PR introduced: NOT VERIFIED.
- Never-self-merged rules: the PR touches no protected path (all paths are docs/QA, review-records, security, validation, evidence).

## Integration path
- PR 826 targets `main`; main receives code only through a merged PR. The integration branch does NOT carry the content. Options: (1) fix or clear the main-wide dependency-scan failure, merge PR 826 into main with the independent review, then merge main into the integration branch (the standard dependent-branch update); (2) cherry-pick the single commit e09c451d2 into the integration branch (docs-only, no conflicts expected, NOT tested). Either way the merge commit's SHA changes every gate on the exact head.
- Preservation limits to state to the reviewer: the manifest preserves FILES, not commit messages, authorship or history; HYG2 found 140 further branches (HISTORICAL-EVIDENCE in HYG2-INVENTORY.tsv) with evidence only on PR 826 or unique review docs not covered by it, and 22 UNKNOWN docs-only branches.
