# F-391: Retention Approver and Commercial Approver presets cannot be provisioned by any Hasm.Admin command

- **Finding ID:** F-391
- **Title:** The only supported way to grant `Retention Approver` and `Commercial Approver` is a C# method used by tests; `Hasm.Admin` has no command, so those approval steps cannot be staffed in production
- **Severity:** Low
- **Classification:** Confirmed defect (functional gap), recorded only in two phase documents, not in the central registers
- **Area:** (a) Hasm.Admin commands / privileged operations
- **Source commit:** 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0

## Affected components
- `src/backend/Hasm.Admin/Program.cs:106-110` (command table) and `:437-470` (grant/revoke switch: fiscal, journal, import, cash manager, cash sensitive viewer, commercial document closer only)
- `src/backend/Hasm.Infrastructure/Access/AccessService.cs:904-907` (`GrantCommercialApproverOfflineAsync`, `GrantRetentionApproverOfflineAsync`, `RevokeRetentionApproverOfflineAsync`, `RevokeCommercialApproverOfflineAsync` exist)
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:449` (neither approve code is in the Company Administrator preset)

## Evidence
`AccessService` documents that "no company user can grant it ... so it comes from the administrative tool" (`AccessService.cs:905`), but the Admin switch only dispatches six preset roles. A repo-wide grep for `GrantCommercialApproverOffline`, `GrantRetentionApproverOffline`, `grant-commercial-approver`, `grant-retention-approver` finds production references only in `AccessService.cs` and the catalog comment; all call sites are tests (`CommercialTestBase.cs:75`, `AttachmentRetentionTests.cs:59`, ...). `docs/PHASE-R-attachment-retention.md:172` ("No `Hasm.Admin` command grants or revokes the Retention Approver preset yet") and `docs/E2E-FULLSTACK.md:34` acknowledge it.

## Impact
Retention policy approval, policy revocation and legal-hold release all require `company.attachmentretention.approve` (`AttachmentRetentionService.cs:339-348`), and the approver must differ from the drafter/placer. In production no user can ever hold it (the normal member API refuses with `cannot_grant_permission`), so a drafted policy can never become effective and a placed legal hold can never be released. Today the effect is fail-closed (no approved policy = Indefinite retention; R2 deletion inactive), so data is preserved, but the workflow is dead and a future operator may work around it with direct SQL against the system database, which bypasses audit.

## Recommended action
Add `grant-/revoke-retention-approver` and `grant-/revoke-commercial-approver` to the same switch (the service methods exist). The retention role is SENSITIVE/privileged (D-080 item 6, D-096): wire through the sensitive-grant rules before exposing. Record the gap in `docs/INTEGRATION-STATUS.md` so it is not lost.

## Owner approval required
Yes for the Retention Approver (privileged role, MFA-mandatory D-096, PHASE-R:172 requires the sensitive-grant path); no for Commercial Approver (same pattern as Journal Approver).

## Confidence
High.

## Proposed verification tests
- Admin command parser tests for the four new commands (usage, exit codes).
- Integration: grant then revoke via the command path, audit event written, repeat is idempotent, non-member refused.
- Registry guard test: every `*OfflineAsync` public method on `AccessService` has an Admin command or an explicit documented exemption.

## Duplicate check
Searched INTEGRATION-STATUS.md, ROADMAP.md, RESTART-HANDOFF.md, OWNER-DECISION-PACKAGE-2026-12-05.md, VERIFICATION-BACKLOG.md for "retention approver", "commercial approver", `grant-retention`; no hit. Only PHASE-R-attachment-retention.md:172 and E2E-FULLSTACK.md:34 mention it. Not in F-100..F-240.
