# F-141 - Attachment retention policies, legal holds and attachment removal have no concurrency tests

- **Finding ID:** F-141
- **Severity:** Medium
- **Classification:** Improvement opportunity
- **Area:** 2 - missing concurrency coverage (optimistic concurrency / If-Match)
- **Source commit:** 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0
- **Affected components:** `src/backend/Hasm.Infrastructure/Attachments/AttachmentRetentionService.cs:164-200` (ApprovePolicy), `:202` (RevokePolicy), `:229` (PlaceHold), `:279` (ReleaseHold); `src/backend/Hasm.Infrastructure/Attachments/AttachmentService.cs:460-486` (RemoveAsync); tests `tests/integration/Hasm.Database.IntegrationTests/Attachment{Tests,RetentionTests,RetentionApiTests,ApiTests}.cs`

## Evidence
- Every mutator takes `expectedRevision` and aborts with `revision_conflict`, e.g. `AttachmentRetentionService.cs:174`: `if (cur.Revision != expectedRevision) throw new Abort(ConfigStatus.PreconditionFailed, "revision_conflict", null, cur.Revision);` and `AttachmentService.cs:470` (same for RemoveAsync).
- `ApprovePolicyAsync` is a read-modify-write across rows: it loads ALL policies (`LoadPolicies(..., forUpdate: true)` = `ORDER BY version FOR UPDATE`, L39-42), supersedes the currently approved one (UPDATE status = 4) and approves the draft. Correctness for two approvers racing on two different drafts therefore depends on that row-lock serialization alone.
- Test search: `grep -cE "Task\.WhenAll|Parallel|Task\.Run"` over AttachmentTests, AttachmentApiTests, AttachmentRetentionTests, AttachmentRetentionApiTests = 0 in all four. Revision-conflict assertions exist once per file (sequential stale revision only). The only attachment concurrency test is `AttachmentQuotaScanTests.Concurrent_uploads_can_never_overshoot_the_quota` (L156).
- By contrast the repository pins the same pattern for Account, Branch, Warehouse, Party, PriceList, Tax (`ConcurrencyInvariantTests.cs`), fiscal periods (`FiscalTests.cs:534-613`), approvals (`ApprovalTests.cs:144,214`).

## Impact
A regression in the lock (e.g. dropping `FOR UPDATE`, or a refactor to a different load) could leave two Approved retention policies, a double hold release, or a lost removal reason without any test failing. Retention/legal hold is a compliance control (hold must prevail), so silent lost updates are higher-impact than for ordinary master data. No defect was found in the current code.

## Recommended action
Add the tests below to the existing classes using the `Task.WhenAll` + `OneWinner` pattern of `CashVoucherTests.cs:490-520`.

## Owner approval required
No (tests only).

## Confidence
High (code and test search read); impact medium.

## Proposed verification tests
1. `Two_approvers_racing_on_two_drafts_leave_exactly_one_approved_policy_and_one_superseded_with_contiguous_audit` (assert `count(status = approved) = 1` and audit has two PolicyApproved events in serial order).
2. `Parallel_approvals_of_one_draft_at_one_revision_approve_once_and_the_rest_get_412_or_not_a_draft`.
3. `Parallel_ReleaseHold_of_one_revision_releases_once`; `PlaceHold_and_ReleaseHold_race_never_leaves_a_hold_released_without_a_release_audit`.
4. `Parallel_RemoveAsync_of_one_revision_removes_once_and_keeps_the_first_reason` and `A_stale_revision_RemoveAsync_after_a_concurrent_remove_returns_already_removed_or_revision_conflict_never_overwrites_the_reason`.
5. HTTP level: two parallel `DELETE` with the same `If-Match` -> exactly one 200 and one 412/409.

## Duplicate check
Searched the five owner/handover docs for "attachment" + "concurr"/"race"; nothing recorded. Checked the other findings folder (only AUDIT-SUMMARY.md present at the time).
