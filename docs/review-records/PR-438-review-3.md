# Independent review record (delta review 3)

* **Pull request:** #438 (`docs/phase-3-13-s4d-6-design`, `docs/PHASE-3.13-S4D-6-DESIGN.md`)
* **Head SHA reviewed (full 40 characters):** e6daa9d937a2705d6efbf36fada65e44b55deb95
* **Reviewer context:** the same separate reviewer agent as reviews 1 and 2 (not the author's context), in its own worktree on branch `review/pr-438-review-1`. Model family: Claude Opus. Prompt (summary): "Delta review 3 of PR 438 at e6daa9d9 (the H2-1 lock fix: document FOR SHARE, then delivery lines FOR NO KEY UPDATE in id order; the H2-2 fix: ReverseInWorkAsync, the PostAsync reversal branch, and a DB guard refusing while a non-cancelled reversal exists; M2-1 named paths; L2-1..5; new R3d). Verify on the exact head: that the lock really conflicts with the approval link step (actual lock modes in code and migrations 0045/0052, both orders), that there is no deadlock with the 0030/0045 order, that H2-2 closes both orders, and that there are no new contradictions." Reviews 1 and 2 stay in the record. Review 1 is the full-diff review.
* **Scope read:**
  * `git diff c3616c04 e6daa9d9`: one file, the design doc. The PR diff against `origin/main` is still only the design file.
  * Code:
    * `CommercialDocumentService.Execution.cs`: `LockExecutionAsync` and the approval lock order, steps 1 to 5.
    * `DocumentLinkService.InWork.cs`: `LockLinesAsync` and `LockDocumentsSharedAsync`.
    * The ordering of `CreateLinksFromSourcesAsync`.
    * The 0045 link guard and the 0052 `f_159cf61a` lock statements.
    * In `JournalService`: `RequireAsync`/`LoadHeaderAsync` (FOR UPDATE on the journal row), the reversal branch of `PostAsync`, `ReverseInWorkAsync`, and `MutateAsync`.
    * `AuditTrail.cs`: the concurrency rule.
    * `NumberingService`.
* **Checks run (commands and results):** greps for every FOR SHARE, FOR UPDATE and FOR NO KEY UPDATE in `Commercial/`, and for `pg_advisory_xact_lock`. Line reads as listed above. No build or tests (docs-only PR).

## Verification of the review 2 fixes
* **H2-1 (lock conflict): CLOSED.**
  * The approval locks every line involved (the approving document's lines and ALL source lines) FOR NO KEY UPDATE, in one id-ordered statement. This is step 4 of `LockExecutionAsync`, through `LockLinesAsync`. It happens before the links and before the accounting effect, and the lock is held to commit. The 0045 and 0052 link triggers take the same lines again, re-entrantly.
  * The journal path now locks the delivery's lines FOR NO KEY UPDATE in id order. FOR NO KEY UPDATE conflicts with FOR NO KEY UPDATE. The journal path locks ALL lines of the delivery, a superset of the source lines the approval locks, so the two paths always meet on every reconciled line.
  * Both orders hold:
    * Journal path first: the approval waits at step 4. After the wait, its later statements read under READ COMMITTED and see either status 5 or the non-Cancelled reversal draft, and refuse.
    * Approval first: the journal path waits, then sees the committed kind-2 rows and refuses.
* **Deadlock:** none with the 0030/0045 order.
  * The approval never locks the delivery's journal row or the reversal entry (it only reads them).
  * Both paths lock lines in id order, within a single statement.
  * The document FOR SHARE taken by the journal path does not conflict with the approval's FOR SHARE on source documents. The approval's FOR UPDATE is on the INVOICE row, which the journal path never touches.
  * Period rows and accounts are FOR SHARE on both sides.
  * This holds subject to M3-1 below.
* **H2-2 (both orders): CLOSED.**
  * Reversal drafted, then invoice approved: refused by the service and by the DB line guard (`Reverses` check).
  * Invoice approved, then reversal drafted: refused in `ReverseInWorkAsync`. Because the check is inside the InWork method, it also covers the stock callers.
  * Approved invoice, then a reversal posted: refused by the reversal branch of `PostAsync` (defence in depth; that state is unreachable once the two checks above apply).
  * Concurrent cases: covered by H2-1.
  * The I2/I3-over-time test row lists every order.
* **M2-1:** the six paths are named. The pinned test asserts each path by name in PostgreSQL, and adds a reflection count on top. The text says outright that direct SQL is detected but not prevented. Option (b) gets its own ledger row if it is ever built.
* **L2-1 to L2-5:** fixed. These cover the distinct code `accounting_unbilled_inconsistent`, the THREE ledger rows aligned in 3.4 (heading and item 5), the 6c row and OQ-5, the guard refusing a negative or zero amount or quantity, the OQ-3 and OQ-8 consequences added to the owner package, and the 6a report comparing both release methods.

## Findings

**Critical / High:** none.

**Medium**
* **M3-1 (3.5a placement versus the audit lock):**
  * `AuditTrail` requires the transaction-scoped audit advisory lock to be taken LAST in every transaction (AuditTrail.cs, "Concurrency").
  * The approval holds the delivery lines and appends its audit at the end.
  * If a journal path appends audit, or reaches anything that does, before it takes the delivery line locks, it holds the audit stream lock while waiting for the lines, and the approval waits for the audit lock: a deadlock.
  * The most natural place to put the new check in `PostAsync` is its reversal branch. That branch runs after the period gate and the numbering issue, and only just before `RecordAsync`.
  * Required fix to the design text: in every named path, take the document FOR SHARE and then the lines lock IMMEDIATELY after the journal row lock (`RequireAsync`). That is before `FiscalPeriodGate`, before numbering, and before any audit append. In `PostAsync`, decide on the reversal case (`cur.Type == Reversal`, `ReversesId`) up front, not inside the branch.
  * Add a concurrency test that exercises the audit lock: approval against `PostAsync` of a reversal, in both orders.

**Low**
* **L3-1:** 3.5's approval sequence still reads as if the link step takes the line locks first. The actual order is the branch advisory lock, the approving document FOR UPDATE, source documents FOR SHARE, ALL lines FOR NO KEY UPDATE in one id-ordered statement (`LockExecutionAsync`), and only then the links and effects. The H2-1 argument relies on that pre-lock, so cite it.
* **L3-2:** say that the 3.5a lock and check run only for a journal under a `commdoc:*:accounting:revenue` key. That way the stock callers of `CancelInWorkAsync` and `ReverseInWorkAsync`, which hold stock locks, never take commercial line locks.
* **L3-3:** the 3.5 residual and R6 say a writer "must lock the document row first". Next to 3.5a, which says a document lock alone is not sufficient, this should name the mode: a writer creating a journal under a key needs a lock that conflicts with the cancel guard's UPDATE, and FOR SHARE suffices for that. Otherwise the two passages read as inconsistent.
* **L3-4:** OQ-8 is still listed before OQ-7 (cosmetic).

* **Blocker or High findings open:** none
* **NOT VERIFIED:** whether `CancelInWorkAsync`, `WithdrawAsync`, `DecideAsync` or `UpdateDraftAsync` append audit or take other locks before the point where the check would go (only `PostAsync` and `ReverseInWorkAsync` were traced); the D-363 account-lock pattern (as in earlier reviews).
* **Verdict:** approve once M3-1 is fixed (a design-text fix; the Per-task rule requires Mediums to be fixed before merge). No Critical or High is open. A short delta confirmation of the M3-1 text is enough; no new full review is needed.
