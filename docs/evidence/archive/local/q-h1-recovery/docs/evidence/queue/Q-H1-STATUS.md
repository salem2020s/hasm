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
| Status | DELIVERED (checkpoint: first batch of verdicts) |
| Last pushed SHA | see git log of this branch |

## Delivered
HYG8-RECOVERY-VERDICTS.md (RP-04a, 04b, 05, 06, 09, 11, 12, 15, 16 decided; RP-07/08/10/13/14/17 not worked), HYG8-REGISTER-DELTA.tsv, HYG8-BUNDLE-VERIFICATION.md. Recovery branches (pushed, local-only candidates for Cloud review): local/q-h1-recover-rp05 (429167295), rp04a (6ed3b850b), rp11 (6c2f41502), rp12 (8786efcf2).

## Executed
git fetch of every source head and equality with the recorded SHA; diffs against the integration head; offline `dotnet restore --source <nuget cache>` attempted.

## NOT RUN
- RP-05 PG test (`local-pg-test.sh --class SecondAdministratorBootstrapTests`, expected 14, registry count unchanged): first attempt refused (packages not restored); the restore and test then sat behind the shared heavy lock for 17+ minutes and were stopped by me (my own PIDs). NOT VERIFIED; Cloud runs cloud-validate.sh anyway.
- RP-04a unit test (CostOfSalesDerivationTests, expected 8 facts incl. 4 new): restore queued behind the lock, stopped. NOT VERIFIED.
- Nothing built locally for rp11/rp12 (docs only).

## Open owner questions
RP-06 revive pg-template-db; RP-15 keep merge-only-check.js or reject the Local SDK chain.
