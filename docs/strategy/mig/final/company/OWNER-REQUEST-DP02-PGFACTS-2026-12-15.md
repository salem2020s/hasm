# Owner authorization request DP-02-PGFACTS: registry bookkeeping and first execution of 22 PostgreSQL facts (2026-12-15)

> RENUMBERED (D-668, 2026-12-15): company numbers in this document follow the dense numbering 0077 report designer (was 0078), 0078 stock reservations (was 0079), 0079 recurring template (was 0080), 0080 reversal dimension guard (was 0081), 0081 FX rate sources (was 0082), 0082 indexed audit evidence (was 0086). The scratch placeholders 0077/0083/0084/0085 named in older text are no longer needed (0076..0082 are contiguous). Hashes quoted here are the CURRENT ones of the r6 package; counts are unchanged.

Prepared by the Cloud lead's subagent on `claude/dp02-auth-request` (base `origin/feature/batch-1-2-cloud` `f5cc41bd1`). Documentation only. STATUS: NOTHING HAS BEEN EXECUTED, NOTHING IS AUTHORIZED, no protected file, patch or registry was edited (the diff below is only shown). This is a request, not an action.

## 0. Hash verification (recomputed with `sha256sum` on this base)
| Patch | sha256 | Equals the instruction |
|---|---|---|
| `docs/strategy/mig/final/company/patches/pg-tests-n4-entity-lookup.patch` | `882e8704a17a6a34332d06459e4feed21c55107bd8282f66cb477f7408ef8c90` (supersedes `45f03d241687932a9d47e822011add1778fb1abedad23bd9970bcbe7c075c501`, see note below) | yes |
| `docs/strategy/mig/final/company/patches/pg-tests-resv-resolution-store.patch` | `aa4f3d985bfc82c7dd552feab6eb4de676834178be5ab1b8ce7e6d9c8f47800a` | yes |

Both are also the hashes in `INDEX.md`. A different hash voids this request.

## 1. What is requested
Two things, in one decision:
- **A. Registry bookkeeping (DP-02) in the protected `.github/workflows/backend.yml`:** add two registry lines and raise the registry header total, exactly as in the diff below (the owner-approved exact-diff approval, as `docs/CLAUDE-OPERATIONS-REFERENCE.md` section 7 requires for the comment line).
- **B. Permission to execute the never-executed PostgreSQL facts** of the two patches once, on a throwaway validation branch (section 3), to check the registry counts against actual execution.

| Patch (sha256 above) | Class (one new file each) | Facts (`[PostgresFact]`, no theories, no role facts) | Count |
|---|---|---|---|
| pg-tests-n4-entity-lookup | `EntityLookupPostgresTests` (`EntityLookupPostgresTests.cs`, base `Lw14TestBase`) | Party_lookup_searches_pages_in_code_order_and_shows_only_the_server_label; A_branch_scoped_holder_sees_only_the_branches_and_branch_documents_of_the_grant; Every_refusal_is_the_same_403_and_a_session_never_reads_another_company; Hostile_input_is_refused_cleanly_without_server_errors_or_leaks; Warehouse_lookup_applies_the_warehouse_grant_and_the_branch_scope_in_the_query; Bank_accounts_exclude_cashboxes_follow_the_branch_grant_and_widen_through_nothing_else; Bank_sessions_are_listed_only_for_accounts_the_caller_may_view_and_need_the_reconciliation_view; A_descending_document_cursor_chain_with_tied_dates_visits_every_document_once_in_the_unpaged_order; Purchase_documents_need_the_purchasing_view_of_their_branch_in_the_query; Sales_documents_need_the_sales_view_in_the_query; Every_remaining_kind_runs_its_query_item_item_group_account_cost_center_and_fiscal_year | 11 |
| pg-tests-resv-resolution-store | `ReservationResolutionStoreFacts` (`ReservationResolutionStoreFacts.cs`, base `NegativeStockTestBase`) | Request_stores_the_request_and_the_frozen_selection_with_database_time_and_one_audit_event; Refusals_write_nothing_no_conflict_unknown_reversal_other_position_and_the_default_fail_closed_source; A_second_pending_request_for_the_same_reversal_is_refused_under_the_position_lock; Approve_inserts_the_approval_then_releases_through_release_kind_2_with_the_approval_id_and_audits_every_step; Requester_and_reversal_author_cannot_approve_and_nothing_changes; A_reversal_that_cannot_be_posted_or_a_poster_that_throws_rolls_back_the_approval_the_releases_and_the_audit; A_selected_reservation_released_meanwhile_makes_the_approval_stale_and_nothing_is_written; Two_concurrent_approvals_serialize_on_the_position_lock_exactly_one_executes; The_store_waits_for_the_costing_engines_position_row_lock_before_it_reads_anything; A_new_request_for_the_same_reversal_is_accepted_after_the_first_was_approved; An_expired_reservation_never_counts_toward_the_shortfall_like_the_posting_guard | 11 |
| Total | 2 classes | | 22 |

