# DP-02 registry-bookkeeping request addendum: 7 unregistered PostgreSQL test classes (2026-12-15)

> RENUMBERED (D-668, 2026-12-15): company numbers in this document follow the dense numbering 0077 report designer (was 0078), 0078 stock reservations (was 0079), 0079 recurring template (was 0080), 0080 reversal dimension guard (was 0081), 0081 FX rate sources (was 0082), 0082 indexed audit evidence (was 0086). The scratch placeholders 0077/0083/0084/0085 named in older text are no longer needed (0076..0082 are contiguous). Hashes quoted here are the CURRENT ones of the r5 package; counts are unchanged.

Status: REQUEST ONLY. `.github/workflows/backend.yml` was NOT edited; no PostgreSQL was run (build and `--list-tests` discovery only, no database). Base: `origin/feature/batch-1-2-cloud` at 0c5ef0adb. Origin: finding O-1 of `docs/review-records/n4-11fact-patch-confirmation-2026-12-15.md`; it supersedes the six-class table of `docs/review-records/local-v2-pg-registry-request.md` (which omits EmergencyAccountDatabaseTests).

## 1. Reproduction (exact)

`nice flock /run/hasm-cloud-pg/heavy-build.lock dotnet build tests/integration/Hasm.Database.IntegrationTests -c Debug` (0 errors), then `dotnet test tests/integration/Hasm.Database.IntegrationTests --no-build --list-tests > list.txt`, then `node tools/verify/pg-shard.js discover --list list.txt` fails with exactly:

```
::error::PostgreSQL shard verification FAILED:
 - discovered class EmergencyAccountDatabaseTests is not in the registry
 - discovered class ControlConfigurationReaderTests is not in the registry
 - discovered class MigrationReferenceDataReaderTests is not in the registry
 - discovered class AllocationOpenGateTests is not in the registry
 - discovered class AllocationWriteSeamTests is not in the registry
 - discovered class ChequeWriteSeamTests is not in the registry
 - discovered class CashPostingD214QaTests is not in the registry
```

Registry today (ci-guard `parseRegistry`): 622 classes, sum 3634 (equals the header title). The hosted `postgres-integration` step "Whole-assembly discovery equals the registry" therefore fails on this branch until these are registered. Nothing else is reported (no per-class excess, no registered-but-undiscovered class).

## 2. Per class

All are `[PostgresFact]` only (no theories, no plain Fact, so the listed method count equals the executed count; pg-shard lists a theory once, here irrelevant). Shard = pg-shard greedy assignment with `pg-shard-weights.json` (no weight for these, default per-test estimate), registry plus these 7 classes.

| Class | File (under tests/integration/Hasm.Database.IntegrationTests) | Facts (listed = source) | Introduced | Tests | Shard of 4 / of 8 |
|---|---|---|---|---|---|
| EmergencyAccountDatabaseTests | EmergencyAccountDatabaseTests.cs | 12 | 6295e2d4a 2026-12-14 `wip(idn-002/003)`: "compiled, not run" | emergency account create/activate/deactivate/rotate, DR reset, never-administrator, tamper refusal (IDN-002/003, D-652/D-653) | 2 / 4 |
| ControlConfigurationReaderTests | Lw19/ | 3 | 0e951e9c3 2026-12-15 LW-M19 | read-only control-configuration snapshot reader | 4 / 8 |
| MigrationReferenceDataReaderTests | Lw19/ | 3 | 0e951e9c3 (same) | migration reference-data reader (codes, item account, per-company isolation) | 2 / 5 |
| AllocationOpenGateTests | Lw21/ | 1 | 0938a5188 2026-12-15 LW-M21 T-QA-001 | open test gate allocation scenario | 1 / 3 |
| AllocationWriteSeamTests | Lw21/ | 1 | 53594e6b7 2026-12-15 LW-BATCH1 | closed gate answers 401/403/404/501, never writes | 4 / 7 |
| ChequeWriteSeamTests | Lw23/ | 1 | 53594e6b7 (same) | gate and branch checks before any write | 1 / 3 |
| CashPostingD214QaTests | Lw28/ | 4 | 168562b5f (+34c55cdd0, 7f70478d3, c65d74c16) LW-M28 | D-214 cash posting QA under the test-only open gate | 4 / 1 |

Introduced via the merges of the Local V2 integration (`claude/local-v2-integrate`, merged at 35d3b9671) and the IDN-002/003 branch into `feature/batch-1-2-cloud`.

## 3. Registry change (SHOWN, not applied)

Add as the last entries inside `EXPECTED = { ... }` (after the LW-M14 block, before the closing `}` at about line 658) and change the carrier title:

