# LW-V3 final

**INITIAL ELIGIBLE WORK EXHAUSTED; V3 NOT COMPLETE.** Not release-complete. Base HEAD c73d06c2; no V2 commit replayed; no push.

## Per item
| ID | Status | Commit | Validation actually seen |
|---|---|---|---|
| V3-I01 | DELIVERED-VALIDATED (slice) | d0538fae0, 762fc59ab | LinuxDeploymentFilesTests 26/26; owner-run shell suite 38/38 after a fix (first run 36/2) |
| V3-I02 | DELIVERED-VALIDATED (slice) | 03513ca4e | RecurringSchedulerTests 15/15 passed |
| V3-I03 | DELIVERED-VALIDATED (slice) | 03513ca4e | CostOfSalesDerivationTests 9/9 passed |
| V3-I04 | DELIVERED-VALIDATED (slice) | b71e91af5 + test fix | typecheck clean, build ok, web 3018 pass / 3 fail (unrelated: messages.test lwb1 catalog not merged, errorCodes x2), entityPicker 10/10 |
| V3-I05 | BLOCKED-PARTIAL | see git log | docs only; link targets checked by listing; Arabic review external (N-5) |

Backend and frontend are compiled and tested after the owner's restore and npm ci. The 3 remaining web test failures are recorded in METRICS.md, not waived.

## Remaining ledger
All 72 ledger rows re-read. 63 rows are BLOCKED (no named unlock, reservation or dependency in this V3: listed in STATE.md); the 9 rows partly offered (T-LNX-001, T-LNX-004, T-PRT-002, T-INV-010, T-UI-002, T-UI-003, T-UI-004, T-UI-006, T-QA-007) are complete only for their initial slice. None of the 72 has accepted evidence.

## Dependency list to continue
1. N-1: `/run dotnet restore src/backend/Hasm.slnx`, then rerun the LinuxDeploymentFilesTests, RecurringSchedulerTests and CostOfSalesDerivationTests filters.
2. N-2: `/run bash scripts/linux/tests/test-linux-package.sh`.
3. N-3: `/run npm ci --prefix src/frontend`, then typecheck, test, build.
4. N-4: Cloud lookup adapters and row-label contracts for I04.
5. N-5: Arabic review and native-host evidence.
6. Owner-controlled allowlist refresh for any other ledger row.
Owner exports with /finish after clean commit.