Count evidence (no PostgreSQL executed): the source has 11 `[PostgresFact]` per file; in a scratch worktree of `origin/feature/batch-1-2-cloud` (removed afterwards) both patches applied cleanly with `git apply`, `dotnet build` of `Hasm.Database.IntegrationTests` succeeded, and `dotnet test --no-build --list-tests` listed each of the 22 fact names once (11 + 11). The reservation-resolution facts only compile with the 0078 schema constants, so for discovery only the candidate file `CompanySchema.StockReservation.cs.candidate` was copied into the scratch tree (not committed anywhere). Execution of the reservation-resolution facts needs the full company chain (S6, placeholders, the six chain patches, `integration-pins-0077-0082.patch`; see section 3 prerequisite).

### Exact diff for `.github/workflows/backend.yml` (shown, NOT applied; produced on a scratch copy)
Base registry sum, recomputed by script (comments ignored): 622 entries, sum 3634 = the current header. 3634 + 22 = 3656.
```diff
@@ -331,5 +331,5 @@ jobs:
-        name: Registry of the expected PostgreSQL test counts (3634 tests, checked per class by the gates above)
+        name: Registry of the expected PostgreSQL test counts (3656 tests, checked per class by the gates above)
@@ -656,4 +656,8 @@ jobs:
                 "DocumentMovementEndpointTests": 7, ... (existing last registry line, unchanged)
+                # N-4 entity lookup facts (patch pg-tests-n4-entity-lookup.patch; no migration); count by source discovery, NOT YET EXECUTED, corrected by cloud-validate.sh if discovery or execution differs
+                "EntityLookupPostgresTests": 11,
+                # reservation-resolution SQL store facts (patch pg-tests-resv-resolution-store.patch; company chain 0078 required); count by source discovery, NOT YET EXECUTED, corrected by cloud-validate.sh if discovery or execution differs
+                "ReservationResolutionStoreFacts": 11,
             }
```
Header arithmetic: the header must equal the registry sum of the tree the lines land in. On today's base it is 3656. Other registry requests are pending (S6 to 3747, 0077-0082 +34, Q-R7 guard +19 = 3800); if they land first, this request adds 22 on top (3822 on that composition); the header is always recomputed from the actual base at apply time.

## 2. Safety statement
- Test-only: two new test files; no production source, no SQL, no schema, no migration (no number allocated, no D-214, no 0074 activation), no permission or role change, no data.
- Protected file: only `.github/workflows/backend.yml`, only the registry additions DP-02 describes (two new class lines with a comment line each, header recomputed). No line is lowered, removed, reworded or reordered; no shard filter, shard count, trigger, permission, required check, runner or execution setting is touched; no test is skipped or excluded.
- DP-02 conditions (`docs/CLAUDE-OPERATIONS-REFERENCE.md` section 7) apply: each count is independently reviewed against actual discovery (`pg-shard.js discover`) AND actual execution (TRX, `total executed N, registry M`); `ci-guard.js` must be green; ci-guard does not check discovery or execution itself.
- Review state of the bytes: N-4 patch: Opus review and delta approve at `docs/review-records/n4-entity-lookup-review-2026-12-15.md` (that record names the earlier 10-fact patch `6235e057`); the current 11-fact bytes `45f03d24...` (void, superseded by `882e8704...`) were hash- and count-checked (11 facts) by the Opus record `review-lows-followup-review-2026-12-15.md`, so the 11th fact (Sales_documents_need_the_sales_view_in_the_query) has no separate line-by-line approve of its own beyond that check. Reservation-resolution patch: Opus review plus delta approve at `docs/review-records/resv-resolution-sqlstore-review-2026-12-15.md` (open: Lows N-1 to N-3, no Medium, no High).

## 3. Proposed execution procedure (for the owner to authorize)
Precedent: `origin/validation/s6-0076-delta7` (head `b0764d2e4`), an UNMERGED NO-PR validation branch run through the wrapper with LOCAL EVIDENCE labels.
1. The lead creates a throwaway branch `validation/dp02-pgfacts-<n>` from `origin/feature/batch-1-2-cloud` containing, in order: the S6 protected patch, the company chain (placeholders 0077/0083/0084/0085, the six chain patches 0077..0082, `integration-pins-0077-0082.patch`; all already needed by the pending exact-hash authorizations and used only on this throwaway branch), the two patches above, and the two registry lines of section 1. No PR is opened; the branch is never merged.
   Prerequisite not yet satisfied (NOT VERIFIED): the chain patches were issued on S6 hash `10b2896c`, the S6 patch today is `b2b1c709` (`OWNER-UNLOCK-REGISTER-2026-12-15.md` finding 4); the lead must first show the chain applies on today's S6 patch, otherwise only the N-4 class (no migration needed) is run and the reservation-resolution class waits.
