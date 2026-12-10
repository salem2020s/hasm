# Phase 3.8D slice E2c: the service answers and the reader refusals

Status: implemented on branch `feature/3.8d-e2c` (Draft PR). Source: `docs/PHASE-3.8D-EXECUTOR-PLAN.md` section 4 (existing-path changes 4 to 6, slice E2c, note L-2). NO migration, NO owner decision (none of REVALUATION-CONTRACT, 3.8D-Q1..Q5 is touched), nothing activated; company migration 0036 stays the database backstop and is not relaxed.

## What changes
| # | Existing code | Change | Guard that keeps it inert |
|---|---|---|---|
| 4 | `StockPostingService.PostCoreAsync` | `PlanGuardReader.RequireDocumentPostableAsync`: a document bound to a proposed or approved plan answers `document_bound_to_plan` (Conflict) before any write, unless the call carries the `EpochWriteScope` of THAT plan's execution written in THIS transaction (the 0036 trigger condition; note L-2) | one indexed read of the plan table by document; the table is empty until a plan exists |
| 5 | `StockPostingService.ReverseAsync` (the reversal service; the engine `InventoryCostingService.ReverseAsync` is deliberately NOT changed, so the existing database-level N27 test stays unchanged) | `PlanGuardReader.RequireReversibleAsync`: an operation that is an epoch member or has entries taken back by an epoch storno answers `operation_rewritten_by_epoch` before locks and writes | one read each of `EpochMember` and the lineage table; both empty until an epoch exists |
| 6 | `CostHistorySnapshot`, `CostFlowSnapshot`, `ClassificationEvidence` readers | an `EXISTS(epoch member)` column added to the entry (posting) query already issued; a history that contains an epoch member is refused `plan_on_epoch_position` | no extra command (the CostFlow command budget is unchanged); the table is empty until an epoch exists |

N15 (the planner refusal) already exists in `CompensationPlanStorage` (`plan_on_epoch_position`, tested); this slice adds no planner code.

## Tests (`PlanExecutionServiceAnswersTests`, 5, isolated 5433 cluster only)
N13 service answer as a RESULT (the database backstop would raise P0001) and release on cancel; scoped event posting accepted only for the plan's own execution (no scope, unknown execution, another plan's execution, a scope of an ended transaction all refused, nothing written); N14/N27 reversal service answers (original of a storno, the event member, untouched operation not caught); reader refusals with the stable code; inertness with empty tables. Mutation proofs: removing each of the guards fails the named tests (4 of the first 5 fail; the inertness test correctly stays green; the class now has 6 tests, the sixth being the transaction-binding case of review finding L1).

## Placeholder drills
Drills below company migration 0036 create EMPTY placeholder tables; the ordinary path now reads three of them, so `TrackingGateTestSupport.PlaceholderColumns` (test support, no assertion edited) gives them the columns read (plan id/document/status, member operation, lineage original entry). Production never runs without these tables (the runtime-access check requires them).

## Registry
`.github/workflows/backend.yml` per-class registry: `"PlanExecutionServiceAnswersTests": 6`. `tools/verify/pg-shard-weights.json` (protected) is NOT edited; weights only balance shards.

## Cost of the new reads (review L2)
Every ordinary posting now performs ONE extra indexed read (the plan table by document and status); every stock-posting reversal performs ONE extra statement (two EXISTS probes of the epoch member and lineage tables). Readers add no command. The tables are empty until a plan or an epoch exists.

## Review fixes (PR 717)
H1 the registry step title is set to the script sum of the per-class registry; M1 `error.document_bound_to_plan` and `error.operation_rewritten_by_epoch` have AR and EN texts (errorCodes vitest green); L1 test `A_scope_of_an_execution_written_in_an_earlier_transaction...` fails when the `created_xact = pg_current_xact_id()` condition is removed.
