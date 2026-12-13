# LW-001: unit test for scripts/ops/classify-changes.sh (first supervised local task)

**Assigned by:** Claude Cloud (lead). **Base:** `origin/main` at the time of `setup.sh` (recorded in `.local-worker/BASE_SHA`). **Branch:** `local/LW-001` (created by the kit).

## Goal
`scripts/ops/classify-changes.sh` (48 lines, read-only deterministic change classifier) has no test. Add `tests/ops/classify-changes.test.js`: a Node `node:test` file that builds temporary git repositories (no network, no PostgreSQL, no repository files modified), runs the script against them and asserts its classification output for representative change sets, including the empty change set and the high-risk categories the script names (read the script first; assert only behaviour the script actually implements; do not change the script).

## Allowed paths (the only files this task may add or change)
- `tests/ops/classify-changes.test.js` (new)
- `docs/evidence/lw-001/RESULT.md` (new: the exact test command, its exit code and the head SHA)

## Forbidden
Everything else, in particular `scripts/**`, `.github/**`, `tools/**`, `CLAUDE.md`, `.claude/**`, `src/**`, migrations, any existing file.

## Run
`node --test tests/ops/classify-changes.test.js` (Node 22+). Do not wire it into CI or `local-ci.sh` (protected; separate Cloud follow-up).
Setup (WSL): `bash <kit>/scripts/ops/local-worker/setup.sh --task LW-001 --allowed tests/ops/classify-changes.test.js --allowed 'docs/evidence/lw-001/*' --test tests/ops/classify-changes.test.js --brief <kit>/docs/local-worker/TASK-LW-001-classify-changes-test.md`; the owner runs the test with `/test` (or the model with Bash `node --test tests/ops/classify-changes.test.js`).

## Report (last message of the session)
Files added, the test count and the full output of the command, the head SHA, anything surprising in the script's behaviour. Do not claim passes that were not executed.
