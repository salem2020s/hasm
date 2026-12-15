# P-REC (N1) progress (LOCAL EVIDENCE)

Unit tests: `dotnet test --filter FullyQualifiedName~Recurring` = 140 passed, 0 failed, 0 skipped (includes the pre-existing engine and scheduler tests; new files: RecurringTemplateModelTests, RecurringTemplateValidatorTests, RecurringTemplateServiceTests, RecurringSchedulerTickTests, RecurringCatchUpWindowTests).

Covered: refusal codes (`RecurringTemplateCodes`: not enabled, not found, revision mismatch, already paused / not paused, paused, cycle skipped, cycle has run, already skipped, out of range, run not found / not failed); two-claimant concurrency (16 parallel claims, exactly one creates); skip-versus-claim race (exactly one wins per cycle); two schedulers ticking in parallel (each cycle produced once); 30-minute stale claim (29:59.9999999 in flight; 30:00 expired as claim_expired then retried as attempt 2; a paused template is not expired or retried); catch-up window 0 / 1 / 3 / 5 / 31 and invalid 32; pass cap defers without skipping; bounded retry exhausted.

Mutation proofs (applied together, then reverted; 7 tests failed, 133 passed):
- paused check removed from claim -> `Claim_of_a_paused_template...`, `Guarded_run_store_blocks...`, `Pause_between_listing_and_claim...` fail;
- "cycle has a run" refusal removed from skip -> `Skip_refused_when_cycle_has_a_run...`, `Skip_and_claim_of_the_same_cycle_concurrently...` fail;
- `Start` removed from the frozen-column set -> `Frozen_columns_are_exactly_the_0079_trigger_set`, `Replace_refuses_each_frozen_column...` fail.
An earlier run found a real defect in my first tick ordering (a template at the back of the deferral queue was re-deferred behind one that had already run); fixed by keeping the previous deferral order (`Deferred_templates_are_offered_first_in_the_next_tick`).

Decisions (ordinary, mine): pause/resume of an already paused/active template is refused (0079 is silent); the validator also refuses a time zone that does not resolve on the host (the engine fails closed on it anyway); no permission checks in the service (Cloud wiring, see REQUEST-cloud.md); the in-memory run store used in tests mirrors 0073 semantics and is test-only.
