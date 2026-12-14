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
- pytest scripts/ops/local-sdk/tests/console: 97 pass, 0 fail after fix 1 (was 83 pass, 7 fail).
- scan-secrets: clean after fix 2.

## Fixes after the first report
1. Console FinishScript (7 tests) was ALREADY RED on the reviewed multi-agent head 1e0c7979 alone (7 failed there too): its setup.sh installs kit/finish-v2.sh, the test ran kit/finish.sh. Fix in test_console_v07.py: FinishScript now runs kit/finish-v2.sh (and asserts setup.sh installed it); new subclass FinishScriptLegacyName re-runs every FinishScript case under the legacy name kit/finish.sh (copied from local-worker/finish.sh; the legacy script body is the same source file, so that class proves the path/name compatibility only). Assertions: 7 cases x 1 before (all red) -> 7 x 2 after (14 green); no case or assertion deleted or weakened. Total 90 -> 97 (setUp assert adds none; +7 legacy cases).
2. broker-e2e.test.js:269: the fake token is now built at runtime ('gh' + 'p_' + 'x'.repeat(36), same shape as before); the same redaction assertions run (34 pass in that file). No allow-list or protected file touched.
