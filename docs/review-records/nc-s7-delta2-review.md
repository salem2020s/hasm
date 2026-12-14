# Independent review record

* **Pull request:** #812
* **Head SHA reviewed (full 40 characters):** 43bdde717ee317617954ff676fb4e3a51be30044
* **Reviewer context:** separate Claude Code subagent (Sonnet 5.5 family), not the author's context; prompt: delta review of 43bdde71 (alert ordering fix) on top of the earlier approved review (392c23c1), plus whole-diff check against origin/main for protected or migration changes.
* **Scope read:** full `git diff origin/main...43bdde71` (8 files: backend.yml registry header and one class line, notification-center.md, InboxEndpoints.cs, ChequeDueAlertSource.cs, InboxModel.cs, InboxService.cs, NotificationCenterChequeTests.cs, NotificationCenterUnitTests.cs); InboxService.cs (FanOutAsync, AlertsAsync, DigestOf, Summarize); ChequeReadService.DueSoonAsync.
* **Checks run (commands and results):** `dotnet test tests/unit/Hasm.Infrastructure.Tests --filter "FullyQualifiedName~NotificationCenter|FullyQualifiedName~Inbox"`: 24 passed, 0 failed. Registry block sum recomputed with awk over the registry entries after the header: 3403, equal to the header (raised from 3402 by the one new class NotificationCenterChequeTests: 1). Name-only diff grepped for migrations, tools/verify, CODEOWNERS, required-checks, verification.yml, CLAUDE.md: none.
* **Findings:** (1) Low, InboxService.cs AlertsAsync / tests: no unit test pins the tie order (same source, several alerts) or the stability of OrderBy; only the hosted PG test covers cheque order. Recommend a pure unit test of the ordering (extract the comparator or feed a fake IInboxAlertSource returning cheque keys in non-key order plus low-stock keys unsorted, assert cheque order kept and low-stock sorted by key). Follow-up, not blocking. (2) Informational: correctness confirmed. Enumerable.OrderBy is a stable sort; for Source == cheque_due the secondary key is the constant empty string, so the order from ChequeReadService.DueSoonAsync (due date, number, id per its own query) is preserved; FanOutAsync concatenates one source's items via SelectMany in that source's order and exactly one cheque source is registered. Other sources still sort by Source then Key; low-stock order unchanged. DigestOf re-sorts independently with its own Order, so unread digest and counts are unaffected by the order; Summarize uses counts only; the endpoint pages the already ordered list. Authorization and branch scoping untouched (HoldsAnywhere gate and DueSoonAsync branch-scoped read unchanged by this commit); no test weakened (the fix changes production ordering only).
* **Blocker or High findings open:** none
* **NOT VERIFIED:** hosted PostgreSQL test NotificationCenterChequeTests (cannot be run by the reviewer; relies on hosted CI on this exact head); exact-head hosted CI status.
* **Verdict:** approve

## Design fidelity (required for every PR that changes a visible screen, layout, component, token, workspace tool or UI string; otherwise write "no UI effect" and why)
* **References inspected (path or image name; the reviewer opened each personally):** none; no UI effect in this delta (backend ordering only)
* **Requirement checklist (ID, requirement, measured value vs target, DONE / DEFERRED with tracker row / OPEN):** not applicable, no UI effect
* **Side-by-side image paths (reference vs production, per screen, locale, viewport, tool state):** not applicable
* **Measured values (gates G1 to G8 of `docs/DESIGN-FIDELITY-DOD.md`, rechecked by the reviewer):** not applicable
* **Evidence layers (source / browser mock / real backend / native Windows/Tauri), each stated separately:** source only (unit tests run); real backend NOT VERIFIED here
* **Design verdict:** no UI effect (backend alert ordering); design gate not applicable
