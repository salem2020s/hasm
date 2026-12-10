# Phase 3.14 PA-1: soft-closed policy for cash voucher and cash transfer approval and reversal

Status: implemented service-only (no migration, no protected file other than the DP-02 registry bookkeeping of `.github/workflows/backend.yml`). **D-214 stays CLOSED**: approve and reverse remain refused while the gate is closed; nothing is activated and no preset role is added. Source: audit item (b) and section 7 PA-1 of `docs/PHASE-3.14-PRE-ACTIVATION-GAP-AUDIT.md`; D-157.

**Authority (review L-2, lead decision):** the authority of this rule is the EXISTING owner decision D-157 (the date must be in an open period, "soft closed only with the existing permission, final closed refused"; confirmed unchanged by D-211), together with D-524 (Q-D) and follow-up (2) of the D-535 approval of migration 0065. The owner's answer of 2026-12-10 (D-545, "PA-1 yes") confirms the direction; its "design direction only" wording concerns that answer and does not remove the earlier decisions. Nothing here is a new accounting rule or a new permission.

## Rule (D-157 text: "soft closed only with the existing permission, final closed refused")
- Approval of a voucher or transfer is accepted when the voucher or transfer date lies in a Soft Closed period only if the approver holds `company.journalsoftclosed.post` (`PermissionCatalog.Codes.JournalSoftClosedPost`) at company scope. Everyone else is refused as before (`fiscal_period_soft_closed`, 409, nothing written, no number consumed).
- The reversal of a POSTED voucher or transfer (the reversal date, checked up front, PR 702 L-2) follows the same rule for the reverser. The pre-posting reverse (void of a pending entry) has no date and no period check, as before.
- Final Closed and missing periods are refused for every caller, holder included (`fiscal_period_final_closed`, `no_fiscal_period`).
- No new permission code. The same existing code and scope the journal itself uses (`JournalManagementService.PostAsync`, `JournalEndpoints`).

## Design
- `CashVoucherPostingService` and `CashTransferPostingService`: `ApproveAsync` and `ReverseAsync` take `bool allowSoftClosed = false` (before the cancellation token) and pass it to `FiscalPeriodGate.CheckAsync` at the approval date and at the reversal date. The default is false, so any caller that does not pass the permission stays fail-closed. No literal `true` exists in the services (pinned by source tests).
- `CashVoucherManagementService` and `CashTransferManagementService` (`ActAsync`): after the action permission on the branch, read `access.IsAllowedAsync(userId, companyId, JournalSoftClosedPost, ScopeTarget.Company)` and pass it. The client never supplies the flag. Security does not move to the frontend.
- The entry created at approval is still a pending DRAFT; posting it later runs the journal's own gate with the POSTER's own soft-closed permission, so the approval-time permission is the additional, earlier check (plan section 6) and does not grant posting. A pending entry in a Soft Closed period blocks the final close (existing pending-journal probe), so a soft-closed approval cannot be stranded by a later final close.
- PostgreSQL 0064/0065 contain no period check, so no migration is needed or written.

## Tests (updated honestly, never weakened)
- Existing refusal tests (`The_voucher_date_must_fall_in_an_open_fiscal_period...`, `The_transfer_date_...`, both reversal-date tests) use an approver WITHOUT the permission and stay unchanged in behaviour; only the comments that said "no permission rule is built" are corrected. They now prove the non-holder refusal.
- New (existing registered classes `CashVoucherPostingLifecycleTests` 15 to 16, `CashTransferPostingLifecycleTests` 11 to 12): `A_holder_of_the_soft_closed_permission_approves_and_reverses_into_a_soft_closed_period_a_non_holder_does_not_and_final_closed_is_refused_for_both`: non-holder refused with nothing written; holder approved, numbered, one pending entry; entry posted with the poster's permission; reversal date in the soft period refused for the non-holder and accepted for the holder; after the final close the holder is refused for approval and for the reversal date, and for a missing period.
- Source pins updated (`CashTransferApprovalSchemaTests`, `CashPreActivationPinTests`): the gate takes `allowSoftClosed`, no literal true, default false, management services derive it from the existing permission at company scope.
- Audit (review L-1): when the soft-closed permission was actually USED (the period was Soft Closed and the caller held it), the approval and reversal audit details end with `softclosed=permitted`; asserted by the new tests (1 after the approval, 2 after the reversal, unchanged by an approval in an open period).
- Mutation check: each of the four gate calls replaced by a literal false makes the matching new test fail (two rounds, voucher approve with transfer reverse, then voucher reverse with transfer approve).

## Not covered / NOT VERIFIED
- A holder of the permission at a narrower scope than company cannot exist for this code (catalog scope is company); not separately tested.
- Preset role and grant path (item a), approval policy engine (c), rejection (d), reversal-line guard (g) are unchanged.
- No human accounting or security sign-off is claimed.
