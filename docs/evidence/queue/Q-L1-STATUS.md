# Q-L1 STATUS

- Work item: Q-L1 (acceptance-scenario PostgreSQL tests, T-QA-002/003/006)
- Implementation owner: Claude Local (CLI); responsible agent: Q-L1 implementer agent under the Local lead
- Working branch: local/q-l1-acceptance-pg; starting commit 9251c12a212f1858dffc96963adb0c34e17c9a7a
- Shared-file reservations: only NEW files under tests/integration/Hasm.Database.IntegrationTests/Acceptance/; no product, protected or shared file edited
- Start time UTC: 2026-12-17 (claim pushed at 86ec195c)
- Status: ACTIVE (increment 2: 21.5 extension, D214 isolation unit test under tests/unit/Hasm.Infrastructure.Tests/Acceptance/, further mutation probes for 21.6 retry paths and the G-1 company scope check). Increment 1 delivered at 2a9b5597.

## Duplicate check (referenced, gap-only coverage)
EndpointReadPermissionMatrixTests and CrossModuleIsolationScenarioTests already cover ledger, stock, journal, commercial, attachments cross-company reads; AggregationEndpointTests covers aggregation. New G-1 class covers only the receivables family (open items, ageing, ageing export, allocation routes, commercial list, flow). Master2RecurringLifecyclePgTests has no closed-period/approval fact. CashVoucherPostingTests covers parallel approvals; new classes add abandoned-request, create-key matrix, transfer, allocation concurrency.

## Executed (LOCAL EVIDENCE, `scripts/test-pg/local-pg-test.sh`, strict TRX gate: PASS)
Expected counts fixed in the commands BEFORE the runs (--expect). Skipped 0.

| Class | Expected | Executed | Passed |
|---|---|---|---|
| AcceptanceCrossCompanyReceivablesReadPgTests | 3 | 3 | 3 |
| AcceptanceRecurringPeriodAndApprovalPgTests | 3 | 3 | 3 |
| AcceptanceCashVoucherRetryMatrixPgTests | 5 | 5 | 5 |
| AcceptanceCashTransferRetryMatrixPgTests | 4 | 4 | 4 |
| AcceptanceAllocationRetryMatrixPgTests | 4 | 4 | 4 |

Commands: `flock -o /tmp/hasm-q-heavy.lock scripts/test-pg/local-pg-test.sh --class <C> --expect <C>=<N>` (first class alone: total=3 passed=3; the other four together: total=16 passed=16 after fixing two wrong first guesses of my own tests; failures were test expectations, not product).
The cash gate is opened only through `D214TestComposition.OpenCashPostingAsync` (loopback 5433); no `src/` change. The D214 isolation unit test was NOT RUN.

## Mutation probes (product code temporarily edited, reverted with git checkout, run on AcceptanceRecurringPeriodAndApprovalPgTests=3)
- M1 remove the open-period check in CommercialDocumentService.ApproveAsync: KILLED (the closed-period test failed).
- M2 remove the independent-approver check in the same method: KILLED (the segregation test failed).
- Not probed: M3.. for the G-1, cash and allocation classes (each needs a product edit and a 3 min rebuild); G-1 has positive controls instead (owner principal sees the rows).

## Findings for Cloud (behaviour differs from the wording of the documents; tests pin the real behaviour; nothing fixed in product code)
- F-1 (SRS 21.7 / G-2): a scheduled recurring run into a Final Closed period does NOT fail: draft creation has no period check, the run is Produced and holds a Draft; the refusal appears only when a person approves it (Conflict, code containing "period"). No journal/cost effect exists. Auto-approve, auto-post and SubmitIntoApproval are refused (`recurring_auto_*_not_decided`, `ModeNotSupported`).
- F-2 (21.6): concurrent identical allocation requests: 11 of 12 get Conflict `idempotency_race` (not a replay); concurrent approvals: losers get `allocation_exceeds_open_amount`/`allocation_already_answered`; only a later sequential retry returns the replay. Data is correct (one row, one active amount); the codes for the losers are arguably misleading.
- F-3 (21.6): a cash voucher has no Approved status; approval is an approval row and the voucher stays Submitted (status 2). A repeated submit with a stale revision answers 412 `revision_conflict` before `cash_voucher_not_draft`.
- F-4 (G-1): the receivables statement route needs a registered source (production: 501), so the statement is NOT part of the cross-company probe.

## NOT DONE / NOT RUN
- Unit tests under tests/unit/.../Acceptance (existing unit tests already cover eligibility); 21.5 extension; G-3..G-8 per A1 (not attempted by design); mutation probes beyond M1-M2; D214 isolation unit test; aggregation/ledger/stock cross-company (already covered elsewhere).
- Hosted CI and Cloud validation: not run (Cloud).
