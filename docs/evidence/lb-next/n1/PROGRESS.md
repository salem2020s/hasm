# P-REC progress (LOCAL EVIDENCE)

| slice | status | evidence |
|---|---|---|
| M2-REC-00 | DONE (local, runtime role) | see below |
| M2-REC-01b, M2-REC-02 | DONE (unit) | Master2RecurringDraftAdapter.cs (`Master2RecurringDraftAdapter`, boundary `IRecurringCommercialDraftService` + `CommercialDocumentServiceDraftBoundary`); Master2RecurringDraftAdapterTests 12/12. Draft only (SubmitIntoApproval refused `recurring_draft_mode_not_supported`, M2-REC-03 is Cloud); fixed order registered type, mode, payload seam, actor seam, type agreement, create; idempotency key = `Request.IdempotencyKey` unchanged; replay same payload = success with existing id; changed payload (`idempotency_key_reused`) = `recurring_draft_idempotency_conflict`; exception text never mapped. Mutation: key + attempt suffix failed `The_request_idempotency_key_...`; registered-type check removed failed `An_unregistered_type_refuses_...`; both reverted. N-2 snapshot durability untouched (no storage). |
| M2-REC-01a | DONE | Master2RecurringDraftSeams.cs; Master2RecurringDraftSeamsTests 12/12 (unit). Mutation: actor default returning success failed 2 tests; reverted. Defaults refuse `recurring_payload_source_not_registered` / `recurring_draft_actor_not_registered`; `RecurringDraftSeamCaller` refuses null/empty args before the seam call and invalid answers/throws fail closed. PayloadRef never parsed. |

## M2-REC-00
- `SqlRecurringTemplateStore.ReplaceCoreAsync` now SETs only the runtime-granted mutable columns (payload ref, end date, pause columns, revision, updated by/at). The row is read in the same transaction first; a frozen-column change is refused in C# (`RecurringTemplateRules.FrozenColumns`) before the UPDATE. Lock modes and order unchanged (first statement of the unit is the row lock).
- L-6: the 0079 "cannot be skipped" trigger refusal maps to the stable code `SqlRecurringTemplateStore.SkipCycleHasRunRule` (`skip_cycle_has_run`). The triggers raise plain P0001 with no constraint name, so the message is the only discriminator; the other mappings are unchanged.
- L-2: the two `ThrowsAnyAsync<Exception>` are now `PostgresException` with SQLSTATE P0001 and "paused". L-3: the vacuous `InRange` is replaced by `committedEnds + refusedEdits == 5`.
- L-4: NOT done, file out of scope: N-21.
- New facts (MasterRecurringTemplateSqlTests Runtime_role_1..4): create, pause, resume, edit, unit replace, frozen-column refusal (7 columns, both paths), concurrent edits and a claim race run through the REAL runtime role (`RealResolver()`, not overprivileged), skip rule code.
- Commands: `bash scripts/test-pg/local-pg-test.sh --class MasterRecurringTemplateSqlTests --class MasterRecurringLifecyclePgTests --class MasterRecurringPersistenceInvariantTests --expect ...=15 / =7 / =4`. Executed 15/7/4 (counted from source), skipped 0, failed 0. LOCAL EVIDENCE under the real runtime role for the new facts; the old facts still use the admin single-principal resolver.
- Mutation proof: adding `document_type = document_type` to the SET made Runtime_role_1 and Runtime_role_3 fail with 42501 (permission denied); reverted, all green. (Runtime_role_2 passes under the mutant because C# refuses first.)
- N-6 stays OPEN (not cleared).
