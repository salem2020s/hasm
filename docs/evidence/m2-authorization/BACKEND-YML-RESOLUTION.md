# backend.yml resolution for the MASTER-02 merge (authorization request, exact bytes)

Status: PREPARED, NOT MERGED. Owner decision `OWNER-2026-12-15-0076-0082-DECISION-1-AND-LAUNCH` authorizes the DP-02 bytes at `838cf953` (sha256 `091b61c2086b17325e08b8fde9cb66558046b3768a46eeb0cf35da73de22f4bf`). The merge of `claude/m2-cloud-fixes` conflicts with four raise-only registry lines already on the integration branch (commit 0c3a1476). Resolution = authorized bytes + exactly those four lines.

- Resolved file sha256: `d322c0e33784880493d6f390252ee5bdbb871a0307cac8b58cba80fa90c7ace6` (computed from the real merge result of `feature/batch-1-2-cloud` @ 16870e09 with `origin/claude/m2-cloud-fixes` @ d9161bd9; identical to the earlier scratch value).
- Differs from the authorized bytes by 3 lines (diff below): header 3880 -> 3900 (+20), one comment line, one registry line (4 classes, 20 facts: IdentityReviewedTaggingTests 7, IdentityRotationTests 7, CompensationJournalWriterTests 5, NotificationCenterReceivablesDueTests 1; counts equal source, PostgresFact/PostgresRoleFact only, no theories).
- Checks run: no conflict markers; registry parses: 657 entries, 657 unique, sum 3900 = header; `pg-shard.js classes --shard N --of 8` yields 79/80/83/83/82/83/83/84 = 657; `node tools/verify/ci-guard.js --base origin/main`: "no weakening of verification found". No workflow step, job, condition, gate or count was removed or lowered; only additions.
- The 20 facts are validated by PostgreSQL only partially (IdentityRotationTests passed 7/7 in run 1797451237; the others awaiting pg-reg6). Not hosted CI.

## Exact diff (authorized 838cf953 -> resolved)
```diff
@@ -344,7 +344,7 @@
 
 
       - if: ${{ steps.reuse.outputs.reuse != 'true' }}
-        name: Registry of the expected PostgreSQL test counts (3880 tests, checked per class by the gates above)
+        name: Registry of the expected PostgreSQL test counts (3900 tests, checked per class by the gates above)
         # Exact expected count per PostgreSQL test class (theory cases counted individually). A new PostgreSQL test class MUST be added here, so a skipped, missing or unregistered test fails the job.
         # This is the single registry of both runner modes: the self-hosted twin of this job (backend-selfhosted.yml) reads it from this file. ci-guard allows it to be raised, never lowered.
         env:
@@ -677,5 +677,7 @@
                 "Chain0077ReportDesignerTests": 3, "Chain0077ReportDesignerRuntimeRoleTests": 1, "Chain0078ReservationTests": 8, "Chain0078ReservationRuntimeRoleTests": 1, "Chain0079RecurringTemplateTests": 3, "Chain0079RecurringTemplateRuntimeRoleTests": 1, "ReversalDimensionGuardTests": 8, "Chain0081FxRateSourceTests": 7, "Chain0081FxRateSourceRuntimeRoleTests": 1, "Chain0082AuditEvidenceIndexT
                 # LB-NEXT Batch 1 and Batch 2 integration invariants (DP-02 raise-only; owner exact-hash authorization requested separately): +16 facts, 4 classes.
                 "RecurringRunLedgerInvariantTests": 5, "ReservationResolutionInvariantTests": 5, "RecurringClaimRaceInvariantTests": 3, "StockLedgerReconcileInvariantTests": 3,
+                # DP-02 bookkeeping 2026-12-16 (raise-only; four new PostgreSQL classes, counts equal source: [PostgresRoleFact]/[PostgresFact] only, no theories) = 20. Phase 4.1 slice 1 (7+7), Phase 3.8D slice 1 (5), Phase 3.13 receivable_due source (1). Not yet executed: run through scripts/test-pg/cloud-validate.sh.
+                "IdentityReviewedTaggingTests": 7, "IdentityRotationTests": 7, "CompensationJournalWriterTests": 5, "NotificationCenterReceivablesDueTests": 1,
             }
         run: echo "registry carrier (the gates above read the EXPECTED block of this file)"
```
