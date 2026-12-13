# P3 PLAN: Phase 4.2 L4b/L4c service layer (inert)

Read: architecture 7.1, 7.2, 7.6, 7.7; L4a notes (reviews L4, L6, L9); D-569; D-595 (option A); existing `Licensing/State/*`.
Constraint found: existing tests pin the Licensing folder layout and forbid references to the State namespace from outside; any new layer there breaks 3 existing pins (NEEDS item 1). Chosen: new folder `Licensing/Gate/` (the only allowed production location), own inert scan, NEEDS entry.
Tasks:
- T1 `CountedActionGate.cs`: catalogue of counted actions, server-side fact derivation, seam, no-op default, enforcing implementation (unwired).
- T2 `OverLimitSelection.cs`: D-595 option A pure rules and port.
- T3 `TrialFloorReconciler.cs`: installation-wide floors, startup reconciliation, runner, usage factory (ever-created companies).
- T4 `LicenceStatusProjection.cs` and `docs/api-contracts/licence-status.md`.
- T5 adversarial unit tests (clock rollback, lineage mismatch/duplicate/missing/unregistered, floor bypass by restore/drop/wipe, option A semantics, never-throw, wiring scan).
- T6 MIGRATION-REQUEST-1 (registry, selection, local file), notes, DONE, NEEDS.
Done criteria: build 0 errors; new tests pass; no existing test edited; inert (scan); open questions recorded.
