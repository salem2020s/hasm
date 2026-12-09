# Phase 3.13 slice S4d3-5k: prerequisite check against `main` (A-4, first part)

Status: VERIFICATION NOTE (read-only, documentation only, 2026-12-09). It re-checks conditions 1 to 6 of section 4 of `docs/PHASE-3.13-S4D3-5-IMPLEMENTATION-PLAN.md` ("Exact conditions to lift the COGS refusals") against `origin/main` at `15fd0a16826d0a3414a464dc305b9b07199bf635`. Backlog row A-4 of `docs/ROADMAP-BACKLOG-2026-12-08.md`; D-471 P1-4; `docs/OWNER-DECISION-REPORT-3.13-2026-12-08.md` OR-11.

What this note is not: it builds no 5k branch, proposes no migration file and no body for the protected guard `f_8b49ace7`, and decides no accounting rule. No test was run (reading only); "holds" means "the code, migration or record named exists on `main` and says so", not "re-executed". Conditions 7 and 8 of the plan are outside this task and are not judged here.

Sources: the plan section 4 (line 84), the code under `src/backend/Hasm.Infrastructure/`, the migrations `0049` to `0053` under `CompanyDatabase/Migrations/`, `docs/DECISIONS.md` (D-348, D-383), `docs/INTEGRATION-STATUS.md`, `docs/review-records/`.

## Summary

| # | Condition (short) | Result |
|---|---|---|
| 1 | slices a to j merged, reviewed, green | HOLDS for a, b, c, d (service and API), e (with f), g, h, j; slice i is NOT built (see 3); the d UI field and "green" are NOT VERIFIED |
| 2 | S4d3-3 judgments and S4d3-4 derivation merged | HOLDS in code, with two points NOT VERIFIED (shape-2 wiring, "every approved version") |
| 3 | shape 2 (slice i) merged OR shape-2 stays refused | HOLDS only by the second branch, and that branch rests on a facts provider that exists only in tests (NOT VERIFIED for production) |
| 4 | S4d-6 pairing and its migration merged | HOLDS |
| 5 | a KC-balance check on final lines, `accounting_effect_inconsistent`, blocks the close | DOES NOT HOLD as written (the function is unwired, the derived code differs); partial cover exists |
| 6 | independent database-safety review of migration 4 and the posting path, plus the D-348 gates | DOES NOT HOLD yet |

Consequence: 5k cannot be presented for merge today on conditions 5 and 6. Neither blocks BUILDING the branch; both are inputs to it (see "What the 5k branch must still deliver").

## Condition 1: slices a to j merged, reviewed, green

Plan slice list: `docs/PHASE-3.13-S4D3-5-IMPLEMENTATION-PLAN.md` lines 28-40 (slice f was folded into e, line 36). The owner report (line 101) names the merged PRs 417, 421, 426, 430, 454, 456, 497, 514, 587, 592; this note did not map each PR to a slice number, it checked the artefacts.

| Slice | Evidence on `main` | Result |
|---|---|---|
| a | `CommercialAccounting/IssueClearingSelector.cs` (selector, judges); `CommercialClearingOptions.cs:5-7` default false; production pin tests `tests/integration/Hasm.Database.IntegrationTests/IssueLineRecordTests.cs:437`, `InventoryAccountingClearingTests.cs:76`, `Hasm.Api.Tests/InventoryAccountingClearingCompositionTests.cs:14` | holds |
| b | `Inventory/StockPosting.cs:46-48` `IssueCounterOverride` | holds |
| c | `CompanyDatabase/Migrations/0050_company_commercial_issue_counter.sql` | holds |
| d | service refuses KC while the flag is false: `Inventory/InventoryAccounting.cs:279-285` (`cogs_clearing_not_supported`); API `Api/Company/InventoryAccountingEndpoints.cs`; the shared UI field (hidden or read-only) was NOT located | service and API hold; UI field NOT VERIFIED |
| e (and f) | `0051_company_issue_line_record.sql`; `IssueLineRecordWriter.cs`, `IssueLineRecordReader.cs`; tests `IssueLineRecordTests.cs`, `IssueLineRecordSchemaTests.cs`, `IssueLineRecordRuntimeRoleTests.cs` | holds |
| g | `0052_company_accounting_event_record.sql`; `Commercial/DocumentLinkService.cs:150` (late-link refusal `invoice_link_after_accounting`); tests `AccountingEventRecordTests.cs`, `AccountingEventRecordLateLinkTests.cs`, `CogsRecordServiceGuardTests.cs` | holds |
| h | `CommercialAccounting/CommercialCogsReclassEffect.cs` (shape 1, line 82 onward); `Commercial/CommercialDocumentService.cs:679` `HasEffectsAsync` | holds |
| i | no shape-2 reclass effect exists: `CommercialCogsReclassEffect.cs` is "shape 1" only; `docs/INTEGRATION-STATUS.md` line 510(d) says "slice 5i stays design-only" | NOT BUILT |
| j | `CommercialAccounting/CogsReclassProtection.cs`, `CogsReclassRecreateService.cs`; tests `CogsReclassPostGuardTests.cs`, `CogsReclassPostGuardConcurrencyTests.cs`, `CogsReclassRecreateTests.cs`, `CogsReclassRecreateApiTests.cs` | holds |

