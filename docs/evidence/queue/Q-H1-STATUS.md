# Q-H1 STATUS

| Field | Value |
|---|---|
| Work item | Q-H1 (repository hygiene and historical implementation recovery) |
| Implementation owner | Claude Local (CLI) |
| Responsible | Local agent C |
| Working branch | local/q-h1-recovery |
| Starting commit | 8778874d3505 (origin/feature/batch-1-2-cloud) |
| Functional scope | Verdicts for open RP items of HYG5-RECOVERY-PLAN/HYG7 (HYG8-RECOVERY-VERDICTS.md), register delta (HYG8-REGISTER-DELTA.tsv), recovery branches local/q-h1-recover-<rp> for unreserved, unprotected RECOVER items. No product code edits on this branch. |
| Shared-file reservations | docs/evidence/repo-hygiene/HYG8-*; docs/evidence/queue/Q-H1-STATUS.md |
| Start UTC | 2026-12-17 |
| Status | DELIVERED (checkpoint 2: all RP verdicts, tests executed) |
| Last pushed SHA | see git log of this branch |

## Delivered
HYG8-RECOVERY-VERDICTS.md (RP-04a, 04b, 05, 06, 09, 11, 12, 15, 16 decided; RP-07/08/10/13/14/17 not worked), HYG8-REGISTER-DELTA.tsv, HYG8-BUNDLE-VERIFICATION.md. Recovery branches (pushed, local-only candidates for Cloud review): local/q-h1-recover-rp05 (429167295), rp04a (6ed3b850b), rp11 (6c2f41502), rp12 (8786efcf2).

## Executed
git fetch of every source head and equality with the recorded SHA; diffs against the integration head; offline `dotnet restore --source <nuget cache>` attempted.

## Executed (checkpoint 2)
- RP-04a: `CostOfSalesDerivationTests` 9/9 passed (unit, flock -o, -nodeReuse:false). Opus accounting review still required.
- RP-05: unadapted fix2 FAILED 13/14 on PG (rewind forbidden by migration 0031 trigger); adapted branch 14/14 passed via `local-pg-test.sh --expect SecondAdministratorBootstrapTests=14` (LOCAL EVIDENCE).
- Second batch verdicts: RP-07 blocked (design), RP-08 already present, RP-10 archive-only, RP-13 already named, RP-14 blocked (owner), RP-17 archive-only.

## NOT RUN
Rest of the unit/PG suites; rp11/rp12 are docs only (nothing built).

## Open owner questions (once)
1. RP-06: revive `feature/pg-template-db` (PG suite clone-from-template; provisioner seams; relates to protected backend.yml)? yes/no.
2. RP-15: keep `scripts/ops/merge-only-check.js` (+test) from `claude/ls-000-package` as a merge helper, or reject it together with the Local SDK/launcher chain (about 35 branches)?
