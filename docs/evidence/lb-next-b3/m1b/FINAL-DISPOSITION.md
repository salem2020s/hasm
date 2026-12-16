# FINAL (Part A, MASTER-01 acceptance) - disposition of every review finding - LOCAL EVIDENCE

Code head at the S1 checkpoint: 2e33b9218612377891b06f111bf5ff29941b1d67 (documents of this file follow in the next commit).
Full unit project, command `dotnet test tests/unit/Hasm.Infrastructure.Tests --no-restore` (after a rebuild): Total 7821, Passed 7821, Failed 0, Skipped 0 (includes the former N-6 guard tests: they pass with the new files). The first full run used a stale binary containing the A9 eviction mutant (3 expected failures) and was discarded; the run above is after the rebuild.
PostgreSQL (real, strict class-exact, 0 skipped): MasterRecurringTemplateSqlTests 11/11, MasterRecurringLifecyclePgTests 7/7, MasterRecurringPersistenceInvariantTests 4/4.

## Acceptance table 1: MASTER-01 (Part A) - items A1-A9
| item | state | evidence |
|---|---|---|
| A1 SqlRecurringTemplateStore (F1) | DONE | m1b/A1.md |
| A2 L1 relabel + pin | DONE (mutation proof NOT RUN: out-of-scope file, N-12) | m1b/A2-A6.md |
| A3 L2 | DONE (mutation proof NOT RUN, N-12) | m1b/A2-A6.md |
| A4 L3 | DONE, mutation proof done | m1b/A2-A6.md |
| A5 L4 | DONE in source (comment); text in existing records: corrected in m1b/TEXT-CORRECTIONS.md (N-11) | m1b/A2-A6.md |
| A6 O1 | DONE (verify and extend, mutation proof done, W1 verified) | m1b/A2-A6.md |
| A7 M-REC-05 / M-REC-07 PG / M-QA-01 | DONE | m1b/A7.md |
| A8 F6 | DONE, F6 CLOSED | m1b/A8-A9.md |
| A9 F11 | DONE as INTERIM flood guard (D-673) | m1b/A8-A9.md |
| wiring request | DONE | m1b/REQUEST-cloud-wiring.md |

MASTER-01 formal completion is subject to the two evidence-hygiene rows N-11 (existing records not editable) and N-12 (optional mutation path); all code, tests and PostgreSQL acceptance of A1-A9 are delivered.

## Review finding dispositions (local-delivery review F1-F13)
| finding | disposition |
|---|---|
| F1 claimed-cycle race / SQL store | FIXED by A1 (facts 2, 4, 4a; mutation: Edit lock as FOR SHARE fails 6/11) |
| F2 sales PG seal test | Cloud request, N-8 (n6/REQUEST-sales-pg-seal-test.md); unchanged |
| F3 M6 | FIXED (historic row); M10 Cloud/N-8; M21 equivalent mutant; M22 FIXED |
| F4 | FIXED (scoped fulfilment; tracking reader exists in the base: N-8 adapter work by Cloud, verified in code) |
| F5 | FIXED (historic) |
| F6 | FIXED by A8 (test The_import_creates_the_design_disabled_in_ONE_store_call_and_never_calls_disable) |
| F7 | FIXED (inert boundaries; Cloud adapters delivered in the base N-8) |
| F8 | FIXED (historic); stale text corrected: a supplier-scoped caller gets NO company verdict (A5) |
| F9 | FIXED (historic) |
| F10 | FIXED pagination; expiry audit CLOSED by owner D-672 (derived state, no event) |
| F11 | INTERIM (A9): process-local bounded flood guard only, lost on restart, no durable claim, no durable delivery; durable direction = derived Inbox projection (D-673, Cloud/Codex N-10a) |
| F12 | FIXED (historic) |
| F13 | NOT A DEFECT (limitation documented) |

## Phase A delta review (R-N1..R-N5)
R-N1 FIXED (EstablishedTaxFacts; hardened further by L3). R-N2 FIXED. R-N3 FIXED. R-N4 FIXED (text corrected by L4). R-N5 FIXED/RECORDED (historic).

## Phase B delta review (L1-L4, O1)
| finding | disposition |
|---|---|
| L1 | FIXED: relabelled NON-EQUIVALENT fail-closed and pinned by Duplicate_foreign_item_facts_are_filtered_before_the_ambiguity_guard_and_do_not_refuse_the_real_line (mutation proof: N-12) |
| L2 | FIXED: Two_requested_items_sharing_a_lot_code_with_one_fact_each_are_accepted (mutation proof: N-12) |
| L3 | FIXED: EstablishedTaxFacts constructor refuses an unknown-tax inner reader; test Wrapping_an_unknown_tax_reader_in_EstablishedTaxFacts_is_refused; mutant caught |
| L4 | FIXED in source (GRNI summary); record texts in m1b/TEXT-CORRECTIONS.md (N-11) |
| O1 | FIXED/VERIFIED: nullable port, consumer refuses sales_return_cost_not_provable, adapter null verified; Null_cumulative_returns_refuse_every_shape_before_the_plan_even_with_a_sealed_snapshot; mutant caught |

## Acceptance table 2: MASTER-02 (reduced) - NOT STARTED, waiting for the owner go after S1
M2-RES-01 DEFERRED-UNTIL-S1-GO, M2-RES-03 DEFERRED-UNTIL-S1-GO, M2-FXS-03 DEFERRED-UNTIL-S1-GO. Deferred for budget (out of this admission): REC-01/02/05/06, RPT-05/06, RES-05/06, FXS-05, PUR-01/03/04/06/07/08, SAL-01/02/07/08, QA-01..QA-08 except A7. ALREADY-DELIVERED: RPT-01/02/03, RPT-04 (by A8), RES-02/04, FXS-02/04, PUR-02, SAL-03/04/06. BLOCKED: REC-04, FXS-01/06, PUR-05, SAL-05 remainder. CLOUD-OWNED: REC-03. MASTER-02 is NOT complete.
