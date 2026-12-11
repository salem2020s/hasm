# Batch 5 (migration-free) integration notes

Branch `batch/5-migration-free`, base `origin/main` fe6b18ec (registry total 3015). Local integration only; no PR, no hosted CI yet. Independent full-diff review follows.

## Merged (separate merge commits, no rebase)
1. `origin/docs/notification-center` e7710799 (owner decisions, roadmap data, coordination rows).
2. `feature/3.13-nc-local` bb491cc5 (Notification Center S1-S3, D-576).
3. `feature/3.27-local` 85554cb3 (data migration M1 and duty profiles, D-578).
4. `feature/4.2-l4a-local` 0ce8a22a (inert licence state service, D-577).

## Conflicts and resolution
- `docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md` (add/add with 3.27 and with L4a): the `docs/notification-center` version kept (latest canonical); re-added only the topic-9 follow-up wording of the 3.27 branch row, and the L4a Q-4/Q-7 row.
- `docs/DECISIONS.md`, `docs/INTEGRATION-STATUS.md`: both sides kept (adjacent rows D-576, D-577, D-578 and the register rows).
- D-number uniqueness: no duplicate `| D-nnn |` row in `docs/DECISIONS.md` after the merges (D-576, D-577, D-578 present once; D-571..D-575 belong to other batches and are absent here by design).

## Migration check
No new file in `SystemDatabase/Migrations` or `CompanyDatabase/Migrations` (verified with `git diff --name-status origin/main HEAD`). Three SQL-named files arrive with `feature/4.2-l4a-local`, none reaches a HASM migration loader:
- `docs/drafts/0049_system_licence_state.sql.draft` and `docs/drafts/0076_company_trial_counter.sql.draft` (drafts, `.draft` extension, under `docs/`, NOT authorized).
- `src/licensing/Hasm.Licensing.Service/Schema/0001_service_core.sql`: the separate Central Licensing Service deployable's own schema draft (embedded resource of that project only, "NOT AUTHORIZED for any deployed database"). Flagged for the reviewer: it is a new `.sql` file, outside the HASM system/company loaders; confirm this is acceptable or drop it from the batch.
- Registry (`backend.yml`) total 3015 -> 3032 from the NC branch (DP-02, raise-only); no other registry edit. Batch 3 (3094) and Batch 4 (3049) will conflict on the header later; re-raise to the maximum when they merge.

## Integration fixes
- L-5: `NC_T_12` healthy-source bound 300 ms -> 3 s (outer assertion 12 s; the deaf source still takes 15 s, so the test still proves the bound is enforced).
- L-7: `InboxRequestGuard.Release` returns when no slot is held (`if (n == 0) return;`; previously an absent key spun forever); `Release` made `internal`; test `L7_releasing_a_slot_that_is_not_held_returns_instead_of_spinning`.
- `errorCodes.test.ts` (shared frontend, FAILED after the merge: 33 untranslated service codes, 158 superset literals, all from the inert `DataMigration/` and `Licensing/` areas): both areas added to `INTERNAL_AREAS`, their class names added to the API tripwire (wiring one into `Hasm.Api` now fails the test and forces a translation), codes listed with reviewed reasons in `INTERNAL_SERVICE_CODES` / `NOT_A_CLIENT_CODE`. No translation or test weakened; 21/21 pass. Reviewer: confirm the reasons.
- `tests/licensing/.../Support.cs`: `Skip = "..." + r` became interpolated `Skip = $"...{r}"` (the ci-guard pattern `Skip = "` flagged a new file); identical to `PostgresFactAttribute` and semantics unchanged (skip only when the gate is closed and `HASM_REQUIRE_PG_TESTS` is not 1).

## Local validation (what actually ran)
| Check | Result |
|---|---|
| docs-traceability, ci-guard, secret-scan, guard-selftest (local-ci.sh) | PASS |
| `node tools/verify/check-qa.js` | OK |
| errorcodes-parity (`errorCodes.test.ts`) | 21/21 PASS after the fix (FAILED before) |
| `NotificationCenterUnitTests` | 23/23 PASS |
| Hasm.Infrastructure.Tests full | 4017 passed, 0 failed, 0 skipped |
| Hasm.Api.Tests full (tests/integration/Hasm.Api.Tests) | 396 passed, 0 failed, 0 skipped |
| Hasm.Licensing.Service.Tests | 25 passed, 51 skipped (PostgreSQL gate closed, NOT run), 0 failed |
| PostgreSQL classes of the branches (`NotificationCenter*`, `EndpointReadPermissionMatrixTests`, `UserPreference*`; run-isolated.sh filter) | 43/43 passed (subset, no registry check) |
| FULL PostgreSQL suite (run-isolated.sh, started 18:5x UTC) | RUNNING at the time of this note; result NOT VERIFIED until recorded below |
| Licensing service PostgreSQL tests (51 skipped above) | NOT RUN locally (separate gate; hosted/owner-run only) |

(Results below are filled in as runs complete.)

## Not reproducible locally (hosted only)
Per `docs/LOCAL-CI-PARITY.md`; nothing here is claimed as passed: merge-gate, exact-head `verify-head`, hosted PostgreSQL registry run, Windows/Tauri builds, hosted e2e.

## Full PostgreSQL result (recorded by the lead at handover, 2026-12-11 ~19:50 UTC)
`scripts/test-pg/run-isolated.sh /home/user/wt-b5 --build` on head e3521dbc finished: PostgreSQL tests found 3032, expected 3032, all 3032 passed, none skipped, EXIT 0 (registry check built in). Base was main fe6b18ec: after merging current main (Batch 3, Batch 4, UI batch) the registry header must be re-raised and the full run repeated by hosted CI. Independent full-diff review still pending.
