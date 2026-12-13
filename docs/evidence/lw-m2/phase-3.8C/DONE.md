# P2 DONE: Phase 3.8C S2.0

## Scope delivered vs planned
S2.0 already existed on main before this package (see PLAN.md finding). Delivered by LW-M2: verification against plan section 5 and one new guard test file. **No existing file changed** (the list of changed existing files is empty; the only edit to a document is a status paragraph in `docs/PHASE-3.8C-IMPLEMENTATION-PLAN.md`). No production code changed, therefore behaviour for items without tracking is byte-identical by construction.

## Tests (run by me)
- New: `TrackingOptInCallSiteScanTests` 5 tests, passed (unit, source scan: item-check and position-lock call sites pass an explicit request flag or literal false; epoch paths never accept; both refusal sites remain; no literal true opt-in in engine files).
- Existing, relied on, not re-run individually: `EngineCallerEnumerationTests` (included in the whole-project run below).
- Whole unit project: see the P3 end-of-package run recorded in `docs/evidence/lw-m2/METRICS.md` (the P1 run was 4859 passed; this phase adds 5).
- PostgreSQL: none written (the plan's S2.0 PostgreSQL tests already exist in `TrackedEngineOptInTests`; not run by me).
- How the new rules would fail without code: the tests scan the engine; adding `ItemAsync(cx, id, true, true, ct)` or dropping an argument makes them fail. NOT VERIFIED by a mutation run.

## NOT VERIFIED
PostgreSQL behaviour of the existing S2.0 tests (not run); regex robustness if the engine is refactored (the tests then need a conscious update, by design).

## Defects fixed
None found.

## Open questions
Assignment text says S2.0 "engine opt-in per item": main implements the opt-in per CALL (request flag), as the plan section 5 states. No change made.
