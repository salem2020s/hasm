# Batch F merge notes (Local worker infrastructure)

Branch: claude/batch-f from origin/main 854c980d. Integration only; no PR.

## Sources (exact heads verified with git rev-parse before merging)
1. claude/local-broker-b0 at c0e69fa6c9b9983e0199fe5ca6771a14793f6c67 (Opus approve: docs/review-broker-b4 record).
2. claude/local-multi-agent at 1e0c7979fe15f53a5fdda052f61dd276a53716b5 (Opus approve: docs/review-multi-agent4 record).
Both merged with `git merge --no-ff`. Not included: claude/lw-m6-launch, claude/lw-m12-launch, console-flood (Batch E).

## Conflicts
None; both merges were textually clean (setup.sh/finish.sh changes from multi-agent and the one-line finish.sh change from broker did not overlap). No resolution needed.

## Protected scope
No protected patch applied. docs/owner-requests/LOCAL-MULTI-AGENT-PROTECTED-CHANGES.* are files only (not applied). CLAUDE.md, docs/LOCAL-WORKER-ALLOCATION.md, .github and tools/verify are unchanged versus origin/main (verified by git diff --name-only).

## Results
- node --test scripts/ops/tests/*.test.js: 304 tests, 302 pass, 0 fail, 2 skipped.
- broker-core.test.js (includes the byte-identical PROTECTED pattern assertion): 16 pass, 0 fail. validate-broker.sh: rc 0. multi-agent-validate.js: result PASS.
- check-qa OK; check-docs OK.
- pytest scripts/ops/local-sdk/tests/console: 83 pass, 7 FAIL (FinishScript tests). Cause: multi-agent setup.sh installs kit/finish-v2.sh and no longer writes kit/finish.sh, while test_console_v07.py (unchanged versus main) runs root/kit/finish.sh. This is a defect of the reviewed multi-agent head itself, not a merge effect. Needs a follow-up (test to use finish-v2.sh); not changed here.
- scan-secrets: FAIL, 1 finding: scripts/ops/local-worker/broker-e2e.test.js:269 [github-token], a synthetic fake token literal in a redaction test fixture (from the broker branch). Fix needs the fixture string built at runtime (or an allow-list entry, a protected file: owner instruction). Not changed here.
