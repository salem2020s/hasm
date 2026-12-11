# Audit 5.2 SA-01, SA-02, SA-03, SA-07: implementation notes and the SQL that is NOT done (2026-12-11)

Owner decision: option A for SA-01, SA-02, SA-03 and SA-07 (`docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md`, row "SA-01..SA-03, SA-07"). Engineering record: D-574 in `docs/DECISIONS.md`. Branch `feature/security-hardening-2` (local, no PR). No SQL migration, no protected file.

## What is implemented

| Item | Implementation |
|---|---|
| SA-01 | `POST /api/v1/access/roles`, `PUT /api/v1/access/roles/{id}/permissions`, `POST /api/v1/access/members`, `POST /api/v1/access/assignments` are `Routed` (`ApprovalRouting.PendingRoutes` is empty). When a change is privileged (`AccessChangeApprovals`, which uses `PrivilegedAccess`, D-096, fail closed) the service consumes an Approved request (`approvalRequestId` in the body) with `ApprovalService.ClaimAsync` inside the change's own transaction. Privileged means: a created role holds a privileged permission; a permission replacement ADDS a privileged permission; an assigned role is privileged; a (re-)granted membership makes a still-unrevoked privileged assignment effective again. |
| Atomic consumption, no replay | The claim locks the request row (`SELECT ... FOR UPDATE`), re-verifies MAC, payload hash, status, epoch, expiry and approver eligibility, and moves it to Executed in the same transaction as the change; a failed change rolls the consumption back (the approval stays usable until it expires); a second use finds it Executed (`already_executed`). Tested sequentially and with four concurrent executions. |
| No self-approval | The framework refuses requester = approver and approver = target. New: every payload names the EXECUTOR (the signed-in user who performs the change), so nobody else can consume it, and the claim refuses `executor_is_approver` and `executor_is_target`. For a permission widening, an approver who holds the role is refused (`approver_is_beneficiary`). |
| Filing and approving | Offline, by two different MFA-proven identity administrators: `Hasm.Admin approval-request-access <kind> <company-id> --executor <login> ... --operator <login>` then `Hasm.Admin approval-approve <id> --operator <login>`. Kinds: `role-create`, `role-permissions`, `membership`, `role-assignment`, `mfa-policy-downgrade` (`AccessApprovalRequestSpec`). The tool prints the payload so the approver sees what is bound. |
| SA-02 | `POST /access/roles`, `PUT /access/roles/{id}/permissions`, `POST /access/members` added to `MfaEnforcement.FreshOperations` and mapped with `MfaFreshPolicy` (default window 15 minutes, `Hasm:Auth:MfaFreshnessMinutes`, bounded 5..60). |
| SA-03 | `PUT /access/mfa-policy`: the classification text no longer claims "only ever raises" (it is `Routed`). A downgrade (all to roles or off, roles to off, or a covered role removed) consumes an Approved request bound to company, executor, starting revision and new policy; raises stay direct. |
| SA-07 | Limits unchanged; no device-token or other bypass. Meter `Hasm.Auth` (`hasm.auth.login.failures`, `hasm.auth.login.blocks{scope}`, `hasm.auth.login.throttled{scope}`), event ids 4701 (`auth.login_distributed_attack_suspected`) and 4702 (`auth.login_throttled scope=global`). Operator response: `docs/operations/LOGIN-ABUSE-RESPONSE.md`. |
| Runtime account | `SystemRuntimePrivileges`: the approval table gains column UPDATE of exactly the execution columns (`ApprovalService.ExecuteColumns`: status, executed at, executed by, revision, key id, tag). Applied by `Hasm.Admin grant-system-runtime` (code catalog, not a migration). The runtime role can never write a decision column, INSERT or DELETE (tested on the restricted role). |

Deployment note: an existing installation must re-run `Hasm.Admin grant-system-runtime` after the update, otherwise the API cannot consume approvals (the claim fails with a permission error and the privileged change is refused: fail closed).

## SQL that would improve this and is NOT done (needs a separate, explicit SQL authorization)

All five access changes are persisted as operation `2` (`RoleGrantSensitive`, code `role.grant.sensitive`) because the CHECK `k_d9f9ca05` of `t_90e09b4d` (system migration 0045) allows operation codes 1..8 only and all eight are allocated. The payload member `kind` distinguishes them and is part of the authenticated hash, so the binding is complete; only the operation CODE in reports is less specific (the MFA-policy downgrade is not a role grant).

Exact need, for a future system migration (number to be allocated in `docs/INTEGRATION-STATUS.md`; NOT written, NOT authorized):

```sql
-- widen the operation range of the approval table for dedicated access-change operations
ALTER TABLE t_90e09b4d DROP CONSTRAINT k_d9f9ca05;   -- NOTE: the loader refuses DROP; a replacement needs the constraint redefined through the approved migration procedure
ALTER TABLE t_90e09b4d ADD CONSTRAINT <new generated name> CHECK (c_1f31e6c7 BETWEEN 1 AND 13 AND <the remaining predicates of k_d9f9ca05 unchanged>);
```

with code values 9 `access.role.create`, 10 `access.role.widen`, 11 `access.membership`, 12 `access.assignment`, 13 `access.mfa.downgrade`. Because the migration loader refuses `DROP`, the realistic form is an ADDITIVE design (for example a new CHECK-free companion table, or a new table for access-change approvals); that design belongs to the SQL authorization request, not to this branch. Nothing in this branch depends on it.

A second, optional need: an approval endpoint in the API (filing and approving without the offline tool) requires INSERT and the decision-column UPDATE for the runtime account; that is a code grant plus a design decision (who may file from a company context), not part of option A.

## Known limitations

- The shipped clients (Web and Tauri alike) cannot send `approvalRequestId` yet: an MFA-policy downgrade, previously possible from the MFA-policy screen, now fails closed with `approval_required` (translated) until a UI item adds the input; tracked in `docs/UI-UX-MODERNIZATION-BATCH.md` (D9/D10 row, review L-1 of BATCH-4).
- Filing and approving are offline only (administrative tool, identity administrators). A company without two MFA-enrolled identity administrators cannot perform privileged API access changes until it has them (OQ-9 provides the second administrator).
- Pre-existing tests that perform privileged changes for other purposes run with the internal test switches `UnapprovedPrivilegedChangesForTests` / `UnapprovedDowngradesForTests` (internal, never configuration; production code never sets them, pinned by `PrivilegeRoutingTests`). The requirement itself is tested with the switches off (`AccessChangeApprovalTests`, `AccessApiTests`, `SystemRuntimeLeastPrivilegeTests`).
- The existing offline bootstrap path (`BootstrapCompanyAdministratorCoreAsync`) claims after the membership audit event of the same transaction (pre-existing; contrary to the `ClaimAsync` caller contract for integrity refusals only). Not changed here; recorded for the reviewer.
