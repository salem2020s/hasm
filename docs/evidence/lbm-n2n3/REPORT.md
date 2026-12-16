# LB-MASTER-01 N-2 / N-3 report (Cloud, claude/lbm-n2n3)

## N-3 (done in memory)
- `IRecurringTemplateUnit.ReplaceAsync(next, expectedRevision, ct)` added; `InMemoryRecurringTemplateStore` implements it under the held template lock (shared `ReplaceLocked`); unit rollback now also restores the template row.
- `RecurringTemplateService.UpdateAsync(actor, companyId, ...)` now does validate, boundary check (`PlanLockedAsync`) and `unit.ReplaceAsync` in ONE `WithTemplateLockAsync`. Legacy company-less overload unchanged (still unguarded, documented).
- SqlRecurringTemplateStore does not exist on this base and is Local's file (owner decision): spec in SPEC-atomic-replace-sql.md.
## N-2
- Authorized 0073/0079 cannot carry the hash (analysis in REQUEST-snapshot-persistence-migration.md); NO migration written. Delivered port `IRecurringSnapshotLedger`, fail-closed `DurableRecurringSnapshotRegistry`, in-memory ledger, SPEC-snapshot-registry-sql.md.
## Tests (in-memory only, no PostgreSQL)
`dotnet test Hasm.Infrastructure.Tests --filter FullyQualifiedName~Hasm.Infrastructure.Tests.Recurring`: 247 passed, 0 failed, 0 skipped (was 233 before: +4 MasterRecurringEditClaimTests, +10 DurableRecurringSnapshotRegistryTests). Only the Recurring namespace was run, not the whole project.
## Mutation evidence
Replaced the atomic path by "plan under lock, store-level replace after release": test `A_claim_that_wins_in_the_old_check_to_replace_gap_can_no_longer_coexist_with_an_applied_payload_edit` FAILED (246 pass / 1 fail); guard restored: 247 pass. Note `A_claim_that_arrives_between...` (blocking-hook test) did NOT fail under that mutation, so it is a complementary lock-blocking test, not the discriminating one.
## Risks
SQL stores unimplemented (Local); PG facts for Local to add are listed in the specs (no PG run here). Snapshot persistence blocked on owner migration authorization.