Review records exist under `docs/review-records/` for PR 417, 421, 426, 430, 454, 456, 497, 514, 587 and 592 (and `BRANCH-5h-effect-review.md`, `BRANCH-5j-post-guard-review.md`). Hosted CI per merged PR was not re-queried: "green" is NOT VERIFIED here; the merge itself implies the gates held at that time (`CLAUDE.md`).

Result: the literal wording "slices a to j" does not hold because i is not built. The owner report (OR-11, line 391) reads the plan as allowing 5k without 5i provided shape-2 types stay refused (condition 3); that reading is used below. Question 1 asks the owner to confirm it.

## Condition 2: S4d3-3 judgments and S4d3-4 derivation merged

* S4d3-3: `CommercialAccounting/CogsClearingEffectJudge.cs` exists (review `PR-456-review.md`) and is called at effect time by `CommercialCogsReclassEffect.cs:118` (`JudgeEffectTime`). `cogs_revenue_timing_unproven` is defined once in `CommercialEffectJudge.cs:15` and used at `CommercialEffectJudge.cs:102` and `IssueClearingSelector.cs:57-63` (an unresolved shape or a shape 2 without a differing C and KC is refused). Result: holds.
* S4d3-4: `CommercialAccountingPending.cs:59,90,100-115` derives `accounting_cogs_inconsistent` and the second (cogs) event from the recorded per-issued-line rows (D-383, review `PR-454-review.md`); test `CommercialCogsPendingTests.cs`. Result: holds.
* NOT VERIFIED: (a) the plan puts the "shape-2 `cogs_invoice_exceeds_unrecognised` guard wiring" in S4d3-3; the judge has the branch (`CogsClearingEffectJudge.cs:119`) but no caller in a shape-2 effect exists because slice i is not built. (b) "for every approved version at effect time": which carrier cells still produce `cogs_revenue_timing_unproven` after S4d-6b was not enumerated (`CommercialEventCarrier.cs:89` is one such cell); a cell-by-cell table would settle it (task for the 5k branch).

## Condition 3: shape 2 merged OR shape-2 types stay refused

Branch 1 (slice i merged) does not hold. Branch 2 (shape-2 types stay refused) holds in the library: `IssueClearingSelector.cs:57-63` refuses shape 2 when C does not differ or KC is unset and refuses an unresolved shape that carries a COGS account. Residual gap, NOT VERIFIED: the shape is supplied by `IIssueClearingFactsProvider` (`IssueLineRecordWriter.cs:11-16`), consumed at `Commercial/CommercialDirectOutboundEffect.cs:142-148`, and the only implementation found is the test double `FixedClearingFacts` (`IssueLineRecordTests.cs:24`). No production provider exists, and none may report shape 2 as a supported shape until slice i is built. `CommercialClearingOptions.ClearingEnabled` is false in production (`CommercialClearingOptions.cs:7`; the directory scan test is named in the file comment), so today nothing runs; the property must hold again after 5k and at S4d-8 (question 2).

Note for 5k: lifting the equality refusal in the database guard does NOT lift the service refusal of the same code (`CommercialAccountingService.cs:149`, `CommercialEffectJudge.cs:72,100`); the plan keeps both behind the flag.

## Condition 4: S4d-6 pairing and its migration merged

Holds (the plan applies the condition "when shape 2 is lifted", which is not the case now; it holds regardless). Migration `0053_company_revenue_recognition_record.sql`; `CommercialReconciliationPlanner.cs`, `CommercialReconciliationJudge.cs`, `CommercialReconciliationEffect.cs`; the carrier resolves the symmetric separate pair (`CommercialAccountingPending.cs:72-74`); tests `CommercialReconciliationTests.cs`, `CommercialReconciliationEffectTests.cs`, `RevenueRecognitionRecordTests.cs`. The reconciliation is off by default (`reconcileSeparateInvoices` false, `CommercialRevenueAccountingEffect.cs:26-35`).

## Condition 5: KC balance check on final lines blocks the close

Does not hold as written.