2. Run only through `scripts/test-pg/cloud-validate.sh --sha <40-hex> --shards 8 --workers 2 --run-id <n> --trusted-ref origin/validation/dp02-pgfacts-<n>`, the wrapper taken from `origin/main`'s copy, `--trusted-ref` passed by the lead only, per `docs/CLOUD-PG-VALIDATION.md` (admission under 65 percent CPU, one heavy-build lock, isolated 5433 clusters, never 5432, `env -i`, own-run cleanup). Result is labelled LOCAL EVIDENCE; hosted CI remains authoritative.
3. Strict gate: TRX executed equals expected for both classes (11 and 11), zero skipped, whole-suite verdict `FULL SUITE PASS (LOCAL EVIDENCE ...)`; other classes unchanged. Failures are diagnosed by name: a defect in a fact (fixture, expectation of the fact itself) is corrected in the patch with a new hash recorded and re-reviewed; assertions are never weakened, deleted or skipped to pass; a production defect that a fact exposes is REPORTED with evidence, not patched in this task.
4. Afterwards: the registry lines (with counts corrected to executed numbers if they differ, never lowered below an executed count) travel through the normal reviewed path to `main` under the batch PR, with the DP-02 independent review of each count against discovery AND execution on the exact head and hosted CI; the throwaway branch stays unmerged as evidence. If any fact stays red, its class line is not added.

## 4. Reply wording, scope limits, risks
Accept (one message):
"DP-02-PGFACTS accepted: authorize (A) the exact registry diff of OWNER-REQUEST-DP02-PGFACTS-2026-12-15.md section 1 for `.github/workflows/backend.yml` (two class lines EntityLookupPostgresTests 11 and ReservationResolutionStoreFacts 11, header recomputed to the registry sum at apply time), for patches with sha256 882e8704a17a6a34332d06459e4feed21c55107bd8282f66cb477f7408ef8c90 and aa4f3d985bfc82c7dd552feab6eb4de676834178be5ab1b8ce7e6d9c8f47800a, and (B) the throwaway unmerged no-PR validation run of section 3 through cloud-validate.sh with the lead's --trusted-ref."
Decline: "DP-02-PGFACTS declined" (the facts stay unexecuted and unregistered; the classes are then not in the registry, so a merged copy of the patches would fail the discovery gate, hence they stay unmerged).

NOT requested: any migration or SQL authorization, D-214, 0074 activation, any other protected file, any change to the production code, any registry change beyond these two lines, any waiver of review or hosted CI, merging the validation branch.

Residual risks and what stays NOT VERIFIED: all 22 facts and the store SQL have never run on PostgreSQL (they may fail; fixing a fact changes the patch hash and needs its review); the reservation-resolution facts write as the database owner, so runtime-role grants are NOT checked (a role fact is a TODO before activation, review L-1); the real reversal poster is a test double; LOCAL EVIDENCE is not hosted CI; chain-on-S6-`b2b1c709` applicability NOT VERIFIED; the 0078 and S6 SQL stay unauthorized candidates; registry sum and header may shift if other registry requests land first.

## 5. Status
Nothing has been executed: no PostgreSQL run, no registry edit, no validation branch, no authorization given. Only discovery (`dotnet build`, `dotnet test --list-tests`) in a removed scratch worktree.

## Addendum 2026-12-15: N-4 patch re-pinned
SUPERSEDED 2026-12-15: old hash 45f03d241687932a9d47e822011add1778fb1abedad23bd9970bcbe7c075c501 is stale (two test defects, fixed on origin/validation/n4-pgfacts-fix @ 4e0ba92357eeb935c134e157c61778562ede029d: (1) the no-permission holder used ConfigView which every test role already has, now WarehousesView; (2) the SQL-injection text q=' OR 1=1 -- is a legitimate parameterized literal search returning 200 and an empty result, no longer in the 4xx loop, asserted separately). Corrected test file sha256 c166e696ad416345ffd8347362dbbecafce55f2e744c538cf0e4bd9c879570c4; NEW patch sha256 882e8704a17a6a34332d06459e4feed21c55107bd8282f66cb477f7408ef8c90 (19549 bytes; registry line EntityLookupPostgresTests 11 and header 3634 to 3645 unchanged, they live in the owner request, not in the patch). Evidence: the fixed branch passed all 11 facts on real PostgreSQL (shard 1: 473 executed, 473 passed, 0 skipped; LOCAL EVIDENCE, run dir /root/hasm-cloud-validate/1797351557; SUBSET PASS only, not a full-suite result). The NEW hash still needs independent confirmation.
