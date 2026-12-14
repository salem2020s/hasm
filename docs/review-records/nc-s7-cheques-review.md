# Independent review record

* **Pull request:** none opened yet (branch claude/nc-s7-cheques, NC S7 cheque_due alert source)
* **Head SHA reviewed (full 40 characters):** 9f4bf36f269ec7983a572d2bf6cefe2f72b4a65a
* **Reviewer context:** separate Claude agent (Sonnet 5.5), fresh context, not the author; prompt: full-diff independent review of NC S7 against the contract, scoping, registry, tests, renderer match.
* **Scope read:** the full diff origin/main...head (7 files: backend.yml registry, notification-center.md, InboxEndpoints.cs, ChequeDueAlertSource.cs, InboxModel.cs, NotificationCenterChequeTests.cs, NotificationCenterUnitTests.cs); ChequeReadService.DueSoonAsync; InboxService alert/digest code; NotificationCenter.tsx cheque_due renderer, routes.ts, messages.notifications.ts, api-client notifications.ts.
* **Checks run (commands and results):** ci-guard --base origin/main: no weakening, registry edit 1 class added, header 3397->3398; check-qa OK; check-docs passed; scan-secrets passed; dotnet test Hasm.Infrastructure.Tests filter NotificationCenter: 24 passed 0 failed; mutation 1 (daysToDue < 0 changed to < -1): unit test still passed (survived); mutation 2 (alert key from cheque id to branch id): unit test failed (killed); mutations reverted, never committed. grep PostgresFact in NotificationCenterChequeTests.cs = 1 (matches registry 1). No Hasm.Api.Tests project exists on this head (tests/unit holds only Hasm.Infrastructure.Tests), so that run was not possible. PostgreSQL integration test not run (Cloud policy; lead's cloud-validate).
* **Findings:** (1) Low, ChequeDueAlertSource.cs / NotificationCenterUnitTests.cs: the overdue boundary daysToDue = -1 is not tested in unit or integration tests (mutation survived); add a -1 case. (2) Low, InboxService.DigestOf: the unread digest uses source and key only, so a cheque moving from dueSoon to overdue does not become unread again; consistent with the existing low_stock design, document only. (3) Low, docs/api-contracts/notification-center.md: the state enum lists Collected, Returned, Cancelled, Endorsed although only open states (Portfolio, Deposited, UnderCollection) can appear; clarify. Verified correct: payload fields match the contract and the frontend type and renderer exactly (chequeId, status, daysToDue, bankName, chequeNumber, amount, currency, dueDate; link /cheques and chequeId mapped to /accounting/cheques/<id> in routes.ts; i18n key nc.source.cheque_due present); reuse of ChequeReadService.DueSoonAsync gives branch-scoped company.cheques.view, open-only, earliest-due-first, TimeProvider-based today; denied or invalid yields an empty result, no leak; key is the cheque id, deterministic; nothing stored, no posting, no migration or SQL; only the registry changed in the workflow.
* **Blocker or High findings open:** none (no Critical, High or Medium)
* **NOT VERIFIED:** the PostgreSQL integration test execution and the registry count against hosted discovery (not run by me; static count only); front-end tests/build not run; company-timezone semantics (the source uses the UTC date from the clock, same as the existing due-soon route); no Hasm.Api.Tests project to run.
* **Verdict:** approve

## Design fidelity
* **References inspected:** none; this review is functional-only for the renderer match (source comparison), and the backend change has no visible UI effect on its own.
* **Requirement checklist:** n/a, no UI change in this diff (renderer already on main).
* **Side-by-side image paths:** none
* **Measured values:** none
* **Evidence layers:** source only; browser, real backend and native Tauri NOT VERIFIED.
* **Design verdict:** functional-only; no UI effect in this diff.
