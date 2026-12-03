# Independent review record (delta check 4)

* **Pull request:** #438 (`docs/phase-3-13-s4d-6-design`, `docs/PHASE-3.13-S4D-6-DESIGN.md`)
* **Head SHA reviewed (full 40 characters):** 61172962a814294abf344eb2cf96b9724f087ad9
* **Reviewer context:** the same separate reviewer agent as reviews 1 to 3 (not the author's context). It worked in its own worktree on branch `review/pr-438-review-1`. Model family: Claude Opus. Prompt (summary): "Short delta check 4 of PR 438 at 61172962 (the M3-1 PLACEMENT rule: lock right after RequireAsync, before FiscalPeriodGate, numbering, approval records and audit; the PostAsync reversal decided at the start; audit-lock concurrency tests; L3-1..L3-4). Verify only those text changes against the traced code: is the claimed order of each named path correct, does the DecideAsync/PostAsync placement hold, and is there no new contradiction." Reviews 1 to 3 stay in the record. Review 1 is the full-diff review.
* **Scope read:** `git diff e6daa9d9 61172962`, which touches only the design file (3.5, 3.5a SCOPE/PLACEMENT/Test, R6). The PR diff against `origin/main` is still only the design file. Code: `JournalService.cs` (`UpdateDraftAsync`, `SubmitAsync`, `WithdrawAsync`, `CancelInWorkAsync`, `DecideAsync`, `PostAsync` start, `ReverseInWorkAsync`, `MutateAsync`); `CommercialDocumentService.ApproveAsync` (lines 561-612); `grep BaseCurrencyLock.` across the backend.
* **Checks run (commands and results):** the greps and reads listed above. `BaseCurrencyLock` is taken only by `JournalService.PostAsync` (shared) and `CompanyConfigurationService` (exclusive, the base-currency change), so the commercial approval never takes it. No build or tests were run (docs-only PR).

## Verification
* **`WithdrawAsync`, `CancelInWorkAsync`, `ReverseInWorkAsync`:** after `RequireAsync` (journal row FOR UPDATE) these do only reads before their first write and their audit append. The insert point right after `RequireAsync` is correct.
* **`UpdateDraftAsync`:** `PrepareHeaderAsync` and `ComputeLinesAsync` run between `RequireAsync` and the update, so the doc's "nothing but RequireAsync before the first write" is slightly inaccurate. The chosen insert point (right after `RequireAsync`) still precedes all of it, so the rule holds.
* **`DecideAsync`:** `RequireAsync`, then `PlanAsync` (read), then `RecordAsync` (decision plus audit). `input.Approve` is evaluated before `MutateAsync`. The placement claim is CORRECT.
* **`PostAsync`:** `BaseCurrencyLock.AcquireSharedAsync`, then `RequireAsync`, then `FiscalPeriodGate`, numbering, updates, audit. `cur.ReversesId` and `cur.Type` come from `RequireAsync`'s header, so deciding the reversal case at the start is feasible. The shared base-currency lock adds no edge to the approval (verified). The placement claim is CORRECT.
* **Deadlock argument:** both the approval and every named journal path take the delivery lines BEFORE their own audit append. Neither waits for the lines while holding the audit stream lock, so no (lines, audit) cycle exists. The M3-1 fix is sound.
* **L3-2 (SCOPE no-op for non-commdoc keys) and L3-3 (R6 and the 3.5 residual now name the lock modes):** fixed and consistent with 3.5a. L3-4 (OQ order) is cosmetic.

## Findings

**Critical / High / Medium:** none.

**Low**
* L4-1 (3.5, approval order text): two statements about the approval order do not match `ApproveAsync`.
  * **Period gate:** the text puts it after step 5. In the code, `FiscalPeriodGate.CheckAsync` runs BEFORE `LockExecutionAsync`.
  * **Audit append:** the text says "the audit append LAST". In the code, `AppendEventAsync` (the Approved audit event) runs after steps 1-5 and the status update, but BEFORE `CreateLinksFromSourcesAsync` and the effects. The approval policy's `DocumentApprovals.RecordAsync` also runs before the status update. So the reconciliation effect runs while the approval already holds the audit stream lock.
  * **Effect on correctness:** none. The line locks (step 4) still precede every audit append in both paths, so no cycle arises.
  * **Fix:** correct the text so the S4d-6d implementer does not rely on "audit last". The precise statement is "the audit append comes after every row lock of steps 1 to 5, as D-304 states; the effects run after it". As a consequence, the reconciliation effect must not wait for any lock a journal path can hold while that path waits for the lines (today: none; the accounts are FOR SHARE on both sides).
* L4-2 (3.5a, `UpdateDraftAsync`): the description of what precedes the insert point is slightly inaccurate (see Verification). The rule itself is right.

* **Blocker or High findings open:** none
* **NOT VERIFIED:** whether `PrepareHeaderAsync`/`ComputeLinesAsync` take row locks (irrelevant to the chosen insert point); the D-363 account-lock pattern (as in earlier reviews).
* **Verdict:** APPROVE. No Critical, High or Medium finding is open across reviews 1-4. L4-1 and L4-2 should be corrected in the text or recorded (Per-task rule: Lows fixed or recorded); neither needs another review round.