```diff
                 "DocumentMovementEndpointTests": 7, ... (last existing LW-M14 line unchanged)
+                # DP-02 addendum 2026-12-15 (raise-only): seven PostgreSQL classes found unregistered by whole-assembly discovery; counts equal discovery and source ([PostgresFact], no theories) = 25. Execution on PostgreSQL: see the addendum request.
+                "EmergencyAccountDatabaseTests": 12, "ControlConfigurationReaderTests": 3, "MigrationReferenceDataReaderTests": 3, "AllocationOpenGateTests": 1, "AllocationWriteSeamTests": 1, "ChequeWriteSeamTests": 1, "CashPostingD214QaTests": 4,
 }
-        name: Registry of the expected PostgreSQL test counts (3634 tests, checked per class by the gates above)
+        name: Registry of the expected PostgreSQL test counts (3659 tests, checked per class by the gates above)
```

Header arithmetic (script-computed with `parseRegistry`):

| Scenario | Classes | Sum |
|---|---|---|
| Current registry | 622 | 3634 |
| + these 7 classes (12+3+3+1+1+1+4 = 25) | 629 | **3659** |
| + also the 11 N-4 EntityLookupPostgresTests facts (separate authorization, validation branch `validation/n4-pgfacts`; reviewed in the N-4 confirmation, scratch edit 3634 to 3645) | 630 | **3670** |

The 11 reservation-resolution facts are NOT part of this or of any current authorization and are not counted. Total with S6/company-chain candidates is a different request (see `local-v2-pg-registry-request.md` section on 3794 etc.) and is not touched here.

## 4. Execution status (honest)

* Never executed by any cloud-validate run: the wrapper builds its filter class-exactly from the registry (`filterFor`), so an unregistered class is not run even when its file is in the tested tree. The FULL SUITE PASS runs recorded in `docs/AUTONOMOUS-PROGRESS.md` (run 1797317687 on 1b909739, 3692 executed; run 1797339806 on the S6 line, 3805 executed) used registry-driven filters; additionally 1b909739 does not contain the six Lw19/21/23/28 files (only EmergencyAccountDatabaseTests.cs), and the S6 line is a different tree. None of the 7 classes appears in any FULL SUITE PASS evidence.
* Author-recorded Local evidence (LOCAL EVIDENCE only, via `local-pg-test.sh`, subset gate, not Cloud): MigrationReferenceDataReaderTests 3/3 and ControlConfigurationReaderTests (5 facts passed in the 0e951e9c3 message, VALIDATION.md rows 4 and 10; note the older rows said 2/2, source says 3), AllocationWriteSeamTests 1, ChequeWriteSeamTests 1 (VALIDATION.md line 17), AllocationOpenGateTests 1/1 (commit message "PG 1/1"), CashPostingD214QaTests 4/4 (commit messages "PG 3/3", "PG 4/4"; the later L-8 assertion tightening in c65d74c16 was NOT re-run: "it compiles", local-v2-lows2-report).
* EmergencyAccountDatabaseTests (12): compiled, NOT RUN anywhere (REQUESTS.md line 23, commit 6295e2d4a). Highest risk.

## 5. DP-02 condition and what must run first

DP-02 (CLAUDE-OPERATIONS-REFERENCE.md section 7) requires the count to be verified against actual execution (TRX via `check-shard`/`verify`) before it is added; a count from source alone is not enough, and the hosted `pg-shard` fails a count that differs from execution. So first run an isolated validation of these classes: all 7 need it on the exact integration head (CashPostingD214QaTests also because of c65d74c16; EmergencyAccountDatabaseTests because it never ran; the other five have only Local evidence, which is not Cloud evidence). Method: one `scripts/test-pg/cloud-validate.sh` run (`--trusted-ref`, lead only, LOCAL EVIDENCE label) of a validation branch whose temporary registry contains these 7 lines (plus EntityLookupPostgresTests if the N-4 authorization is used in the same run), at least the shards listed above (of 8: 3, 4, 5, 7, 8, 1 for these seven plus shard 2 for EntityLookup; simplest and conclusive: a full 8-shard FULL SUITE PASS). Any failing fact is fixed (test or code) before registration; the count lines are corrected to discovery if they differ.

## 6. Recommendation

Authorize the 7 registry lines exactly as shown (3634 to 3659) after the isolated validation of section 5 passes on the final head; if the owner also authorizes the N-4 patch, validate and register both in one run (3670). Do not register EmergencyAccountDatabaseTests on source count alone. Alternative if validation is delayed: exclude nothing and do not open the batch PR yet, since the hosted discovery step fails closed until these seven are registered (a lowered or skipped approach is not acceptable). Independent review of the final diff (ci-guard line `registry bookkeeping edit: 7 classes added, 0 counts raised, header 3634->3659`) is required before merge.