* The balance judge `IssueClearingJudges.JudgeFinalLineBalance` (`IssueClearingSelector.cs:104-108`, code `accounting_effect_inconsistent`) is called ONLY from a unit test (`IssueClearingSelectorTests.cs:140`); no production caller exists.
* The derived close-blocking finding is a different check and a different code: `accounting_cogs_inconsistent` (`CommercialAccountingPending.cs:59`, D-383; the file comment explains it is deliberately distinct from `accounting_effect_inconsistent`). It compares a Posted issue journal with the recorded holder and cost, and a Posted reclass with a non-Posted issue journal (`CommercialAccountingPending.cs:107-115`). It does not compute a remaining KC balance.
* Partial cover that does exist: (i) a document with a reclass-required line and no Posted reclass stays Pending (stage key `ck`, `CommercialAccountingPending.cs:100-103`), which blocks the close; (ii) the posting guard refuses to post a reclass whose amounts differ from the recorded rows or whose issue journal is not Posted (`CogsReclassProtection.cs:63,73`), with `accounting_effect_inconsistent` at POST time (so that code is raised at posting, not by a close-time balance check; this bears on question 3); (iii) the shape-1 effect reclassifies the whole executed quantity in one event, so a remainder cannot arise at approval in shape 1 (stated by the effect's own comment, `CommercialCogsReclassEffect.cs:83-85`).
* Whether (i) to (iii) satisfy "the 0049 refusal is no longer the only guard against a stranded K" is a judgement for the independent reviewer and the owner, not settled by this note (question 3). A remainder on a final line is a shape-2 concern (partial invoices), so it cannot be exercised before slice i.

## Condition 6: independent database-safety review and the D-348 gates

Does not hold yet.

* Review of migration 4 and of the 5k change: no such migration or review exists (the last company migration file on `main` is `0063_company_stocktake_tracking_count.sql`; `f_8b49ace7` is created only in `0049_company_commercial_accounting.sql:260-283` (its name also appears as the constant `FnGuard`, `CompanySchema.CommercialAccounting.cs:117`) and is not replaced by any later migration; the allowlist `MigrationSafety/ApprovedFunctionReplacements.cs` has no entry naming `f_8b49ace7` (text search)). This is expected: the review is a deliverable of the 5k branch.
* Review of "the whole posting path": per-slice reviews exist (see condition 1, plus `BRANCH-5h-effect-review.md`, `BRANCH-5j-post-guard-review.md`), but no single review of the whole path for 5k is recorded. NOT VERIFIED.
* D-348 gate (i), the Pending-document recovery path: designed (`docs/PHASE-3.13-S4D-8-RECOVERY-DESIGN.md`, status PROPOSAL, merged by PR 588), NOT implemented. The review record `PR-588-review-2.md` ends "request changes" (M2-1); the fix commit `b86b8df9` is on `main`, but no later recorded confirmation was found. Result: does not hold (designed, review closure NOT VERIFIED, not built).
* D-348 gate (ii): still open (unchanged). D-348 3(h), the issue-counter re-read race: APPROVAL path satisfied by serialization (D-523, `PHASE-3.13-D348-3H-RACE-NOTE.md`, pinned by a two-session test; no code change); RECOVERY re-run path still open (S4d-8 design 5.2 item 6). Result: the approval-path part holds under D-523; the recovery part does not hold; whether the owner accepts this for condition 6 is unchanged below.
* Condition 7 of the plan allows the interim state (database guard lifted, service flag closed, nothing postable) to be stated in the owner request instead; that is a 5k-presentation matter.

## What the 5k branch must still deliver (inputs, not decisions)

1. Build the branch and catalog test; the slice scope and body belong to plan line 79 and are not restated or proposed here.
2. A production-composition test that the facts provider cannot yield shape 2 and `ClearingEnabled` stays false (condition 3).
3. Either wire `JudgeFinalLineBalance` into a close-blocking check or record why (i) to (iii) of condition 5 suffice.
4. A recorded database-safety review of the whole posting path (condition 6).
5. A cell-by-cell table of carrier outcomes (condition 2b).
6. The company migration number is allocated at merge in `docs/INTEGRATION-STATUS.md`; this note allocates none.

## Questions for the owner (each with its fail-closed default)

1. Condition 1 versus 3: may 5k proceed without slice 5i, with shape-2 types staying refused (the reading of OR-11, report line 391)? Default until answered: yes for BUILDING the branch (not for merging it; merge still needs conditions 5 and 6 and the owner's authorization), as the plan's own condition 3 states; if the owner disagrees, 5k waits for 5i, which is itself waiting on the P1-1R confirmation (OR-1).
2. Condition 3: should the (future) production facts provider be required to return an unresolved shape for every separate-mode document until slice i exists? Default: yes (fail closed; unresolved with a differing C is refused).
3. Condition 5: is the existing combination (a document with a reclass-required line and no Posted reclass stays Pending and blocks the close; the posting guard; whole-quantity reclass in shape 1) sufficient for "no longer the only guard against a stranded K", or must the KC remainder check be built before 5k merges? Default: not sufficient until the independent reviewer says so in the record; 5k is not merged.
4. Condition 6: which gates the owner treats as required before 5k merge versus allowed in the stated interim state (D-348 recovery path and the 3(h) race, both unbuilt)? Default: both required, unless the owner accepts the interim state (guard lifted, flag closed, nothing postable) explicitly at presentation. This is not an accounting rule question; it is the protected-guard authorization of OQ-A and stays with the owner.

No other accounting rule was needed or invented.
